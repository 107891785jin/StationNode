using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Orchestration;
using Samsun.SGamma.StationNode.Features.ProcessLog.Phases;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Compatibility;

namespace Samsun.SGamma.StationNode.Features.ProcessStage
{
    /// <summary>
    /// 流程阶段节点执行范围（参考检测阶段节点）：
    /// 按节点在同类型节点中的次序自动识别阶段（0=汇总、1=Mes、2=分档、3=输出，仅结束流程有效），
    /// 阶段开始自动打印"X开始"日志，执行完子节点后自动打印"X结束"日志，并沿用阶段超时监控；
    /// 替代原流程日志节点中手动添加的"汇总开始/汇总结束"等开始/结束日志节点。
    /// </summary>
    public class ProcessStageNodeScope : StationScopeBase
    {
        private ProcessStageNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IConfig _config;
        private BoTree<AElementNode> _cachedTaskTree;

        /// <summary>缓存的阶段描述（构造时一次性解析，非结束流程或次序越界为 null）</summary>
        private ProcessStageDescriptor _cachedStage;

        public ProcessStageNodeScope()
            : base()
        {
        }

        public ProcessStageNodeScope(AElementNode elementNode) : base(elementNode)
        {
            AlgElementNode = (ProcessStageNode)elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _config = SdkServices.Config;
            ResolveCachedContext();
        }

        public override object Clone()
        {
            ProcessStageNodeScope scope = new ProcessStageNodeScope(this.ElementNode);
            scope.Id = Id;
            foreach (IStatement statement in Statements)
            {
                scope.AddStatement((IStatement)statement.Clone());
            }

            return scope;
        }

        public override EnumValidationStatus Validate()
        {
            this.ValidationScope.Define(this.OutputDefines, this.TaskId);
            return base.Validate();
        }

        /// <summary>
        /// 执行：阶段开始（记录时间+打印）→ 执行子节点 → 阶段结束（打印+超时检查）→ 分配输出
        /// </summary>
        public override ExecutionResult Run()
        {
            try
            {
                var stage = _cachedStage;

                // 1. 无法解析阶段（非结束流程或次序越界）：退化为普通容器，仅执行子节点
                if (stage == null)
                {
                    var plainResult = ExecuteChildrenCore();
                    return Finalize(plainResult, string.Empty);
                }

                // 2. 定位对应阶段的处理器（阶段超时配置/阶段名与流程日志节点共用）
                var handler = ProcessFlowConfig.Create(ProcessType.End, stage.FlowLogStartIndex,
                    BuildStageContext(stage), _config, Cancellation);

                // 3. 阶段开始：记录起始时刻（供结束超时检测）并打印"X开始"
                var startTime = DateTime.Now;
                handler?.OnPhaseStart(startTime);
                EnqueueStageLog(stage, LogElementNodeHelper.GetProcessLogBaseContent(stage.StartTemplate));

                // 4. 执行子节点（阶段内业务节点）
                var childResult = ExecuteChildrenCore();

                // 5. 阶段结束：打印"X结束"（分档阶段附加最近分档结果）并检查超时
                var endTime = DateTime.Now;
                EnqueueStageLog(stage, BuildEndContent(stage));
                handler?.OnPhaseEnd(endTime);

                return Finalize(childResult, stage.StageName);
            }
            catch (Exception ex)
            {
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                Assign(1, new SwTextVariableValue("错误：执行异常！".ToLanguage() + ex.Message));
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 上下文解析

        /// <summary>
        /// 在构造时一次性解析任务树、流程类型、同类型节点次序与阶段描述，避免每次执行重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                _cachedTaskTree = taskTree;
                string taskTreeName = taskTree.Data.Name;

                var processType = LogElementNodeHelper.GetProcessTypeByContains(taskTreeName);
                if (processType == null)
                    return;

                // 阶段语义仅对结束流程生效，避免在其它流程误用
                if (processType.Value != ProcessType.End)
                    return;

                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();
                int stageIndex = NodeIndexHelper.SameTypeIndex(taskTree, ElementNode);

                _cachedStage = ProcessStageDescriptor.Resolve(stageIndex, stationName);

                // 同步节点名称，便于识别所处阶段
                if (_cachedStage != null && AlgElementNode.Name != _cachedStage.DefaultNodeName)
                    AlgElementNode.Name = _cachedStage.DefaultNodeName;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"流程阶段节点解析上下文失败: {ex.Message}");
            }
        }

        /// <summary>构建阶段处理器所需的最小流程上下文</summary>
        private ProcessContext BuildStageContext(ProcessStageDescriptor stage)
        {
            return new ProcessContext
            {
                StationName = stage.StationName,
                ProcessType = ProcessType.End,
                CurrentIndex = stage.FlowLogStartIndex,
                TaskTreeName = _cachedTaskTree?.Data?.Name,
                Node = AlgElementNode,
                TaskTree = _cachedTaskTree,
                VariableScope = SdkServices.VariableScope,
                Config = _config,
                Cancellation = Cancellation
            };
        }

        #endregion

        #region 阶段日志

        /// <summary>
        /// 构建阶段结束日志内容；分档阶段附加最近一次分档结果（与流程日志节点分档结束行为一致）
        /// </summary>
        private string BuildEndContent(ProcessStageDescriptor stage)
        {
            string content = LogElementNodeHelper.GetProcessLogBaseContent(stage.EndTemplate);

            if (stage.Kind == ProcessStageKind.Grade)
            {
                string binResult = GetBinResultFromChildren();
                if (!string.IsNullOrWhiteSpace(binResult))
                    content += binResult;
            }

            return content;
        }

        /// <summary>
        /// 从阶段子节点树中获取最近分档结果：在本节点子树内深度优先遍历，取最后一个启用分档信号节点的输出。
        /// 不直接遍历 Statements——分档信号节点可能被嵌套在复合分档节点、分档判断异常等多层容器内部。
        /// </summary>
        private string GetBinResultFromChildren()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return string.Empty;

                var selfTree = ReferenceEquals(taskTree.Data, ElementNode)
                    ? taskTree
                    : taskTree.FindPostorder(node => ReferenceEquals(node, ElementNode));
                if (selfTree == null)
                    return string.Empty;

                string result = string.Empty;
                selfTree.Preorder(r =>
                {
                    if (r == null || !r.IsEnable)
                        return true;

                    if (r.NodeType == "SendBinSignalNode")
                    {
                        var binValue = r.GetOutputs()
                            .Where(d => d.Name == "分档结果")
                            .Select(d => d.GetValue().ValueToString().result)
                            .FirstOrDefault();
                        if (!string.IsNullOrWhiteSpace(binValue))
                            result = binValue; // 后遍历到的覆盖前者，取最后一个
                    }

                    return true;
                });

                return result;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"流程阶段（分档）获取分档结果失败: {ex.Message}");
                return string.Empty;
            }
        }

        /// <summary>
        /// 向流程日志写入阶段开始/结束行，受"流程日志"开关控制（与流程日志节点一致）
        /// </summary>
        private void EnqueueStageLog(ProcessStageDescriptor stage, string content)
        {
            if (string.IsNullOrWhiteSpace(content))
                return;

            if (StartUp.ParamModel != null && !StartUp.ParamModel.ProcessLogEnabled)
            {
                LogHelper.Debug($"流程日志打印已禁用，跳过阶段日志写入");
                return;
            }

            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = stage.StationName ?? "默认工位",
                LogType = LogTypeNames.ProcessLog,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = DateTime.Now, Content = content }
                }
            };
            LogWriteManager.Instance.EnqueueTextLogWrite(request);
        }

        #endregion

        /// <summary>
        /// 统一设置结果状态与输出：
        /// 返回状态 = 子节点是否成功；返回信息 = 成功"成功！"/失败"错误：执行失败！"；阶段名称
        /// </summary>
        private ExecutionResult Finalize(ExecutionResult childResult, string stageName)
        {
            if (childResult.IsSuccess())
            {
                SetResultOK();
                Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
            }
            else
            {
                SetResultNG();
                Assign(1, new SwTextVariableValue("错误：执行失败！".ToLanguage()));
            }

            Assign(2, new SwTextVariableValue(stageName ?? string.Empty));
            return childResult;
        }
    }

    /// <summary>流程阶段类型</summary>
    internal enum ProcessStageKind
    {
        /// <summary>汇总</summary>
        Summary,
        /// <summary>Mes</summary>
        Mes,
        /// <summary>分档</summary>
        Grade,
        /// <summary>输出</summary>
        Output
    }

    /// <summary>
    /// 流程阶段描述：由同类型节点次序解析（0=汇总、1=Mes、2=分档、3=输出），
    /// 承载阶段名、对应的原流程日志节点索引与开始/结束模板，供阶段节点打印与超时检测复用。
    /// </summary>
    internal sealed class ProcessStageDescriptor
    {
        /// <summary>阶段类型</summary>
        public ProcessStageKind Kind { get; set; }

        /// <summary>阶段显示名（汇总/Mes/分档/输出）</summary>
        public string StageName { get; set; }

        /// <summary>对应原流程日志节点中该阶段"开始"位置的索引（End 序列）</summary>
        public int FlowLogStartIndex { get; set; }

        /// <summary>阶段开始日志模板</summary>
        public ProcessLogTemplateContent StartTemplate { get; set; }

        /// <summary>阶段结束日志模板</summary>
        public ProcessLogTemplateContent EndTemplate { get; set; }

        /// <summary>写入日志的工位名</summary>
        public string StationName { get; set; }

        /// <summary>节点同步名称（流程阶段（汇总）等）</summary>
        public string DefaultNodeName { get; set; }

        /// <summary>按同类型节点次序解析阶段描述；次序越界返回 null</summary>
        public static ProcessStageDescriptor Resolve(int stageIndex, string stationName)
        {
            return stageIndex switch
            {
                0 => new ProcessStageDescriptor
                {
                    Kind = ProcessStageKind.Summary,
                    StageName = "汇总",
                    FlowLogStartIndex = 2,
                    StartTemplate = ProcessLogTemplateContent.SummaryStart,
                    EndTemplate = ProcessLogTemplateContent.SummaryEnd,
                    StationName = stationName,
                    DefaultNodeName = "流程阶段（汇总）".ToLanguage()
                },
                1 => new ProcessStageDescriptor
                {
                    Kind = ProcessStageKind.Mes,
                    StageName = "Mes",
                    FlowLogStartIndex = 4,
                    StartTemplate = ProcessLogTemplateContent.MesStart,
                    EndTemplate = ProcessLogTemplateContent.MesEnd,
                    StationName = stationName,
                    DefaultNodeName = "流程阶段（Mes）".ToLanguage()
                },
                2 => new ProcessStageDescriptor
                {
                    Kind = ProcessStageKind.Grade,
                    StageName = "分档",
                    FlowLogStartIndex = 6,
                    StartTemplate = ProcessLogTemplateContent.GradeStart,
                    EndTemplate = ProcessLogTemplateContent.GradeEnd,
                    StationName = stationName,
                    DefaultNodeName = "流程阶段（分档）".ToLanguage()
                },
                3 => new ProcessStageDescriptor
                {
                    Kind = ProcessStageKind.Output,
                    StageName = "输出",
                    FlowLogStartIndex = 8,
                    StartTemplate = ProcessLogTemplateContent.OutputStart,
                    EndTemplate = ProcessLogTemplateContent.OutputEnd,
                    StationName = stationName,
                    DefaultNodeName = "流程阶段（输出）".ToLanguage()
                },
                _ => null
            };
        }
    }
}
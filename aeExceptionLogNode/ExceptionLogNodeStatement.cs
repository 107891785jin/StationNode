using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Extensions;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HandyControl;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 异常日志节点执行语句，负责异常日志的生成与写入。
    /// 执行流程：解析上下文 → 计算节点次序 → 选择模板 → 构建打印内容 → 写入异常日志 → 分配输出
    /// 日志类型：异常日志
    /// 模板序列：（开始信号3）→（开始信号4）→（虚拟码异常）→（结束信号3）→（结束信号4）→（连续触发异常）→（触发异常）→（汇总异常）→（Mes异常）→（分档异常）→（输出异常）
    /// 触发异常/连续触发异常/汇总异常/Mes异常/分档异常/输出异常 模板会追加引用的异常信息文本
    /// </summary>
    internal class ExceptionLogNodeStatement : BaseStatement
    {
        private ExceptionLogNode AlgElementNode { get; set; }
        private StringBuilder outputMessage = new StringBuilder();
        private IWorkflowDesigner _workflowDesigner;
        private string _cachedStationName;
        private ProcessType _cachedProcessType;
        private int _cachedCurrentIndex;

        public ExceptionLogNodeStatement(ExceptionLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（工位名、流程类型、节点次序等），避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                BoTree<AElementNode> taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                _cachedStationName = ResolveStationName(taskTree);
                _cachedProcessType = ResolveProcessType(taskTree);
                _cachedCurrentIndex = CalculateCurrentIndexInCurrentProcess(taskTree, _cachedProcessType);

                // 同步节点名称为模板显示名
                var sequence = LogElementNodeHelper.GetExceptionLogTemplateSequenceByProcessType(_cachedProcessType);
                if (sequence.Count > 0)
                {
                    int nameIndex = _cachedCurrentIndex;
                    if (nameIndex >= sequence.Count)
                        nameIndex = sequence.Count - 1;
                    string templateName = sequence[nameIndex].GetChineseName().ToLanguage();
                    if (AlgElementNode.Name != templateName)
                        AlgElementNode.Name = templateName;
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"异常日志节点解析上下文失败: {ex.Message}");
            }
        }

        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

        /// <summary>
        /// 执行入口，根据内部执行结果设置节点状态
        /// </summary>
        public override ExecutionResult Run()
        {
            var re = InnerRun();
            try
            {
                if (re.IsSuccess())
                    SetResultOK();
                else
                    SetResultNG();
            }
            catch (System.Exception ex)
            {
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
            return re;
        }

        /// <summary>
        /// 核心执行逻辑：解析工位与流程类型 → 按流程类型计算次序 → 选择模板 → 构建内容 → 写入异常日志
        /// 开始流程：按序选择 开始信号3 → 开始信号4 → 虚拟码异常
        /// 结束流程：按序选择 结束信号3 → 结束信号4 → 触发异常 → 连续触发异常 → 汇总异常 → Mes异常 → 分档异常 → 输出异常
        /// </summary>
        internal ExecutionResult InnerRun()
        {
            try
            {
                // 1. 校验输入
                if (AlgElementNode.Inputs == null)
                {
                    LogHelper.Debug("异常日志节点参数为空");
                    return ExecutionResult.Error;
                }

                // 清空输出缓存
                outputMessage.Clear();

                // 2. 使用构造时缓存的工位名与流程类型
                string stationName = _cachedStationName ?? "默认工位";
                ProcessType processType = _cachedProcessType;

                // 3. 按流程类型获取模板子序列
                var sequence = LogElementNodeHelper.GetExceptionLogTemplateSequenceByProcessType(processType);
                if (sequence.Count == 0)
                {
                    LogHelper.Debug($"异常日志节点未匹配到流程类型: {processType}");
                    return ExecutionResult.Error;
                }

                // 4. 使用构造时缓存的当前节点在当前流程子树内同类型节点的次序
                int currentIndex = _cachedCurrentIndex;

                // 5. 选择模板
                int index = currentIndex;
                if (index >= sequence.Count)
                    index = sequence.Count - 1;
                var template = sequence[index];

                // 6. 构建日志内容
                string logContent = BuildLogContent(template);

                TipExtension.Error($"{logContent}");

                // 7. 提交日志写入
                SubmitLogWrite(stationName, logContent);

                // 8. 分配输出
                AssignOutputs(logContent);

                return ExecutionResult.Success;
            }
            catch (System.Exception ex)
            {
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 上下文解析

        /// <summary>
        /// 一次性解析当前节点的任务树，供上下文解析方法共用，避免重复调用 Resolve/GetTaskTree
        /// </summary>
        private BoTree<AElementNode> ResolveTaskTree()
        {
            try
            {
                return _workflowDesigner.GetTaskTree(ElementNode);
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"异常日志解析任务树失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 从任务树中解析工位名称
        /// </summary>
        private string ResolveStationName(BoTree<AElementNode> taskTree)
        {
            try
            {
                string taskTreeName = taskTree?.Data?.Name ?? string.Empty;

                return LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault() ?? "默认工位";
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"异常日志解析工位失败: {ex.Message}");
                return "默认工位";
            }
        }

        /// <summary>
        /// 从任务树名称中识别流程类型（开始/结束）
        /// </summary>
        private ProcessType ResolveProcessType(BoTree<AElementNode> taskTree)
        {
            try
            {
                string taskTreeName = taskTree?.Data?.Name ?? string.Empty;

                var processType = LogElementNodeHelper.GetProcessTypeByContains(taskTreeName);
                if (processType.HasValue)
                    return processType.Value;
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"异常日志解析流程类型失败: {ex.Message}");
            }
            // 默认按开始流程处理
            return ProcessType.Start;
        }

        /// <summary>
        /// 在当前流程子树内统计同类型异常节点数量，确定当前节点的次序索引
        /// 仅遍历当前任务树（流程）内的节点，不跨流程统计
        /// 在第三个异常节点到第四个异常节点之间，允许匹配1个警告节点参与索引计算
        /// 以解决B类型流程使用警告节点替代异常节点打印触发异常导致的索引错乱
        /// </summary>
        private int CalculateCurrentIndexInCurrentProcess(BoTree<AElementNode> taskTree, ProcessType processType)
        {
            try
            {
                var sameTypeNodes = new List<AElementNode>();
                bool warningNodeAdded = false;
                int exceptionNodeCount = 0;

                taskTree.Preorder(new Func<AElementNode, bool>(r =>
                {
                    if (r == null)
                        return true;

                    if (!string.IsNullOrWhiteSpace(AlgElementNode.NodeType) && r.NodeType == AlgElementNode.NodeType)
                    {
                        sameTypeNodes.Add(r);
                        exceptionNodeCount++;
                    }
                    else if (r.NodeType == WarningLogNode.StrNodeType
                             && exceptionNodeCount >= 2
                             && exceptionNodeCount < 3
                             && !warningNodeAdded)
                    {
                        sameTypeNodes.Add(r);
                        warningNodeAdded = true;
                    }

                    return true;
                }));

                int index = sameTypeNodes.IndexOf(ElementNode);
                if (index < 0)
                    index = 0;

                LogHelper.Debug($"异常节点 流程类型={processType}, 同类型数量={sameTypeNodes.Count}, 当前索引={index}, 已含警告节点={warningNodeAdded}");
                return index;
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"异常日志计算节点索引失败: {ex.Message}");
                return 0;
            }
        }

        #endregion

        #region 日志内容构建

        /// <summary>
        /// 构建异常日志内容：
        /// 1. 开始信号3/4、结束信号3/4
        /// 2. 触发异常/汇总异常/Mes异常/分档异常/输出异常
        ///    引用文本变量时，将文本内容以中文括号包裹追加到基础内容后
        /// </summary>
        private string BuildLogContent(ExceptionLogTemplateContent template)
        {
            // 获取模板基础内容
            string baseContent = LogElementNodeHelper.GetExceptionLogBaseContent(template);

            string logContent;

            string exceptionInfo = ResolveExceptionInfo();
            logContent = string.IsNullOrWhiteSpace(exceptionInfo)
                ? baseContent
                : $"{exceptionInfo}";

            return logContent;
        }

        /// <summary>
        /// 读取已选文本类型变量的值作为异常信息
        /// 支持：全局变量、系统变量、节点输出变量
        /// </summary>
        private string ResolveExceptionInfo()
        {
            var infoKey = AlgElementNode.InputDefines[0].RefId;
            return VariableHelper.ResolveTextVariableValue(infoKey, Cancellation, "异常日志读取异常信息变量失败");
        }

        #endregion

        #region 日志写入与输出分配

        /// <summary>
        /// 提交异常日志写入请求
        /// </summary>
        private void SubmitLogWrite(string stationName, string logContent)
        {
            LogHelper.Debug($"写入异常日志内容: {logContent}");

            var logTime = System.DateTime.Now;
            var entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = logTime, Content = $"{logContent}" }
            };

            var logRequest = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = stationName,
                LogType = "异常日志",
                Entries = entries
            };
            LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
        }

        /// <summary>
        /// 分配节点输出变量：执行状态、输出文本
        /// </summary>
        private void AssignOutputs(string logContent)
        {
            outputMessage.Append(logContent);
            Assign(1, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

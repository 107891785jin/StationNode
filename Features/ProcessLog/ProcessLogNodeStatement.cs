using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Extensions;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Orchestration;
using Samsun.SGamma.StationNode.Features.ProcessLog.Phases;
using Samsun.SGamma.StationNode.Features.ProcessLog.State;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.ProcessLog
{
    /// <summary>
    /// 流程日志节点执行语句，负责流程日志的生成与写入。
    /// 执行流程：解析上下文 → 定位阶段处理器 → 前置动作 → 构建日志内容 → 写入日志 → 阶段超时 → 分配输出。
    /// 阶段定义与阶段动作由流程处理器（PhaseHandler）按注册表（ProcessFlowConfig）集中管理，调度器不再写 index==N 分支。
    /// </summary>
    internal class ProcessLogNodeStatement : BaseStatement
    {
        private ProcessLogNode AlgElementNode { get; set; }
        /// <summary>「触发状态信息」输出内容（结束复位信号阶段填充触发状态与详情，其余阶段为空）</summary>
        private StringBuilder outputMessage = new StringBuilder();
        private IVariableScope _variableScope;
        private IWorkflowDesigner _workflowDesigner;
        private IConfig _config;
        private BoTree<AElementNode> _cachedTaskTree;
        private ProcessContext _cachedContext;
        /// <summary>当前节点对应的流程处理器（一次执行内有效）</summary>
        private PhaseHandler _phaseHandler;

        /// <summary>
        /// 清理静态缓存（流程重置/复位时调用，避免残留数据影响下一轮）
        /// </summary>
        public static void ClearStaticCache()
        {
            ProcessFlowState.Clear();
        }

        public ProcessLogNodeStatement(ProcessLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _variableScope = SdkServices.VariableScope;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _config = SdkServices.Config;
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（流程名、工位名、流程类型、节点次序等），避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                _cachedTaskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (_cachedTaskTree == null)
                    return;

                BoTree<AElementNode> taskTree = _cachedTaskTree;
                string taskTreeName = taskTree.Data.Name;

                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();
                string cameraInfo = LogElementNodeHelper.GetCameraInfo(taskTreeName);
                var processType = LogElementNodeHelper.GetProcessTypeByContains(taskTreeName);
                if (processType == null)
                {
                    LogHelper.Debug($"无法识别的流程类型: {taskTreeName}");
                    return;
                }

                int currentIndex = NodeIndexHelper.SameTypeIndex(taskTree, ElementNode);

                _cachedContext = new ProcessContext
                {
                    StationName = stationName,
                    CameraInfo = cameraInfo,
                    ProcessType = processType.Value,
                    CurrentIndex = currentIndex,
                    TaskTreeName = taskTreeName,
                    Node = ElementNode,
                    TaskTree = taskTree,
                    VariableScope = _variableScope,
                    Config = _config
                };

                // 同步节点名称
                var sequence = LogElementNodeHelper.GetProcessLogTemplateSequenceByProcessType(processType.Value);
                if (sequence.Count > 0)
                {
                    int nameIndex = currentIndex;
                    if (nameIndex >= sequence.Count)
                        nameIndex = sequence.Count - 1;
                    var nodeName = sequence[nameIndex].GetChineseName();
                    if (AlgElementNode.Name != nodeName)
                        AlgElementNode.Name = nodeName.Trim().ToLanguage();
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"流程日志节点解析上下文失败: {ex.Message}");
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
                {
                    SetResultOK();
                    Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                }
                else
                {
                    SetResultNG();
                    Assign(1, new SwTextVariableValue("错误：执行失败！".ToLanguage()));
                }
            }
            catch (Exception ex)
            {
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                Assign(1, new SwTextVariableValue("错误：执行异常！".ToLanguage() + ex.Message));
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
            return re;
        }

        /// <summary>
        /// 核心执行逻辑，按步骤协调各子模块完成日志生成与写入
        /// </summary>
        internal ExecutionResult InnerRun()
        {
            try
            {
                // 1. 使用构造时缓存的流程上下文
                var context = _cachedContext;
                if (context == null)
                    return ExecutionResult.Error;

                // 2. 初始化本次执行状态
                ResetState(context);
                if (!TryValidateInputs())
                    return ExecutionResult.Error;

                context.Cancellation = Cancellation;

                // 3. 按 (流程类型, 索引) 定位处理器（未注册位置返回 null，走默认逻辑）
                _phaseHandler = ProcessFlowConfig.Create(context.ProcessType, context.CurrentIndex, context, _config, Cancellation);

                // 4. 前置动作（重置触发计数 / 统计触发状态与多漏触发）
                _phaseHandler?.OnPreRun();

                // 5. 构建日志内容与时间
                var logContent = BuildLogContent(context);
                var logTime = DetermineLogTime(context);

                // 6. 提交日志写入并分配输出（检测流程序列为空时跳过）
                if (!string.IsNullOrWhiteSpace(logContent))
                {
                    SubmitLogWrite(context, logContent, logTime);
                }

                // 7. 阶段超时检测：记录开始时间或检查结束超时
                CheckPhaseTimeout(context, logTime);

                AssignOutputs(context, logContent);

                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 初始化与校验

        /// <summary>
        /// 重置输出状态，每次执行前调用
        /// </summary>
        private void ResetState(ProcessContext context)
        {
            outputMessage.Clear();
            context.TriggeredState = 1;
            context.ContinuousExceptionAlarm = false;
            context.ContinuousExceptionMessage = string.Empty;
            context.TriggerDetails.Clear();
        }

        /// <summary>
        /// 校验输入参数
        /// </summary>
        private bool TryValidateInputs()
        {
            if (AlgElementNode.Inputs == null)
            {
                LogHelper.Debug("参数为空");
                return false;
            }

            return _cachedTaskTree != null;
        }

        #endregion

        #region 日志内容构建

        /// <summary>
        /// 根据流程类型和节点次序构建日志内容，包括模板选取、相机信息替换、处理器追加虚拟码/触发状态/分档等
        /// </summary>
        private string BuildLogContent(ProcessContext context)
        {
            var sequence = LogElementNodeHelper.GetProcessLogTemplateSequenceByProcessType(context.ProcessType);
            LogHelper.Debug($"流程模板序列长度: {sequence.Count}, 当前索引: {context.CurrentIndex}");

            if (sequence.Count == 0)
                return string.Empty;

            int index = context.CurrentIndex;
            if (index >= sequence.Count)
                index = sequence.Count - 1;

            var logContent = LogElementNodeHelper.GetProcessLogBaseContent(sequence[index]);// 获取基础内容（可用于日志前缀）

            // 追加处理器专属后缀（虚拟码 / 触发状态 / 分档结果等）
            logContent += _phaseHandler?.BuildLogSuffix();

            // 构建触发状态信息（结束流程第2步由处理器输出触发状态与详情，其余阶段为空）
            _phaseHandler?.BuildOutputMessage(outputMessage, logContent);

            return logContent;
        }

        /// <summary>
        /// 确定日志写入时间，检测流程的触发时间已由检测日志节点独立采集，此处统一取当前时间
        /// </summary>
        private DateTime DetermineLogTime(ProcessContext context)
        {
            return DateTime.Now;
        }

        #endregion

        #region 日志写入与输出分配

        /// <summary>
        /// 构建日志写入请求并提交到后台写入管理器
        /// 特殊模式（量测/调试/复位）从全局变量获取所有工位，单独写入每个工位
        /// </summary>
        private void SubmitLogWrite(ProcessContext context, string logContent, DateTime logTime)
        {
            // 检查是否启用日志打印
            if (StartUp.ParamModel != null && !StartUp.ParamModel.ProcessLogEnabled)
            {
                LogHelper.Debug($"流程日志打印已禁用，跳过写入");
                return;
            }

            LogHelper.Debug($"写入日志内容: {logContent}");

            // 量测/调试/复位模式：从全局变量获取所有工位单独写入
            var isSpecialMode = context.ProcessType == ProcessType.MeasurementMode ||
                                context.ProcessType == ProcessType.DebuggingMode ||
                                context.ProcessType == ProcessType.Reset;

            var entries = new List<LogEntry>();

            // 主日志行
            entries.Add(new LogEntry { TimeValue = logTime, Content = logContent });

            // 追加处理器附加行（SG/Ai保存、触发异常详情等）
            _phaseHandler?.BuildExtraEntries(entries, logTime);

            if (isSpecialMode)
            {
                // 特殊模式：从全局变量获取所有工位，单独写入每个工位
                var stationNames = LogElementNodeHelper.GetAllStationNamesFromGlobalVariables();
                foreach (var station in stationNames)
                {
                    var logRequest = new LogWriteRequest
                    {
                        OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                        StationName = station,
                        LogType = LogTypeNames.ProcessLog,
                        Entries = entries
                    };
                    LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
                }
            }
            else
            {
                var logRequest = new LogWriteRequest
                {
                    OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                    StationName = context.StationName ?? "默认工位",
                    LogType = LogTypeNames.ProcessLog,
                    Entries = entries
                };
                LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
            }
        }

        #region 阶段超时检测

        /// <summary>
        /// 结束流程各阶段的起止索引与超时配置由处理器（PhaseHandler）集中管理。
        /// 原 End 序列 [2]汇总开始 [3]汇总结束 [4]Mes开始 [5]Mes结束 [6]分档开始 [7]分档结束 [8]输出开始 [9]输出结束
        /// 已由流程阶段节点自动打印接管，流程日志节点仅保留:
        /// End 序列: [0]收到结束信号 [1]重置结束信号 [2]-----End
        /// </summary>
        private void CheckPhaseTimeout(ProcessContext context, DateTime logTime)
        {
            if (context.ProcessType != ProcessType.End)
                return;

            if (_phaseHandler is { IsPhase: true } handler)
            {
                int idx = context.CurrentIndex;
                if (idx == handler.StartIndex)
                    handler.OnPhaseStart(logTime);
                else if (idx == handler.EndIndex)
                    handler.OnPhaseEnd(logTime);
            }
        }

        #endregion

        /// <summary>
        /// 分配节点输出变量：触发状态、触发状态信息、连续异常状态、连续触发异常信息、打印内容（仅日志内容）
        /// </summary>
        private void AssignOutputs(ProcessContext context, string logContent)
        {
            Assign(2, new SwBooleanVariableValue(context.TriggeredState == 1));
            Assign(3, new SwTextVariableValue(outputMessage.ToString()));
            Assign(4, new SwBooleanVariableValue(context.ContinuousExceptionAlarm));
            Assign(5, new SwTextVariableValue(context.ContinuousExceptionMessage));
            Assign(6, new SwTextVariableValue(logContent));
        }

        #endregion
    }
}
using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.StationNode.Extensions;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 流程日志节点执行语句，负责流程日志的生成与写入。
    /// 执行流程：解析上下文 → 构建日志内容 → 处理流程特定逻辑 → 写入日志 → 分配输出
    /// </summary>
    internal class ProcessLogNodeStatement : BaseStatement
    {
        private ProcessLogNode AlgElementNode { get; set; }
        private StringBuilder outputMessage = new StringBuilder();
        private int triggeredState;
        private bool _continuousExceptionAlarm;
        private IVariableScope _variableScope;
        private IWorkflowDesigner _workflowDesigner;
        private IConfig _config;
        private BoTree<AElementNode> _cachedTaskTree;
        private ProcessContext _cachedContext;
        /// <summary>
        /// 每个任务的触发状态详情：(任务名, 状态, 次数)
        /// 状态：2=多触发, 3=漏触发
        /// </summary>
        private List<(string TaskName, int Status, int Count)> _triggerDetails = new();

        /// <summary>
        /// 阶段开始时间记录：(工位名, 阶段标识) → 开始时间
        /// 阶段标识：Summary / Mes / Grade
        /// </summary>
        private static readonly Dictionary<(string, string), DateTime> _phaseStartTimes = new();
        private static readonly object _phaseLock = new();

        /// <summary>
        /// 触发异常滑动窗口监控：(工位名) → 最近N轮的异常状态队列（true=异常，false=正常）
        /// 在重置结束信号阶段记录，窗口内异常数达到阈值时停机并写异常日志
        /// </summary>
        private static readonly Dictionary<string, Queue<bool>> _triggerExceptionWindows = new();
        private static readonly object _triggerExceptionLock = new();

        /// <summary>
        /// 清理静态缓存（流程重置/复位时调用，避免残留数据影响下一轮）
        /// </summary>
        public static void ClearStaticCache()
        {
            lock (_phaseLock)
            {
                _phaseStartTimes.Clear();
            }
            lock (_triggerExceptionLock)
            {
                _triggerExceptionWindows.Clear();
            }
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

                int currentIndex = CalculateCurrentIndex(taskTree);

                _cachedContext = new ProcessContext
                {
                    StationName = stationName,
                    CameraInfo = cameraInfo,
                    ProcessType = processType.Value,
                    CurrentIndex = currentIndex,
                    TaskTreeName = taskTreeName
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
                    SetResultOK();
                else
                    SetResultNG();
            }
            catch (Exception ex)
            {
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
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
                // 1. 初始化与校验
                ResetState();
                if (!TryValidateInputs(out var variableScope, out var config))
                    return ExecutionResult.Error;

                // 2. 使用构造时缓存的流程上下文
                var context = _cachedContext;
                if (context == null)
                    return ExecutionResult.Error;

                // 3. 处理流程特定逻辑（设置触发状态、追加多触发/漏触发信息）
                ProcessFlowSpecificLogic(context, variableScope, _cachedTaskTree);

                // 3.1 收到开始信号时重置该工位所有检测的触发计数
                //     使下次检测节点执行时视为首次触发，自动写入Start行
                if (context.ProcessType == ProcessType.Start && context.CurrentIndex == 1)
                {
                    LogWriteManager.Instance.ResetTriggerState(context.StationName ?? "默认工位");
                }

                // 4. 构建日志内容与时间
                var logContent = BuildLogContent(context, config);
                var logTime = DetermineLogTime(context);

                // 5. 提交日志写入并分配输出（检测流程序列为空时跳过）
                if (!string.IsNullOrWhiteSpace(logContent))
                {
                    SubmitLogWrite(context, logContent, logTime, config);
                }

                // 6. 阶段超时检测：记录开始时间或检查结束超时
                CheckPhaseTimeout(context, logTime);

                AssignOutputs();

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
        private void ResetState()
        {
            outputMessage.Clear();
            triggeredState = 1;
            _continuousExceptionAlarm = false;
            _triggerDetails.Clear();
        }

        /// <summary>
        /// 校验输入参数并获取执行依赖（变量作用域、配置）
        /// </summary>
        /// <returns>校验通过返回 true，否则返回 false</returns>
        private bool TryValidateInputs(out IVariableScope variableScope, out IConfig config)
        {
            variableScope = _variableScope;
            config = _config;

            if (AlgElementNode.Inputs == null)
            {
                LogHelper.Debug("参数为空");
                return false;
            }

            return _cachedTaskTree != null;
        }

        #endregion

        #region 流程上下文

        /// <summary>
        /// 前序遍历任务树，统计同类型节点数量并确定当前节点的次序索引
        /// </summary>
        private int CalculateCurrentIndex(BoTree<AElementNode> taskTree)
        {
            var sameTypeNodes = new List<AElementNode>();
            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (!string.IsNullOrWhiteSpace(AlgElementNode.NodeType) && r.NodeType == AlgElementNode.NodeType)
                    sameTypeNodes.Add(r);

                return true;
            }));

            int index = sameTypeNodes.IndexOf(ElementNode);
            if (index < 0)
                index = 0;

            LogHelper.Debug($"同类型节点数量: {sameTypeNodes.Count}, 当前节点索引: {index}");
            return index;
        }

        #endregion

        #region 日志内容构建

        /// <summary>
        /// 根据流程类型和节点次序构建日志内容，包括模板选取、相机信息替换、虚拟码追加
        /// </summary>
        private string BuildLogContent(ProcessContext context, IConfig config)
        {
            var sequence = LogElementNodeHelper.GetProcessLogTemplateSequenceByProcessType(context.ProcessType);
            LogHelper.Debug($"流程模板序列长度: {sequence.Count}, 当前索引: {context.CurrentIndex}");

            if (sequence.Count == 0)
                return string.Empty;

            int index = context.CurrentIndex;
            if (index >= sequence.Count)
                index = sequence.Count - 1;

            var logContent = LogElementNodeHelper.GetProcessLogBaseContent(sequence[index]);// 获取基础内容（可用于日志前缀）

            // 开始流程第3步：追加虚拟码信息
            if (context.ProcessType == ProcessType.Start && index == 2)
            {
                var virtualCodes = LogElementNodeHelper.ExtractVirtualCodesFromGlobalVariables(context.StationName);
                if (virtualCodes.Any())
                {
                    logContent += $"（虚拟码：{string.Join("、", virtualCodes)}）";
                }
            }

            // 结束流程第2步：追加触发状态（triggeredState 已在 ProcessFlowSpecificLogic 中确定）
            if (context.ProcessType == ProcessType.End && index == 1)
            {
                string stateDesc = triggeredState == 1 ? "正常" : "异常";
                outputMessage.AppendLine($"触发状态：{stateDesc}");
                logContent += $"（触发状态：{stateDesc}）";
                foreach (var d in _triggerDetails)
                {
                    string statusText = d.Status == 2 ? "多触发" : "漏触发";
                    outputMessage.AppendLine($"{{{d.TaskName}}}{statusText}{d.Count}次");
                }
            }

            // 结束流程第8步：追加分档信息（仅在分档阶段有值）
            if (context.ProcessType == ProcessType.End && index == 7)
            {
                string bin = LogElementNodeHelper.GetRecentBinResult(this.ElementNode);
                logContent += $"{bin}";
            }

            //构建输出消息（结束流程第2步不追加 logContent）
            if (context.ProcessType != ProcessType.End || index != 1)
            {
                outputMessage.AppendLine(logContent);
            }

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

        #region 输出消息构建

        /// <summary>
        /// 处理流程特定逻辑：
        /// - 结束流程：遍历图像取消节点，统计多触发/漏触发数量及触发状态
        /// </summary>
        private void ProcessFlowSpecificLogic(ProcessContext context, IVariableScope variableScope, BoTree<AElementNode> taskTree)
        {
            if (context.ProcessType == ProcessType.End && context.CurrentIndex == 1)
            {
                ProcessEndFlowImageCapture(variableScope, taskTree);
            }
        }

        /// <summary>
        /// 结束流程处理：遍历图像取消节点，统计多触发/漏触发数量及触发状态
        /// </summary>
        private void ProcessEndFlowImageCapture(IVariableScope variableScope, BoTree<AElementNode> taskTree)
        {
            // 初始化为正常状态（_triggerDetails 已在 ResetState 中清空）
            triggeredState = 1;

            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (ReferenceEquals(r, AlgElementNode))
                    return false;

                if (r.NodeType == "ImageCaptureCancel" && r.IsEnable)
                {
                    var outputs = r.GetOutputs();
                    var name = r.Name;

                    var cancelNum = (variableScope.WaitVariable(Cancellation, outputs[1], 1) as SwNumberVariableValue)?.Result ?? -9999; // 取消拍照数量
                    var cacheNum = (variableScope.WaitVariable(Cancellation, outputs[2], 1) as SwNumberVariableValue)?.Result ?? -9999;  // 相机缓存数量
                    var imageStatus = (variableScope.WaitVariable(Cancellation, outputs[3], 1) as SwNumberVariableValue)?.Result ?? -9999; // 触发状态 1正常 2多触发 3漏触发

                    // 只要有一个不是1（正常），就标记为异常状态
                    if ((int)imageStatus != 1)
                    {
                        triggeredState = (int)imageStatus;
                    }

                    // 收集每个任务的触发详情
                    if (cacheNum > 0)
                    {
                        _triggerDetails.Add((name, 2, (int)cacheNum)); // 2=多触发
                    }

                    if (cancelNum > 0)
                    {
                        _triggerDetails.Add((name, 3, (int)cancelNum)); // 3=漏触发
                    }
                }
                return true;
            }));

            // 触发异常监控：非正常状态(2=多触发 or 3=漏触发)累计异常次数
            CheckTriggerExceptionMonitor();
        }

        /// <summary>
        /// 滑动窗口触发异常监控：每轮记录异常状态，窗口内异常数达到阈值时停机并写入异常日志
        /// </summary>
        private void CheckTriggerExceptionMonitor()
        {
            if (StartUp.ParamModel == null || !StartUp.ParamModel.TriggerMonitorEnabled)
                return;

            var stationName = _cachedContext.StationName ?? "未知工位";
            int totalRounds = StartUp.ParamModel.TriggerMonitorTotalRounds > 0 ? StartUp.ParamModel.TriggerMonitorTotalRounds : 5;
            int threshold = StartUp.ParamModel.TriggerMonitorExceptionThreshold > 0 ? StartUp.ParamModel.TriggerMonitorExceptionThreshold : 3;

            // 当前轮是否异常（2=多触发, 3=漏触发）
            bool isException = triggeredState != 1;

            int windowExceptionCount;
            lock (_triggerExceptionLock)
            {
                if (!_triggerExceptionWindows.TryGetValue(stationName, out var window))
                {
                    window = new Queue<bool>();
                    _triggerExceptionWindows[stationName] = window;
                }

                // 入队当前轮状态
                window.Enqueue(isException);

                // 维持窗口大小为 totalRounds，丢弃最老的记录
                while (window.Count > totalRounds)
                    window.Dequeue();

                // 统计窗口内异常轮次
                windowExceptionCount = window.Count(v => v);

                if (windowExceptionCount >= threshold)
                {
                    // 触发连续异常报警
                    _continuousExceptionAlarm = true;
                    _triggerExceptionWindows.Remove(stationName); // 报警后移除该工位窗口，避免残留空Queue
                }
                else
                {
                    // 加固：窗口已满且全部为正常时移除该工位键，避免长期正常工位残留缓存
                    if (window.Count >= totalRounds && windowExceptionCount == 0 && !isException)
                        _triggerExceptionWindows.Remove(stationName);
                }
            }

            LogHelper.Warning($"[触发异常监控] 工位={stationName}, 本轮={(isException ? "异常" : "正常")}, 窗口大小={totalRounds}, 窗口内异常={windowExceptionCount}, 阈值={threshold}");
        }

        #endregion

        #region 日志写入与输出分配

        /// <summary>
        /// 构建日志写入请求并提交到后台写入管理器
        /// 特殊模式（量测/调试/复位）从全局变量获取所有工位，单独写入每个工位
        /// </summary>
        private void SubmitLogWrite(ProcessContext context, string logContent, DateTime logTime, IConfig config)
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

            // 开始流程第2步（ReceiveStartSignal）：收到开始信号后追加SG保存和Ai保存信息
            if (context.ProcessType == ProcessType.Start && context.CurrentIndex == 1)
            {
                entries.Add(new LogEntry { TimeValue = logTime, Content = logContent });

                var enableOriginalImageSave = config != null && !config.ReadConfig<bool>("数据保存", "禁用图像(原图)保存");
                var enableScreenshotSave = config != null && !config.ReadConfig<bool>("数据保存", "禁用图像(截图)保存");
                var enable3DImageSave = config != null && config.ReadConfig<bool>("数据保存", "启用3D图像保存");
                var enableAIOriginalImageSave = config != null && config.ReadConfig<bool>("数据保存", "AI 原图存图");
                var enableAIResultImageSave = config != null && config.ReadConfig<bool>("数据保存", "AI 结果存图");
                var enableDefectSave = config != null && config.ReadConfig<bool>("数据保存", "缺陷存储");

                entries.Add(new LogEntry
                {
                    TimeValue = logTime,
                    Content = $"\t\tSG保存：\t原图{(enableOriginalImageSave ? "√" : "×")}\t截图{(enableScreenshotSave ? "√" : "×")}\t3D图像{(enable3DImageSave ? "√" : "×")}",
                    SkipTimeStamp = true
                });
                entries.Add(new LogEntry
                {
                    TimeValue = logTime,
                    Content = $"\t\tAi保存：\t原图{(enableAIOriginalImageSave ? "√" : "×")}\t结果图{(enableAIResultImageSave ? "√" : "×")}\t缺陷信息{(enableDefectSave ? "√" : "×")}",
                    SkipTimeStamp = true
                });
            }
            else
            {
                entries.Add(new LogEntry { TimeValue = logTime, Content = logContent });
            }

            // 结束流程第2步（ResetEndSignal）：重置结束信号后追加触发异常详情
            // 每个触发详情作为单独行写入，不带时间戳，6个制表符缩进，任务名用{}包裹
            if (context.ProcessType == ProcessType.End && context.CurrentIndex == 1)
            {
                foreach (var d in _triggerDetails)
                {
                    string statusText = d.Status == 2 ? "多触发" : "漏触发";
                    entries.Add(new LogEntry
                    {
                        TimeValue = logTime,
                        Content = $"\t\t\t\t\t\t{{{d.TaskName}}}{statusText}{d.Count}次",
                        SkipTimeStamp = true
                    });
                }
            }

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
        /// 结束流程中各阶段开始/结束节点的索引映射
        /// End 序列: [0]收到结束信号 [1]重置结束信号 [2]汇总开始 [3]汇总结束 [4]Mes开始 [5]Mes结束 [6]分档开始 [7]分档结束 [8]输出开始 [9]输出结束 [10]-----End
        /// </summary>
        private void CheckPhaseTimeout(ProcessContext context, DateTime logTime)
        {
            if (context.ProcessType != ProcessType.End)
                return;

            string station = context.StationName ?? "默认工位";
            int idx = context.CurrentIndex;

            // 汇总阶段：开始=index 2，结束=index 3
            if (idx == 2)
            {
                RecordPhaseStart(station, "Summary", logTime);
            }
            else if (idx == 3)
            {
                CheckPhaseEnd(station, "Summary", "汇总", logTime);
            }
            // Mes阶段：开始=index 4，结束=index 5
            else if (idx == 4)
            {
                RecordPhaseStart(station, "Mes", logTime);
            }
            else if (idx == 5)
            {
                CheckPhaseEnd(station, "Mes", "Mes", logTime);
            }
            // 分档阶段：开始=index 6，结束=index 7
            else if (idx == 6)
            {
                RecordPhaseStart(station, "Grade", logTime);
            }
            else if (idx == 7)
            {
                CheckPhaseEnd(station, "Grade", "分档", logTime);
            }
            // 输出阶段：开始=index 8，结束=index 9
            else if (idx == 8)
            {
                RecordPhaseStart(station, "Output", logTime);
            }
            else if (idx == 9)
            {
                CheckPhaseEnd(station, "Output", "输出", logTime);
            }
        }

        private void RecordPhaseStart(string station, string phaseKey, DateTime startTime)
        {
            lock (_phaseLock)
            {
                _phaseStartTimes[(station, phaseKey)] = startTime;

                // 加固：阶段开始记录总量超过上限时裁剪最旧条目，避免流程中断导致的残留键无限累积
                const int maxEntries = 256;
                if (_phaseStartTimes.Count > maxEntries)
                {
                    var oldest = _phaseStartTimes.MinBy(kv => kv.Value);
                    if (oldest.Key != default)
                        _phaseStartTimes.Remove(oldest.Key);
                }
            }
            LogHelper.Debug($"记录阶段开始时间: 工位={station}, 阶段={phaseKey}, 时间={startTime:HH:mm:ss.fff}");
        }

        private void CheckPhaseEnd(string station, string phaseKey, string phaseName, DateTime endTime)
        {
            int timeoutMs = GetPhaseTimeout(phaseKey);
            if (timeoutMs <= 0)
                return;

            DateTime startTime;
            lock (_phaseLock)
            {
                if (!_phaseStartTimes.TryGetValue((station, phaseKey), out startTime))
                    return;
                _phaseStartTimes.Remove((station, phaseKey));
            }

            double elapsedMs = (endTime - startTime).TotalMilliseconds;
            LogHelper.Debug($"阶段耗时检查: 工位={station}, 阶段={phaseName}, 耗时={elapsedMs:F0}ms, 阈值={timeoutMs}ms");

            if (elapsedMs > timeoutMs)
            {
                string warningContent = $"\n警告：{phaseName}阶段超时！（{elapsedMs:F0}ms）";
                SubmitWarningLog(station, warningContent, endTime);
            }
        }

        private int GetPhaseTimeout(string phaseKey)
        {
            var model = BackgroundThread.StartUp.ParamModel;
            if (model == null)
                return 0;

            return phaseKey switch
            {
                "Summary" => model.SummaryTimeout,
                "Mes" => model.MesTimeout,
                "Grade" => model.GradeTimeout,
                "Output" => model.OutputTimeout,
                _ => 0
            };
        }

        private void SubmitWarningLog(string stationName, string content, DateTime logTime)
        {
            LogHelper.Debug($"写入超时警告日志: {content}");

            var entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = logTime, Content = content }
            };

            var logRequest = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = stationName,
                LogType = "警告日志",
                Entries = entries
            };
            LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
        }

        #endregion

        /// <summary>
        /// 分配节点输出变量：执行状态、触发状态、输出文本
        /// </summary>
        private void AssignOutputs()
        {
            Assign(1, new SwBooleanVariableValue(triggeredState == 1 ? true : false));
            Assign(2, new SwBooleanVariableValue(_continuousExceptionAlarm));
            Assign(3, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.DetectionLog
{
    /// <summary>
    /// 检测日志节点执行范围（参考状态节点）
    /// 仅统计该节点开始执行时间和结束执行时间作为阶段开始结束
    /// 执行流程：记录开始时间 → 执行子节点 → 记录结束时间 → 写入阶段日志/检测日志
    /// </summary>
    public class DetectionLogNodeScope : StationScopeBase
    {
        private DetectionLogNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IVariableScope _variableScope;
        private StringBuilder outputMessage = new StringBuilder();

        /// <summary>缓存的执行上下文</summary>
        private DetectionScopeContext _cachedContext;

        /// <summary>子节点执行中捕获的首个接收图像/图像采集节点的"采集时间"输出变量（运行时检测）</summary>
        private VariableDefine _runtimeCollectionDefine;

        /// <summary>首个图像节点执行完毕时即时读取到的触发时间（用于触发日志实时打印）</summary>
        private DateTime? _runtimeTriggerTime;

        /// <summary>首个图像节点执行完毕时即时入队触发日志的返回值：首次触发返回首个触发时间，否则为 null</summary>
        private DateTime? _runtimeFirstTriggerTime;

        /// <summary>子节点执行中捕获的阶段开始时间（首个图像节点执行完毕时记录）</summary>
        private DateTime? _capturedStageStart;

        public DetectionLogNodeScope()
            : base()
        {
        }

        public DetectionLogNodeScope(AElementNode elementNode) : base(elementNode)
        {
            AlgElementNode = (DetectionLogNode)elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _variableScope = SdkServices.VariableScope;
            ResolveCachedContext();
        }

        public override object Clone()
        {
            DetectionLogNodeScope scope = new DetectionLogNodeScope(this.ElementNode);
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
        /// 执行：执行子节点（并采集触发时间）→ 记录阶段开始时间 → 记录阶段结束时间 → 写入日志
        /// </summary>
        public override ExecutionResult Run()
        {
            try
            {
                // 循环次数为 0：整个检测阶段不执行（不执行子节点、不写任何阶段/触发日志）
                if (GetEffectiveLoopCount() == 0)
                {
                    Assign(2, new SwNumberVariableValue(0));
                    Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                    SetResultOK();
                    return ExecutionResult.Success;
                }

                // 流程日志总开关：关闭时本阶段不再生成触发/阶段/检测日志，仅执行子节点
                if (StartUp.ParamModel != null && !StartUp.ParamModel.ProcessLogEnabled)
                {
                    LogHelper.Debug($"流程日志已关闭，跳过检测日志写入");
                    return ExecuteChildrenOnly();
                }

                var ctx = _cachedContext;
                if (ctx == null)
                {
                    SetResultNG();
                    Assign(1, new SwTextVariableValue("错误：无法解析检测上下文！".ToLanguage()));
                    return ExecutionResult.Error;
                }

                // 2. 执行子节点（重置本轮运行时检测状态，子节点执行中在首个图像节点执行完毕时捕获采集时间输出）
                outputMessage.Clear();
                _runtimeCollectionDefine = null;
                _runtimeTriggerTime = null;
                _runtimeFirstTriggerTime = null;
                _capturedStageStart = null;
                var childResult = ExecuteChildrenWithLoop();

                // 3.5 每个算法阶段：先采集触发时间并打印（阻塞等待相机触发，触发后才返回）
                //     触发时间取自子节点中首个接收图像/图像采集节点输出的"采集时间"；结果阶段不采集
                DateTime? firstTriggerTime = null;
                if (!ctx.IsResultStage)
                {
                    firstTriggerTime = CollectAndLogTrigger(ctx);

                    // 最后一个算法阶段：采集完所有触发时间后，写"触发结束"流程日志 + 写入触发CT
                    if (IsLastNonResultScope(ctx))
                    {
                        WriteTriggerCTAndEnd(ctx);
                    }
                }

                // 3. 算法开始时间：以首次有效触发时间为准（等待取景/触发的空档不计入阶段耗时，避免阶段提前进入），
                //    否则回退到子节点中首个图像节点执行完毕时刻 / 当前时刻
                var startTime = firstTriggerTime ?? _capturedStageStart ?? DateTime.Now;
                var stageStartEvent = new DetectionEvent
                {
                    Time = startTime,
                    Type = DetectionEventType.StageStart,
                    PairIndex = ctx.ScopeIndex * 2,
                    StageName = ctx.StageName
                };
                LogWriteManager.Instance.CacheDetectionEvent(ctx.ToDetectionContext(), new List<DetectionEvent> { stageStartEvent });

                // 4. 记录阶段结束时间
                var endTime = DateTime.Now;
                var stageEndEvent = new DetectionEvent
                {
                    Time = endTime,
                    Type = DetectionEventType.StageEnd,
                    PairIndex = ctx.ScopeIndex * 2 + 1,
                    StageName = ctx.StageName
                };
                LogWriteManager.Instance.CacheDetectionEvent(ctx.ToDetectionContext(), new List<DetectionEvent> { stageEndEvent });

                // 5. 写入阶段日志
                WriteStageLog(ctx, stageStartEvent, stageEndEvent);

                // 6. 最后一个非结果阶段结束：写入算法阶段CT + 算法阶段结束
                if (IsLastNonResultScope(ctx))
                {
                    WriteAlgorithmStageEnd(ctx, stageEndEvent);
                }

                // 7. 结果阶段（最后一个scope）：写入End行 + 检测日志 + 结果阶段结束
                if (ctx.IsResultStage)
                {
                    WriteResultStageEntries(ctx, stageEndEvent);
                }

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

                return childResult;
            }
            catch (Exception ex)
            {
                SetResultNG();
                Assign(1, new SwTextVariableValue("错误：执行异常！".ToLanguage() + ex.Message));
                TipExtension.Error("算法阶段节点执行异常".ToLanguage());
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 仅执行子节点（日志禁用时）：按循环次数执行子节点
        /// </summary>
        private ExecutionResult ExecuteChildrenOnly()
        {
            return ExecuteChildrenWithLoop(checkSkipOnce: false);
        }

        /// <summary>
        /// 获取有效循环执行次数。默认 1 次；0 表示不执行（由 Run 提前返回跳过）；
        /// 负数按 1 次处理（UI 最小值为 0，正常不会出现）。
        /// </summary>
        private int GetEffectiveLoopCount()
        {
            int loopCount = AlgElementNode.Inputs?.LoopCount ?? 1;
            return loopCount < 0 ? 1 : loopCount;
        }

        /// <summary>
        /// 按"循环次数"执行子节点：循环 LoopCount 次，逐次执行启用子节点。
        /// LoopCount≤0 时不执行（Run 已提前返回，此处仅兜底）；任一轮失败即返回失败并停止后续循环。
        /// </summary>
        private ExecutionResult ExecuteChildrenWithLoop(bool checkSkipOnce = true)
        {
            int loopCount = GetEffectiveLoopCount();

            ExecutionResult lastResult = ExecutionResult.Success;
            for (int i = 0; i < loopCount; i++)
            {
                // 输出"当前执行的循环次数"（index 2，Number，从 1 开始）
                Assign(2, new SwNumberVariableValue(i + 1));

                lastResult = ExecuteChildrenCore(checkSkipOnce);
                if (lastResult.Status != EnumExecutionStatus.Success)
                    break;
            }
            return lastResult;
        }

        #region 上下文解析

        private void ResolveCachedContext()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                BoTree<AElementNode> dynamicTree = taskTree;
                string taskTreeName = dynamicTree?.Data?.Name ?? string.Empty;

                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault() ?? "默认工位";
                string detectionName = LogElementNodeHelper.GetCameraInfo(taskTreeName) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(detectionName))
                    detectionName = "未命名检测";

                var indexResult = CalculateIndexAndTotal(dynamicTree);
                int scopeIndex = indexResult.Index;
                int totalScopes = indexResult.Total;

                _cachedContext = new DetectionScopeContext
                {
                    StationName = stationName,
                    DetectionName = detectionName,
                    TaskTreeName = taskTreeName,
                    ScopeIndex = scopeIndex,
                    TotalScopes = totalScopes
                };
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"检测日志节点解析上下文失败: {ex.Message}");
            }
        }

        private (int Index, int Total) CalculateIndexAndTotal(BoTree<AElementNode> taskTree)
        {
            var sameTypeNodes = new List<AElementNode>();
            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;
                if (!string.IsNullOrWhiteSpace(AlgElementNode.NodeType) && r.NodeType == AlgElementNode.NodeType && r.IsEnable)
                    sameTypeNodes.Add(r);
                return true;
            }));
            int index = sameTypeNodes.IndexOf(ElementNode);
            if (index < 0)
                index = 0;
            return (index, sameTypeNodes.Count);
        }

        #endregion

        #region 触发时间采集

        /// <summary>
        /// 采集触发时间并打印触发日志（首次触发时自动写 Start 行、"触发开始"流程日志）。
        /// 阻塞等待图像节点"采集时间"输出可用；返回本轮首次触发时间（非首次返回 null），供阶段开始时间使用。
        /// </summary>
        private DateTime? CollectAndLogTrigger(DetectionScopeContext ctx)
        {
            // 1. 采集触发时间：优先使用图像节点执行完毕时即时读取的值（已在 OnChildExecuted 中实时入队触发日志），
            //    钩子未捕获时再补读一次
            var triggerTime = _runtimeTriggerTime ?? CollectNearestImageReceiveTime();
            if (triggerTime == DateTime.MaxValue)
            {
                LogHelper.Warning($"检测节点未采集到触发时间: 工位={ctx.StationName}, 检测={ctx.DetectionName}");
                triggerTime = DateTime.Now;
            }

            DateTime? firstTriggerTime = _runtimeFirstTriggerTime;
            if (_runtimeTriggerTime == null)
            {
                // 2. 钩子未捕获（图像节点嵌套在子层等）：执行完子节点后补写触发日志条目
                firstTriggerTime = LogWriteManager.Instance.EnqueueTriggerLogEntries(ctx.StationName, ctx.DetectionName,
                    new List<DateTime> { triggerTime });

                // 3. 首次触发时写"触发开始"流程日志（供时间日志生成器提取触发开始时间），受流程日志开关控制
                if (firstTriggerTime != null)
                    EnqueueDetectionProcessLog(ctx, $"\t<{ctx.DetectionName}>触发开始", firstTriggerTime.Value);
            }

            // 4. 缓存触发事件（供检测日志生成使用）
            var triggerEvent = new DetectionEvent
            {
                Time = triggerTime,
                Type = DetectionEventType.Trigger,
                PairIndex = 0,
                StageName = ctx.DetectionName
            };
            var detCtx = new DetectionContext
            {
                StationName = ctx.StationName,
                DetectionName = ctx.DetectionName,
                TaskTreeName = ctx.TaskTreeName,
                PairIndex = 0,
                TotalNodes = 0,
                IsLastPair = false
            };
            LogWriteManager.Instance.CacheDetectionEvent(detCtx, new List<DetectionEvent> { triggerEvent });

            return firstTriggerTime;
        }

        /// <summary>
        /// 子节点执行完毕后的钩子：当执行的子节点是首个启用的接收图像/图像采集节点时，
        /// 此时刻即算法开始时间，同时捕获其"采集时间"输出变量作为触发时间来源。
        /// </summary>
        protected override void OnChildExecuted(IStatement item)
        {
            if (_runtimeCollectionDefine != null)
                return;

            var node = item?.ElementNode;
            if (node == null)
                return;

            if ((node.NodeType == "ReceiveImageElementNode" || node.NodeType == "CameraElementNode") && node.IsEnable)
            {
                var output = node.GetOutputs()?.FirstOrDefault(o => o.Name == "采集时间");
                if (output != null)
                {
                    _runtimeCollectionDefine = output;
                    _capturedStageStart = DateTime.Now;

                    // 图像节点执行完毕的这一刻即触发时刻：立即读取采集时间并实时打印触发日志与"触发开始"，
                    // 避免检测算法执行较慢时，触发事件要等整条检测流程结束才出现在日志中
                    var ctx = _cachedContext;
                    if (ctx != null && !ctx.IsResultStage)
                    {
                        var triggerTime = CollectNearestImageReceiveTime();
                        if (triggerTime != DateTime.MaxValue)
                        {
                            _runtimeTriggerTime = triggerTime;

                            DateTime? firstTriggerTime = LogWriteManager.Instance.EnqueueTriggerLogEntries(
                                ctx.StationName, ctx.DetectionName, new List<DateTime> { triggerTime });
                            if (firstTriggerTime != null)
                            {
                                _runtimeFirstTriggerTime = firstTriggerTime;
                                EnqueueDetectionProcessLog(ctx, $"\t<{ctx.DetectionName}>触发开始", firstTriggerTime.Value);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 读取子节点执行中捕获的采集时间变量，直接获取变量返回其值。
        /// 若子节点钩子未捕获（图像节点未作为直接子节点），兜底遍历本节点子树再取一次。
        /// 仍未找到则返回 DateTime.MaxValue 由调用侧回退。
        /// </summary>
        private DateTime CollectNearestImageReceiveTime()
        {
            var define = _runtimeCollectionDefine ?? ResolveCollectionDefineFromChildren();
            if (define == null)
                return DateTime.MaxValue;

            // 节点输出变量以 Id（NodeOutputId）作为引用键，RefId 常为空，打印时做回退便于排查
            string refId = !string.IsNullOrWhiteSpace(define.RefId) ? define.RefId : define.Id;

            try
            {
                var datetimeValue = _variableScope.WaitVariable(Cancellation, define, 1) as SwDatetimeValue;
                if (datetimeValue != null)
                {
                    // 打印 refId 与采集时间/读取时刻，便于排查运行期变量标识与采集延迟
                    LogHelper.Info($"检测节点采集时间: refId={refId}, 采集时间={datetimeValue.Result:yyyy-MM-dd HH:mm:ss.fff}, 读取时刻={DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}");
                    return datetimeValue.Result;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"检测节点读取触发时间异常: refId={refId}, {ex.Message}");
            }

            LogHelper.Warning($"检测节点未能从图像节点读取触发时间: 变量refId={refId}");
            return DateTime.MaxValue;
        }

        /// <summary>
        /// 兜底解析：执行完子节点后遍历检测节点自身子树，取首个启用图像节点（相机/图像接收）的"采集时间"输出。
        /// 用于图像采集节点未作为检测节点直接子节点、OnChildExecuted 钩子未捕获到的场景。
        /// </summary>
        private VariableDefine ResolveCollectionDefineFromChildren()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return null;

                var selfTree = ReferenceEquals(taskTree.Data, ElementNode)
                    ? taskTree
                    : taskTree.FindPostorder(node => ReferenceEquals(node, ElementNode));
                if (selfTree == null)
                    return null;

                VariableDefine found = null;
                selfTree.Preorder(r =>
                {
                    if (found != null)
                        return false;

                    if (r == null || !r.IsEnable)
                        return true;

                    if (r.NodeType == "ReceiveImageElementNode" || r.NodeType == "CameraElementNode")
                    {
                        found = r.GetOutputs()?.FirstOrDefault(o => o.Name == "采集时间");
                        if (found != null)
                            return false;
                    }

                    return true;
                });

                return found;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"检测节点解析采集时间变量失败: {ex.Message}");
                return null;
            }
        }

        #endregion

        #region 日志写入

        /// <summary>
        /// 写入阶段日志
        /// </summary>
        private void WriteStageLog(DetectionScopeContext ctx, DetectionEvent startEvent, DetectionEvent endEvent)
        {
            bool isFirstStage = ctx.ScopeIndex == 0;
            bool isResultStage = ctx.IsResultStage;
            var firstStageStart = LogWriteManager.Instance.GetStageStartEvent(ctx.StationName, ctx.DetectionName, 0);
            var startTime = firstStageStart?.Time ?? startEvent.Time;
            LogWriteManager.Instance.EnqueueStageLog(ctx.StationName, ctx.DetectionName, startEvent, endEvent, isFirstStage, isResultStage, startTime);
        }

        /// <summary>
        /// 判断是否为最后一个非结果阶段
        /// </summary>
        private static bool IsLastNonResultScope(DetectionScopeContext ctx)
        {
            return !ctx.IsResultStage && ctx.ScopeIndex == ctx.TotalScopes - 2;
        }

        /// <summary>
        /// 向流程日志写入一条检测相关内容，受"流程日志"开关控制。
        /// 流程日志关闭时检测节点不再向流程日志写入触发/阶段内容。
        /// </summary>
        private void EnqueueDetectionProcessLog(DetectionScopeContext ctx, string content, DateTime time)
        {
            if (StartUp.ParamModel != null && !StartUp.ParamModel.ProcessLogEnabled)
                return;

            LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName, content, time);
        }

        /// <summary>
        /// 最后一个算法阶段开始时调用：所有算法阶段的触发时间均已采集完毕，
        /// 先写"触发结束"流程日志（时间戳=最后一次触发时间，早于算法阶段完成时间），再写入触发CT。
        /// 保证流程日志按真实时间顺序显示：触发结束在算法阶段结束之前
        /// </summary>
        private void WriteTriggerCTAndEnd(DetectionScopeContext ctx)
        {
            // 写"触发结束"流程日志（供时间日志生成器提取触发结束时间）
            var allTriggers = LogWriteManager.Instance.GetAllTriggerTimes(ctx.StationName, ctx.DetectionName);
            var triggerEndTime = allTriggers.Count > 0 ? allTriggers.Max() : DateTime.Now;
            EnqueueDetectionProcessLog(ctx,
                $"\t\t\t<{ctx.DetectionName}>触发结束", triggerEndTime);

            LogWriteManager.Instance.EnqueueTriggerCT(ctx.StationName, ctx.DetectionName);

            // 写触发日志End行（语义为触发结束，时间戳=最后一次触发时间，与流程日志"触发结束"一致）
            LogWriteManager.Instance.EnqueueTriggerLogEnd(ctx.StationName, ctx.DetectionName, triggerEndTime);
        }

        /// <summary>
        /// 写入算法阶段CT + 算法阶段结束
        /// "触发结束"流程日志已由最后一个算法阶段开始时（CollectAndLogTrigger 之后）写入
        /// </summary>
        private void WriteAlgorithmStageEnd(DetectionScopeContext ctx, DetectionEvent endEvent)
        {
            var allPairs = LogWriteManager.Instance.GetAllStagePairs(ctx.StationName, ctx.DetectionName);
            double algoCTMs = 0;
            foreach (var (s, e) in allPairs)
            {
                if (s != null && e != null)
                    algoCTMs += (e.Time - s.Time).TotalMilliseconds;
            }

            LogWriteManager.Instance.EnqueueStageCTLog(ctx.StationName, ctx.DetectionName, algoCTMs, endEvent.Time);
            EnqueueDetectionProcessLog(ctx,
                $"\t\t\t\t\t<{ctx.DetectionName}>算法阶段结束", endEvent.Time);
        }

        /// <summary>
        /// 写入结果阶段：阶段End行 + 检测日志阶段汇总 + 结果阶段结束
        /// "触发开始/触发结束/触发日志End行"已由算法阶段开始/结束时写入
        /// </summary>
        private void WriteResultStageEntries(DetectionScopeContext ctx, DetectionEvent endEvent)
        {
            var allTriggers = LogWriteManager.Instance.GetAllTriggerTimes(ctx.StationName, ctx.DetectionName);
            var firstTriggerTime = allTriggers.Count > 0 ? allTriggers.Min() : endEvent.Time;

            // 写阶段日志End行
            LogWriteManager.Instance.EnqueueStageEndLine(ctx.StationName, ctx.DetectionName, endEvent.Time);

            // 统一生成完整的检测日志（Start、触发条目、算法阶段、结果阶段、CT、End 均由缓存事件批量生成）
            LogWriteManager.Instance.GenerateAndEnqueueDetectionLog(ctx.StationName, ctx.DetectionName, firstTriggerTime, endEvent.Time);

            // 写"结果阶段结束"流程日志（供时间日志生成器提取结果阶段结束时间）
            EnqueueDetectionProcessLog(ctx,
                $"\t\t\t\t\t\t\t<{ctx.DetectionName}>结果阶段结束", endEvent.Time);
        }

        #endregion
    }

    /// <summary>
    /// 检测节点范围上下文
    /// </summary>
    internal class DetectionScopeContext
    {
        public string StationName { get; set; } = "默认工位";
        public string DetectionName { get; set; } = string.Empty;
        public string TaskTreeName { get; set; } = string.Empty;
        /// <summary>当前scope索引（从0开始）</summary>
        public int ScopeIndex { get; set; }
        /// <summary>同流程scope总数</summary>
        public int TotalScopes { get; set; }
        /// <summary>是否为结果阶段（最后一个scope）</summary>
        public bool IsResultStage => ScopeIndex == TotalScopes - 1;
        /// <summary>阶段名称</summary>
        public string StageName => "算法阶段".ToLanguage() + $"{ScopeIndex + 1}";

        /// <summary>
        /// 转换为DetectionContext（兼容LogWriteManager缓存接口）
        /// </summary>
        public DetectionContext ToDetectionContext()
        {
            return new DetectionContext
            {
                StationName = StationName,
                DetectionName = DetectionName,
                TaskTreeName = TaskTreeName,
                PairIndex = ScopeIndex * 2,
                TotalNodes = TotalScopes * 2,
                IsLastPair = IsResultStage
            };
        }
    }
}

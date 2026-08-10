using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 检测日志节点执行语句，负责采集触发时间与阶段事件并缓存，供检测日志生成器在流程结束时统一生成三类日志。
    /// 执行流程：解析上下文 → 采集触发时间（阶段开始节点）→ 构造阶段事件 → 入缓存 → 分配输出
    /// </summary>
    internal class DetectionLogNodeStatement : BaseStatement
    {
        private DetectionLogNode AlgElementNode { get; set; }
        private CancellationTokenSource cancellation = new CancellationTokenSource();
        private StringBuilder outputMessage = new StringBuilder();
        private IVariableScope _variableScope;
        private IWorkflowDesigner _workflowDesigner;
        private BoTree<AElementNode> _cachedTaskTree;
        private DetectionContext _cachedContext;

        // 结果阶段占用节点数：奇数节点最后1个为结果阶段（仅有开始），偶数节点最后2个为结果阶段（开始+结束）
        // 以下偏移量表示"最后一个非结果阶段"的开始/结束索引相对 TotalNodes 的偏移
        private const int LastNonResultStartOffsetOdd = 3;   // 奇数节点：最后一个非结果阶段开始索引 = TotalNodes - 3
        private const int LastNonResultStartOffsetEven = 4;  // 偶数节点：最后一个非结果阶段开始索引 = TotalNodes - 4
        private const int LastNonResultEndOffsetOdd = 2;     // 奇数节点：最后一个非结果阶段结束索引 = TotalNodes - 2
        private const int LastNonResultEndOffsetEven = 3;    // 偶数节点：最后一个非结果阶段结束索引 = TotalNodes - 3

        public DetectionLogNodeStatement(DetectionLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（工位名、检测名、配对索引、总数等），避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                _cachedTaskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (_cachedTaskTree == null)
                    return;

                BoTree<AElementNode> taskTree = _cachedTaskTree;
                string taskTreeName = taskTree?.Data?.Name ?? string.Empty;

                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault() ?? "默认工位";
                string detectionName = LogElementNodeHelper.GetCameraInfo(taskTreeName) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(detectionName))
                {
                    LogHelper.Debug($"无法识别检测名: {taskTreeName}");
                    detectionName = "未命名检测";
                }

                var indexResult = CalculateIndexAndTotal(taskTree);
                int pairIndex = indexResult.Index;
                int total = indexResult.Total;

                bool isLastPair;
                if (total < 2)
                    isLastPair = false;
                else if (total % 2 == 1)
                    isLastPair = pairIndex == total - 1;
                else
                    isLastPair = pairIndex >= total - 2;

                _cachedContext = new DetectionContext
                {
                    StationName = stationName,
                    DetectionName = detectionName,
                    TaskTreeName = taskTreeName,
                    PairIndex = pairIndex,
                    TotalNodes = total,
                    IsLastPair = isLastPair
                };
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"检测日志节点解析上下文失败: {ex.Message}");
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
                SetResultNG($"执行异常: {ex.Message}");
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
            return re;
        }

        /// <summary>
        /// 核心执行逻辑：解析上下文 → 采集触发时间 → 构造事件 → 入缓存 → 分配输出
        /// </summary>
        internal ExecutionResult InnerRun()
        {
            try
            {

                // 检查是否启用检测日志打印
                if (StartUp.ParamModel != null && !StartUp.ParamModel.DetectionLogEnabled)
                {
                    LogHelper.Debug($"检测日志打印已禁用，跳过写入");
                    return ExecutionResult.Success;
                }

                // 1. 校验输入
                if (AlgElementNode.Inputs == null)
                {
                    LogHelper.Debug("检测日志节点参数为空");
                    return ExecutionResult.Error;
                }

                // 2. 使用构造时缓存的任务树与检测上下文
                if (_cachedTaskTree == null || _cachedContext == null)
                    return ExecutionResult.Error;

                // 2.1 清空输出
                outputMessage.Clear();

                // 3. 使用缓存的检测上下文
                var ctx = _cachedContext;

                // 4. 构造阶段事件
                var stageEvent = new DetectionEvent
                {
                    Time = System.DateTime.Now,
                    Type = ctx.IsStartNode ? DetectionEventType.StageStart : DetectionEventType.StageEnd,
                    PairIndex = ctx.PairIndex,
                    StageName = ctx.StageName
                };

                // 5. 采集触发时间（仅阶段开始节点且非结果节点）
                DateTime? triggerTime = null;
                if (ctx.IsStartNode && !ctx.IsLastPair)
                {
                    var rawTime = CollectNearestImageReceiveTime(_variableScope, _cachedTaskTree);
                    if (rawTime != DateTime.MaxValue)
                        triggerTime = rawTime;
                }

                // 5.1. 第一阶段开始（PairIndex==0）时：先打印触发日志Start行 + 清除上一轮缓存
                //      （必须在 CacheDetectionEvent 之前，否则会误清除本轮刚入缓存的事件）
                if (ctx.IsStartNode && !ctx.IsLastPair && ctx.PairIndex == 0)
                {
                    var triggerLogStartTime = triggerTime ?? stageEvent.Time;
                    if (!triggerTime.HasValue)
                    {
                        LogHelper.Warning($"检测日志未采集到触发时间，使用阶段开始时间写入触发日志Start: 工位={ctx.StationName}, 检测={ctx.DetectionName}");
                    }
                    LogWriteManager.Instance.EnqueueTriggerLogStart(ctx.StationName, ctx.DetectionName, triggerLogStartTime);
                }

                // 6. 入缓存
                var events = new List<DetectionEvent> { stageEvent };
                if (triggerTime.HasValue)
                {
                    events.Add(new DetectionEvent
                    {
                        Time = triggerTime.Value,
                        Type = DetectionEventType.Trigger,
                        PairIndex = ctx.PairIndex,
                        StageName = ctx.StageName
                    });
                }
                LogWriteManager.Instance.CacheDetectionEvent(ctx, events);

                // 7. 流程日志写入（按节点位置判断，每项每轮每相机仅写入一次）
                //    注意：触发日志Start行已在步骤5.1中提前调用，此处不再重复调用
                WriteProcessLogEntries(ctx, stageEvent, triggerTime, alreadyWroteTriggerLogStart: ctx.IsStartNode && !ctx.IsLastPair && ctx.PairIndex == 0);

                // 8. 分配输出
                AssignOutputs(ctx);

                return ExecutionResult.Success;
            }
            catch (System.Exception ex)
            {
                SetResultNG($"执行异常: {ex.Message}");
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 流程日志写入

        /// <summary>
        /// 按节点位置写入流程日志条目，每项每轮每相机仅写入一次：
        /// - 触发开始：第一阶段开始（PairIndex==0）
        /// - 触发结束：最后一个非结果阶段开始（获取到最后一次触发时间后立即写入）
        /// - 算法阶段结束：最后一个非结果阶段结束（或2节点时的结果结束）
        /// - 结果阶段结束：结果节点最后一个执行
        /// </summary>
        private void WriteProcessLogEntries(DetectionContext ctx, DetectionEvent stageEvent, DateTime? triggerTime, bool alreadyWroteTriggerLogStart = false)
        {
            // --- 触发日志 Start（第一阶段开始） ---
            // 注：当 alreadyWroteTriggerLogStart=true 时已在 CacheDetectionEvent 之前提前调用（用于先清缓存），此处跳过
            if (!alreadyWroteTriggerLogStart && ctx.IsStartNode && !ctx.IsLastPair && ctx.PairIndex == 0)
            {
                var triggerLogStartTime = triggerTime ?? stageEvent.Time;
                if (!triggerTime.HasValue)
                {
                    LogHelper.Warning($"检测日志未采集到触发时间，使用阶段开始时间写入触发日志Start: 工位={ctx.StationName}, 检测={ctx.DetectionName}");
                }
                LogWriteManager.Instance.EnqueueTriggerLogStart(ctx.StationName, ctx.DetectionName, triggerLogStartTime);
            }

            // --- 触发开始（第一阶段开始且有触发时间） ---
            if (triggerTime.HasValue && ctx.PairIndex == 0)
            {
                LogWriteManager.Instance.ClearTriggerTracking(ctx.StationName, ctx.DetectionName);
                LogWriteManager.Instance.EnqueueTriggerLogEntries(ctx.StationName, ctx.DetectionName, new List<System.DateTime> { triggerTime.Value });
                LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                    $"\t<{ctx.DetectionName}>触发开始", triggerTime.Value);
            }

            // --- 后续阶段开始的触发时间（写入触发日志，不写触发开始） ---
            if (triggerTime.HasValue && ctx.PairIndex > 0)
            {
                LogWriteManager.Instance.EnqueueTriggerLogEntries(ctx.StationName, ctx.DetectionName, new List<System.DateTime> { triggerTime.Value });
            }

            // --- 触发结束（最后一个非结果阶段开始，获取到最后一次触发时间后立即写入） ---
            if (triggerTime.HasValue && IsLastNonResultStageStart(ctx))
            {
                LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                    $"\t\t\t<{ctx.DetectionName}>触发结束", triggerTime.Value);
            }

            // --- 阶段日志（所有阶段结束节点） ---
            if (ctx.IsEndNode)
            {
                WriteStageLog(ctx, stageEvent);
            }

            // --- 算法阶段结束（最后一个非结果阶段结束） ---
            if (ctx.IsEndNode && IsLastNonResultStageEnd(ctx))
            {
                WriteDetectLast(ctx, stageEvent);
            }

            // --- 结果阶段结束（结果节点最后执行） ---
            if (ctx.IsLastPair && ctx.PairIndex == ctx.TotalNodes - 1)
            {
                WriteResultStageEntries(ctx, stageEvent);
            }
        }

        /// <summary>
        /// 写入阶段日志
        /// </summary>
        private void WriteStageLog(DetectionContext ctx, DetectionEvent stageEvent)
        {
            var startEvent = LogWriteManager.Instance.GetStageStartEvent(ctx.StationName, ctx.DetectionName, ctx.PairIndex - 1);
            bool isFirstStage = ctx.PairIndex == 1;
            bool isResultStage = ctx.IsLastPair;
            var firstStageStart = LogWriteManager.Instance.GetStageStartEvent(ctx.StationName, ctx.DetectionName, 0);
            var startTime = firstStageStart?.Time ?? stageEvent.Time;
            LogWriteManager.Instance.EnqueueStageLog(ctx.StationName, ctx.DetectionName, startEvent, stageEvent, isFirstStage, isResultStage, startTime);
        }

        /// <summary>
        /// 判断当前节点是否为最后一个非结果阶段的开始节点
        /// 即结果阶段前的最后一个阶段开始节点，用于在获取到最后一次触发时间后写入触发last
        /// </summary>
        private static bool IsLastNonResultStageStart(DetectionContext ctx)
        {
            if (ctx.TotalNodes <= 2)
                return false;

            // 奇数节点：最后1个为结果阶段（仅有开始），最后一个非结果开始索引 = TotalNodes - 3
            // 偶数节点：最后2个为结果阶段（开始+结束），最后一个非结果开始索引 = TotalNodes - 4
            int lastNormalStartIndex = ctx.TotalNodes % 2 == 1 ? ctx.TotalNodes - LastNonResultStartOffsetOdd : ctx.TotalNodes - LastNonResultStartOffsetEven;
            return ctx.IsStartNode && ctx.PairIndex == lastNormalStartIndex;
        }

        /// <summary>
        /// 判断当前节点是否为最后一个非结果阶段的结束节点
        /// 即结果阶段前的最后一个阶段结束节点，用于写入检测last
        /// </summary>
        private static bool IsLastNonResultStageEnd(DetectionContext ctx)
        {
            if (ctx.TotalNodes <= 2)
                return ctx.TotalNodes == 2 && ctx.IsLastPair;

            // 奇数节点：最后1个为结果阶段（仅有开始），最后一个非结果结束索引 = TotalNodes - 2
            // 偶数节点：最后2个为结果阶段（开始+结束），最后一个非结果结束索引 = TotalNodes - 3
            int lastNormalEndIndex = ctx.TotalNodes % 2 == 1 ? ctx.TotalNodes - LastNonResultEndOffsetOdd : ctx.TotalNodes - LastNonResultEndOffsetEven;
            return !ctx.IsLastPair && ctx.PairIndex == lastNormalEndIndex;
        }

        /// <summary>
        /// 写入检测last（使用当前阶段结束时间），并向阶段日志写入算法阶段CT
        /// </summary>
        private void WriteDetectLast(DetectionContext ctx, DetectionEvent stageEvent)
        {
            // 计算算法阶段CT（各算法阶段耗时之和）
            // WriteDetectLast 在最后一个非结果阶段结束时调用，此时结果阶段尚未执行，
            // GetAllStagePairs 返回的已经是全部算法阶段配对，无需再排除结果阶段。
            var allPairs = LogWriteManager.Instance.GetAllStagePairs(ctx.StationName, ctx.DetectionName);
            double algoCTMs = 0;
            var sb = new StringBuilder();
            sb.AppendLine($"[算法阶段CT调试] 检测={ctx.DetectionName}, TotalNodes={ctx.TotalNodes}, allPairs.Count={allPairs.Count}");
            for (int i = 0; i < allPairs.Count; i++)
            {
                var (s, e) = allPairs[i];
                double ms = 0;
                if (s != null && e != null)
                    ms = (e.Time - s.Time).TotalMilliseconds;
                algoCTMs += ms;
                sb.AppendLine($"  pair[{i}] StartPairIndex={s?.PairIndex}, EndPairIndex={e?.PairIndex}, StartTime={s?.Time:HH:mm:ss.fff}, EndTime={e?.Time:HH:mm:ss.fff}, Duration={ms:F1}");
            }
            sb.AppendLine($"  algoCTMs={algoCTMs:F1}");
            LogHelper.Debug(sb.ToString());

            // 向阶段日志写入算法阶段CT
            LogWriteManager.Instance.EnqueueStageCTLog(ctx.StationName, ctx.DetectionName, algoCTMs, stageEvent.Time);

            // 向流程日志写入算法阶段结束
            LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                $"\t\t\t\t\t<{ctx.DetectionName}>算法阶段结束", stageEvent.Time);
        }

        /// <summary>
        /// 写入结果阶段的日志：End行 + 检测日志 + 结果阶段结束
        /// </summary>
        private void WriteResultStageEntries(DetectionContext ctx, DetectionEvent stageEvent)
        {
            var allTriggers = LogWriteManager.Instance.GetAllTriggerTimes(ctx.StationName, ctx.DetectionName);
            var firstTriggerTime = allTriggers.Count > 0 ? allTriggers.Min() : stageEvent.Time;
            var triggerEndTime = allTriggers.Count > 0 ? allTriggers.Max() : stageEvent.Time;

            LogWriteManager.Instance.EnqueueEndLine(ctx.StationName, ctx.DetectionName, firstTriggerTime, triggerEndTime, stageEvent.Time);
            LogWriteManager.Instance.GenerateAndEnqueueDetectionLog(ctx.StationName, ctx.DetectionName, firstTriggerTime, stageEvent.Time);
            LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                $"\t\t\t\t\t\t\t<{ctx.DetectionName}>结果阶段结束", stageEvent.Time);
        }

        #endregion

        #region 上下文解析

        /// <summary>
        /// 前序遍历任务树，统计同类型 DetectionLogNode 节点，返回当前节点的次序索引与总节点数
        /// </summary>
        private (int Index, int Total) CalculateIndexAndTotal(BoTree<AElementNode> taskTree)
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

            LogHelper.Debug($"检测日志节点: 同类型节点数量={sameTypeNodes.Count}, 当前节点索引={index}");
            return (index, sameTypeNodes.Count);
        }

        #endregion

        #region 触发时间采集

        /// <summary>
        /// 遍历任务树，收集最近的已启用的图像接收节点的输出时间作为触发时间
        /// </summary>
        /// <param name="variableScope"></param>
        /// <param name="taskTree"></param>
        /// <returns></returns>
        private DateTime CollectNearestImageReceiveTime(IVariableScope variableScope, BoTree<AElementNode> taskTree)
        {
            var times = new List<DateTime>();
            taskTree.Preorder(new Func<AElementNode, bool>(node =>
            {
                if (node == null)
                    return true;

                // 跳过当前节点自身
                if (ReferenceEquals(node, AlgElementNode))
                    return false;

                // 筛选启用的图像接收节点
                if ((node.NodeType == "ReceiveImageElementNode" || node.NodeType == "CameraElementNode") && node.IsEnable)
                {
                    var outputs = node.GetOutputs();
                    foreach (var item in outputs)
                    {
                        if (item.Name == "采集时间")
                        {
                            var value = item == null ? null : variableScope.WaitVariable(cancellation, item, 1);
                            if (value is SwDatetimeValue datetimeValue)
                            {
                                times.Add(datetimeValue.Result);
                            }
                            else
                            {
                                LogHelper.Warning($"检测日志未能从图像节点读取触发时间: 节点={node.Name}, 类型={node.NodeType}");
                            }
                            break;
                        }
                    }
                }
                return true;
            }));

            return times.Count > 0 ? times.Max() : DateTime.MaxValue;
        }

        #endregion

        #region 输出分配

        /// <summary>
        /// 分配节点输出变量：输出文本（阶段描述）
        /// </summary>
        private void AssignOutputs(DetectionContext ctx)
        {
            var desc = ctx.IsStartNode ? $"{ctx.StageName}开始" : $"{ctx.StageName}结束";
            if (ctx.IsLastPair)
                desc += "（结果节点）";

            outputMessage.Append(desc);
            Assign(1, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

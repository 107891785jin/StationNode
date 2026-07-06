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

        public DetectionLogNodeStatement(DetectionLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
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
            catch (System.Exception)
            {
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
                // 1. 校验输入
                if (AlgElementNode.Inputs == null)
                {
                    LogHelper.Debug("检测日志节点参数为空");
                    return ExecutionResult.Error;
                }

                // 2. 获取执行依赖
                var variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
                var workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var taskTree = workflowDesigner.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return ExecutionResult.Error;

                // 3. 解析检测上下文
                var ctx = BuildDetectionContext(taskTree);
                if (ctx == null)
                    return ExecutionResult.Error;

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
                    var rawTime = CollectNearestImageReceiveTime(variableScope, taskTree);
                    if (rawTime != DateTime.MaxValue)
                        triggerTime = rawTime;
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

                // 7. 实时打印
                // 7.1 第一阶段开始节点（索引0）：打印 Start（使用首次触发时间）
                if (ctx.IsStartNode && !ctx.IsLastPair && ctx.PairIndex == 0)
                {
                    LogWriteManager.Instance.EnqueueTriggerLogStart(ctx.StationName, ctx.DetectionName, triggerTime.Value);
                }

                // 7.2 触发时间写入：实时写入触发日志 + 写入流程日志<相机x>触发first/last
                if (triggerTime.HasValue)
                {
                    // 实时写入触发日志文件
                    LogWriteManager.Instance.EnqueueTriggerLogEntries(ctx.StationName, ctx.DetectionName, new List<System.DateTime> { triggerTime.Value });

                    // 首次触发时写入流程日志<相机x>触发first（每个相机仅一次）
                    if (LogWriteManager.Instance.TryMarkTriggerFirst(ctx.StationName, ctx.DetectionName))
                    {
                        LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                            $"\t<{ctx.DetectionName}>触发first", triggerTime.Value);
                    }

                    // 仅在最后一个非结果阶段开始时写入<相机x>触发last（一次）
                    // 单数：最后一个非结果阶段开始索引 = TotalNodes - 3
                    // 双数：最后一个非结果阶段开始索引 = TotalNodes - 4
                    int lastNonResultStartIndex = ctx.TotalNodes % 2 == 1 ? ctx.TotalNodes - 3 : ctx.TotalNodes - 4;
                    if (ctx.PairIndex == lastNonResultStartIndex)
                    {
                        LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                            $"\t\t\t<{ctx.DetectionName}>触发last", triggerTime.Value);
                    }
                }

                // 7.3 阶段结束节点：第一阶段结束打印 Start + 阶段日志，后续仅打印阶段日志，结果阶段也打印
                if (ctx.IsEndNode)
                {
                    var startEvent = LogWriteManager.Instance.GetStageStartEvent(ctx.StationName, ctx.DetectionName, ctx.PairIndex - 1);
                    bool isFirstStage = ctx.PairIndex == 1;
                    bool isResultStage = ctx.IsLastPair;
                    // 第一阶段结束时 Start 行使用第一阶段开始时间
                    var firstStageStart = LogWriteManager.Instance.GetStageStartEvent(ctx.StationName, ctx.DetectionName, 0);
                    var startTime = firstStageStart?.Time ?? stageEvent.Time;
                    LogWriteManager.Instance.EnqueueStageLog(ctx.StationName, ctx.DetectionName, startEvent, stageEvent, isFirstStage, isResultStage, startTime);

                    // 结果节点前的最后一次阶段结束时写入<相机x>检测last
                    // 单数：最后一个正常阶段结束索引 = TotalNodes - 2
                    // 双数：最后一个正常阶段结束索引 = TotalNodes - 3，或只有2个节点时在结果阶段结束时写入
                    int lastNormalEndIndex = ctx.TotalNodes % 2 == 1 ? ctx.TotalNodes - 2 : ctx.TotalNodes - 3;
                    bool isLastNonResultEnd = !ctx.IsLastPair && ctx.PairIndex == lastNormalEndIndex;
                    bool isTwoNodesResultEnd = ctx.TotalNodes == 2 && ctx.IsLastPair;
                    if (isLastNonResultEnd || isTwoNodesResultEnd)
                    {
                        LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName, $"\t\t\t\t\t<{ctx.DetectionName}>检测last", stageEvent.Time);
                    }
                }

                // 7.4 结果节点：最后一个节点执行后写入 End + 检测日志 + <相机x>汇总结束
                if (ctx.IsLastPair && ctx.PairIndex == ctx.TotalNodes - 1)
                {
                    // 触发日志 End = 最后一次触发时间；阶段日志/检测日志 End = 结果阶段完成时间
                    // 触发日志 Start = 首次触发时间；检测日志 Start = 首次触发时间
                    var allTriggers = LogWriteManager.Instance.GetAllTriggerTimes(ctx.StationName, ctx.DetectionName);
                    var firstTriggerTime = allTriggers.Count > 0 ? allTriggers.Min() : stageEvent.Time;
                    var triggerEndTime = allTriggers.Count > 0 ? allTriggers.Max() : stageEvent.Time;
                    var stageEndTime = stageEvent.Time;

                    LogWriteManager.Instance.EnqueueEndLine(ctx.StationName, ctx.DetectionName, triggerEndTime, stageEndTime);
                    LogWriteManager.Instance.GenerateAndEnqueueDetectionLog(ctx.StationName, ctx.DetectionName, firstTriggerTime, stageEndTime);
                    LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName, $"\t\t\t\t\t\t\t<{ctx.DetectionName}>汇总队列", stageEndTime);
                }

                // 6. 分配输出
                AssignOutputs(ctx);

                return ExecutionResult.Success;
            }
            catch (System.Exception ex)
            {
                LogHelper.Error("检测日志节点执行异常", ex);
                return ExecutionResult.Error;
            }
        }

        #region 上下文解析

        /// <summary>
        /// 从任务树中解析检测上下文：工位名、检测名、配对索引、是否末对
        /// </summary>
        private DetectionContext BuildDetectionContext(object taskTreeObj)
        {
            dynamic taskTree = taskTreeObj;
            string taskTreeName = taskTree?.Data?.Name ?? string.Empty;

            // 提取工位名
            string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault() ?? "默认工位";

            // 提取检测名（尖括号内容）
            string detectionName = LogElementNodeHelper.GetDetectionName(taskTreeName);
            if (string.IsNullOrWhiteSpace(detectionName))
            {
                LogHelper.Debug($"无法识别检测名: {taskTreeName}");
                detectionName = "未命名检测";
            }

            // 计算配对索引与同检测流程内 DetectionLogNode 总数
            var indexResult = CalculateIndexAndTotal((object)taskTree);
            int pairIndex = indexResult.Index;
            int total = indexResult.Total;

            // 计算是否为结果节点：
            // 双数：最后两个节点为结果阶段（开始+结束）
            // 单数：最后一个节点单独作为结果阶段开始（缺少结果阶段结束）
            bool isLastPair;
            if (total < 2)
                isLastPair = false;
            else if (total % 2 == 1)
                isLastPair = pairIndex == total - 1;
            else
                isLastPair = pairIndex >= total - 2;

            return new DetectionContext
            {
                StationName = stationName,
                DetectionName = detectionName,
                TaskTreeName = taskTreeName,
                PairIndex = pairIndex,
                TotalNodes = total,
                IsLastPair = isLastPair
            };
        }

        /// <summary>
        /// 前序遍历任务树，统计同类型 DetectionLogNode 节点，返回当前节点的次序索引与总节点数
        /// </summary>
        private (int Index, int Total) CalculateIndexAndTotal(dynamic taskTree)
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
        private DateTime CollectNearestImageReceiveTime(IVariableScope variableScope, dynamic taskTree)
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
                    var currentTime = (variableScope.WaitVariable(cancellation, outputs.LastOrDefault(), 50) as SwDatetimeValue)?.Result ?? System.DateTime.Now;
                    times.Add(currentTime);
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

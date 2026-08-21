using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 检测日志节点执行范围（参考状态节点）
    /// 仅统计该节点开始执行时间和结束执行时间作为阶段开始结束
    /// 执行流程：记录开始时间 → 执行子节点 → 记录结束时间 → 写入阶段日志/检测日志
    /// </summary>
    public class DetectionLogNodeScope : BaseScope
    {
        private DetectionLogNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IVariableScope _variableScope;
        private StringBuilder outputMessage = new StringBuilder();

        /// <summary>缓存的执行上下文</summary>
        private DetectionScopeContext _cachedContext;

        public DetectionLogNodeScope()
            : base()
        {
        }

        public DetectionLogNodeScope(AElementNode elementNode) : base(elementNode)
        {
            AlgElementNode = (DetectionLogNode)elementNode;
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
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
        /// 执行：记录开始时间 → 执行子节点 → 记录结束时间 → 写入日志
        /// </summary>
        public override ExecutionResult Run()
        {
            try
            {
                // 检查是否启用检测日志打印
                if (StartUp.ParamModel != null && !StartUp.ParamModel.DetectionLogEnabled)
                {
                    LogHelper.Debug($"检测日志打印已禁用，跳过日志写入");
                    return ExecuteChildrenOnly();
                }

                var ctx = _cachedContext;
                if (ctx == null)
                {
                    SetResultNG("无法解析检测上下文".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 0. 每个算法阶段开始时：采集触发时间 + 写触发日志/检测日志触发条目 + 缓存触发事件
                //    结果阶段不采集触发时间
                if (!ctx.IsResultStage)
                {
                    CollectAndLogTrigger(ctx);

                    // 最后一个算法阶段：采集到最后一次触发时间后写入触发CT
                    if (IsLastNonResultScope(ctx))
                    {
                        LogWriteManager.Instance.EnqueueTriggerCT(ctx.StationName, ctx.DetectionName);
                    }
                }

                // 1. 记录阶段开始时间
                var startTime = DateTime.Now;
                var stageStartEvent = new DetectionEvent
                {
                    Time = startTime,
                    Type = DetectionEventType.StageStart,
                    PairIndex = ctx.ScopeIndex * 2,
                    StageName = ctx.StageName
                };
                LogWriteManager.Instance.CacheDetectionEvent(ctx.ToDetectionContext(), new List<DetectionEvent> { stageStartEvent });

                // 2. 执行子节点
                outputMessage.Clear();
                var childResult = ExecuteChildren();

                // 3. 记录阶段结束时间
                var endTime = DateTime.Now;
                var stageEndEvent = new DetectionEvent
                {
                    Time = endTime,
                    Type = DetectionEventType.StageEnd,
                    PairIndex = ctx.ScopeIndex * 2 + 1,
                    StageName = ctx.StageName
                };
                LogWriteManager.Instance.CacheDetectionEvent(ctx.ToDetectionContext(), new List<DetectionEvent> { stageEndEvent });

                // 4. 写入阶段日志
                WriteStageLog(ctx, stageStartEvent, stageEndEvent);

                // 4.5 实时写入检测日志算法阶段/结果阶段行（带间隔）
                LogWriteManager.Instance.EnqueueDetectionLogStageEntry(
                    ctx.StationName, ctx.DetectionName, stageEndEvent.Time, ctx.StageName, ctx.IsResultStage);

                // 5. 最后一个非结果阶段结束：写入算法阶段CT + 算法阶段结束
                if (IsLastNonResultScope(ctx))
                {
                    WriteAlgorithmStageEnd(ctx, stageEndEvent);
                }

                // 6. 结果阶段（最后一个scope）：写入End行 + 检测日志 + 结果阶段结束
                if (ctx.IsResultStage)
                {
                    WriteResultStageEntries(ctx, stageEndEvent);
                }

                // 7. 分配输出
                AssignOutputs(ctx);

                if (childResult.IsSuccess())
                    SetResultOK();
                else
                    SetResultNG();

                return childResult;
            }
            catch (Exception ex)
            {
                SetResultNG("执行异常，".ToLanguage() + ex.Message);
                Assign(1, new SwBooleanVariableValue(false));
                TipExtension.Error("检测节点执行异常".ToLanguage());
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 仅执行子节点（日志禁用时）
        /// </summary>
        private ExecutionResult ExecuteChildrenOnly()
        {
            ExecutionResult re = ExecutionResult.Success;
            for (int i = 0; i < Statements.Count; i++)
            {
                IStatement item = Statements[i];
                if (this.Cancellation.IsCancellationRequested)
                {
                    item?.ElementNode?.SetRunResultState(EnumRunResultState.Cancel);
                    SetResultNG("中途退出".ToLanguage());
                    return ExecutionResult.Error;
                }
                if (!item.ElementNode.IsEnable)
                    continue;
                var result = ExecuteStatement(item);
                if (result.IsError())
                    re = ExecutionResult.Error;
            }
            if (re.IsError())
                SetResultNG();
            else
                SetResultOK();
            return re;
        }

        /// <summary>
        /// 执行所有子节点
        /// </summary>
        private ExecutionResult ExecuteChildren()
        {
            ExecutionResult re = ExecutionResult.Success;
            for (int i = 0; i < Statements.Count; i++)
            {
                IStatement item = Statements[i];
                if (this.Cancellation.IsCancellationRequested)
                {
                    item?.ElementNode?.SetRunResultState(EnumRunResultState.Cancel);
                    SetResultNG("中途退出".ToLanguage());
                    return ExecutionResult.Error;
                }
                if (this.IsSkipOnce())
                    return this.SetErrorMessage("外部原因，跳过本次执行操作。".ToLanguage());
                if (!item.ElementNode.IsEnable)
                    continue;
                var result = ExecuteStatement(item);
                if (result.Status != EnumExecutionStatus.Success)
                {
                    if (result.Status == EnumExecutionStatus.Skip)
                    {
                        LogHandler.Info(string.Format("执行({0})跳过，".ToLanguage(), item.Text));
                        continue;
                    }
                    if (!result.IsError())
                        SetResultNG();
                    else
                        SetResultOK();
                    for (int j = i + 1; j < Statements.Count; j++)
                        Statements[j].SetRunResultState(EnumRunResultState.None);
                    LogHandler.Error(string.Format("执行({0})中途退出，".ToLanguage(), item.Text));
                    return result;
                }
                if (result.IsError())
                    re = ExecutionResult.Error;
            }
            if (re.IsError())
                SetResultNG();
            else
                SetResultOK();
            return re;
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
                if (!string.IsNullOrWhiteSpace(AlgElementNode.NodeType) && r.NodeType == AlgElementNode.NodeType)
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
        /// 采集触发时间并写入触发日志/检测日志触发条目 + 缓存触发事件
        /// 在第一个算法阶段开始时调用（替代原采集节点）
        /// </summary>
        private void CollectAndLogTrigger(DetectionScopeContext ctx)
        {
            // 1. 采集触发时间
            var triggerTime = CollectNearestImageReceiveTime(_variableScope, _workflowDesigner?.GetTaskTree(ElementNode));
            if (triggerTime == DateTime.MaxValue)
            {
                LogHelper.Warning($"检测节点未采集到触发时间: 工位={ctx.StationName}, 检测={ctx.DetectionName}");
                triggerTime = DateTime.Now;
            }

            // 2. 写入触发日志条目（首次触发时内部自动写Start行 + 清缓存 + 写"触发开始"流程日志 + 同步写检测日志触发条目）
            LogWriteManager.Instance.EnqueueTriggerLogEntries(ctx.StationName, ctx.DetectionName,
                new List<DateTime> { triggerTime });

            // 3. 缓存触发事件（供检测日志生成使用）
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
        }

        /// <summary>
        /// 遍历任务树，收集最近的已启用的图像接收节点的输出时间作为触发时间
        /// </summary>
        private DateTime CollectNearestImageReceiveTime(IVariableScope variableScope, BoTree<AElementNode> taskTree)
        {
            if (taskTree == null)
                return DateTime.MaxValue;

            var times = new List<DateTime>();
            taskTree.Preorder(new Func<AElementNode, bool>(node =>
            {
                if (node == null)
                    return true;
                if (ReferenceEquals(node, AlgElementNode))
                    return false;

                if ((node.NodeType == "ReceiveImageElementNode" || node.NodeType == "CameraElementNode") && node.IsEnable)
                {
                    var outputs = node.GetOutputs();
                    foreach (var item in outputs)
                    {
                        if (item.Name == "采集时间")
                        {
                            var value = item == null ? null : variableScope.WaitVariable(Cancellation, item, 1);
                            if (value is SwDatetimeValue datetimeValue)
                                times.Add(datetimeValue.Result);
                            else
                                LogHelper.Warning($"检测节点未能从图像节点读取触发时间: 节点={node.Name}, 类型={node.NodeType}");
                            break;
                        }
                    }
                }
                return true;
            }));

            return times.Count > 0 ? times.Max() : DateTime.MaxValue;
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
        /// 写入算法阶段CT + 算法阶段结束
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
            LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                $"\t\t\t\t\t<{ctx.DetectionName}>算法阶段结束", endEvent.Time);
        }

        /// <summary>
        /// 写入结果阶段：触发结束流程日志 + 触发日志End行 + 阶段End行 + 检测日志阶段汇总 + 结果阶段结束
        /// "触发开始"流程日志已由检测节点第一个算法阶段开始时写入
        /// </summary>
        private void WriteResultStageEntries(DetectionScopeContext ctx, DetectionEvent endEvent)
        {
            var allTriggers = LogWriteManager.Instance.GetAllTriggerTimes(ctx.StationName, ctx.DetectionName);
            var firstTriggerTime = allTriggers.Count > 0 ? allTriggers.Min() : endEvent.Time;
            var triggerEndTime = allTriggers.Count > 0 ? allTriggers.Max() : endEvent.Time;

            // 写"触发结束"流程日志（供时间日志生成器提取触发结束时间）
            LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                $"\t\t\t<{ctx.DetectionName}>触发结束", triggerEndTime);

            // 写触发日志End行（Start和触发条目已由检测节点第一个算法阶段开始时写入，End由结果阶段补上）
            LogWriteManager.Instance.EnqueueTriggerLogEnd(ctx.StationName, ctx.DetectionName, endEvent.Time);

            // 写阶段日志End行
            LogWriteManager.Instance.EnqueueStageEndLine(ctx.StationName, ctx.DetectionName, endEvent.Time);

            // 生成检测日志CT+End（Start、触发条目、算法阶段、结果阶段行已实时写入）
            LogWriteManager.Instance.GenerateAndEnqueueDetectionLog(ctx.StationName, ctx.DetectionName, firstTriggerTime, endEvent.Time);

            // 写"结果阶段结束"流程日志（供时间日志生成器提取结果阶段结束时间）
            LogWriteManager.Instance.EnqueueDetectionProcessLog(ctx.StationName, ctx.DetectionName,
                $"\t\t\t\t\t\t\t<{ctx.DetectionName}>结果阶段结束", endEvent.Time);
        }

        #endregion

        #region 输出分配

        private void AssignOutputs(DetectionScopeContext ctx)
        {
            var desc = ctx.IsResultStage ? $"{ctx.StageName}（结果阶段）" : ctx.StageName;
            outputMessage.Append(desc);
            Assign(1, new SwTextVariableValue(outputMessage.ToString()));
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
        public string StageName => "算法阶段".ToLanguage()+ $"{ScopeIndex + 1}";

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

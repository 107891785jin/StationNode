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

        /// <summary>初始化阶段缓存的图像节点"采集时间"变量refid（实测运行期不变化，运行期直接使用，避免每次遍历任务树）</summary>
        private string _collectionRefId;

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

                // 0. 本轮首个检测阶段：先清除上一轮残留事件，再缓存本轮 StageStart
                //    （顺序不能颠倒，否则首个阶段的开始事件会被清掉，检测日志缺失"算法阶段1"）
                if (ctx.ScopeIndex == 0)
                    LogWriteManager.Instance.ResetDetectionEvents(ctx.StationName, ctx.DetectionName);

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

                // 0. 每个算法阶段开始时：采集触发时间 + 写触发日志/检测日志触发条目 + 缓存触发事件
                //    结果阶段不采集触发时间
                if (!ctx.IsResultStage)
                {
                    CollectAndLogTrigger(ctx);

                    // 最后一个算法阶段：采集完所有触发时间后，写"触发结束"流程日志 + 写入触发CT
                    if (IsLastNonResultScope(ctx))
                    {
                        WriteTriggerCTAndEnd(ctx);
                    }
                }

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

                // 初始化阶段解析并缓存采集时间变量的refid：实测运行期refid不变，运行时直接使用，避免每次遍历任务树
                CacheCollectionRefId(dynamicTree, _cachedContext);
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
        /// 采集触发时间并写入触发日志/检测日志触发条目 + 缓存触发事件
        /// 在第一个算法阶段开始时调用（替代原采集节点）
        /// </summary>
        private void CollectAndLogTrigger(DetectionScopeContext ctx)
        {
            // 1. 采集触发时间（执行完子节点后实时遍历子节点定位图像节点，并读取其"采集时间"变量）
            var triggerTime = CollectNearestImageReceiveTime(ctx);
            if (triggerTime == DateTime.MaxValue)
            {
                LogHelper.Warning($"检测节点未采集到触发时间: 工位={ctx.StationName}, 检测={ctx.DetectionName}");
                triggerTime = DateTime.Now;
            }

            // 2. 写入触发日志条目（首次触发时内部自动写Start行 + 清缓存），并返回首次触发时间
            var firstTriggerTime = LogWriteManager.Instance.EnqueueTriggerLogEntries(ctx.StationName, ctx.DetectionName,
                new List<DateTime> { triggerTime });

            // 3. 首次触发时写"触发开始"流程日志（供时间日志生成器提取触发开始时间），受流程日志开关控制
            if (firstTriggerTime != null)
                EnqueueDetectionProcessLog(ctx, $"\t<{ctx.DetectionName}>触发开始", firstTriggerTime.Value);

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
        /// 初始化阶段解析并缓存采集时间变量 refid：定位检测节点自身，在自身子树内取首个启用图像节点
        /// （相机/图像接收）的"采集时间"输出，缓存其引用标识。实测运行期 refid 不变化，故只解析一次。
        /// 最后一个检测节点（结果阶段）仅用于汇总数据，不采集触发时间，直接跳过。
        /// 说明：图像采集节点与算法节点均配置在检测节点子节点下，不能再用"从任务树根先序遍历、
        /// 遇到检测节点停止"的旧逻辑——先序会先访问检测节点本身，此时尚未访问其图像子节点，
        /// 结果要么为空，要么误命中检测节点之前其他工位的图像节点。
        /// </summary>
        private void CacheCollectionRefId(BoTree<AElementNode> taskTree, DetectionScopeContext ctx)
        {
            try
            {
                if (taskTree == null || ctx == null)
                    return;

                // 最后一个检测节点（结果阶段）用于汇总数据，不采集触发时间，不需要缓存采集时间变量
                if (ctx.IsResultStage)
                    return;

                // 1. 定位检测节点自身（后序查找：子先父后，深层优先，不会误命中其它节点）
                BoTree<AElementNode> selfTree = ReferenceEquals(taskTree.Data, AlgElementNode)
                    ? taskTree
                    : taskTree.FindPostorder(node => ReferenceEquals(node, AlgElementNode));

                if (selfTree == null)
                {
                    LogHelper.Warning($"检测日志节点未在任务树中定位到自身: 工位={ctx.StationName}, 检测={ctx.DetectionName}, 节点={AlgElementNode?.Name}");
                    return;
                }

                // 2. 只在自身子树内按文档顺序（即子节点执行顺序）取第一个启用图像节点的"采集时间"输出
                var collectionDefine = FindFirstCollectionTimeDefine(selfTree);
                if (collectionDefine == null)
                {
                    LogHelper.Warning($"检测日志节点未找到启用图像节点的采集时间输出: 工位={ctx.StationName}, 检测={ctx.DetectionName}, 节点={AlgElementNode?.Name}");
                    return;
                }

                // 3. 节点输出变量以 Id（即 NodeOutputId）作为引用键，RefId 可能为空
                string refId = !string.IsNullOrWhiteSpace(collectionDefine.RefId)
                    ? collectionDefine.RefId
                    : collectionDefine.Id;

                if (string.IsNullOrWhiteSpace(refId))
                {
                    LogHelper.Warning($"检测日志节点采集时间输出缺少引用标识: 工位={ctx.StationName}, 检测={ctx.DetectionName}, 输出={collectionDefine.Name}");
                    return;
                }

                _collectionRefId = refId;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"检测日志节点解析采集时间变量失败: 工位={ctx?.StationName}, 检测={ctx?.DetectionName}, {ex.Message}");
            }
        }

        /// <summary>
        /// 在指定子树内深度优先查找第一个已启用图像节点的"采集时间"输出。
        /// 已禁用的节点不会被调度执行、其变量也不会被写入，因此整棵子树直接跳过；
        /// 遍历顺序与 Statements 执行顺序一致，保证命中的是运行期真正写入的变量。
        /// </summary>
        private static VariableDefine FindFirstCollectionTimeDefine(BoTree<AElementNode> tree)
        {
            if (tree?.Data == null || !tree.Data.IsEnable)
                return null;

            if (IsImageNode(tree.Data))
            {
                var define = FindCollectionTimeOutput(tree.Data);
                if (define != null)
                    return define;
            }

            foreach (var child in tree.Children)
            {
                var define = FindFirstCollectionTimeDefine(child);
                if (define != null)
                    return define;
            }

            return null;
        }

        /// <summary>是否为可能输出"采集时间"的图像节点</summary>
        private static bool IsImageNode(AElementNode node)
        {
            return node != null
                && (node.NodeType == "ReceiveImageElementNode" || node.NodeType == "CameraElementNode");
        }

        /// <summary>取节点输出中的"采集时间"变量定义</summary>
        private static VariableDefine FindCollectionTimeOutput(AElementNode node)
        {
            var outputs = node.GetOutputs();
            if (outputs == null)
                return null;

            foreach (var item in outputs)
            {
                if (item?.Name == "采集时间")
                    return item;
            }

            return null;
        }

        /// <summary>
        /// 读取采集时间：直接使用初始化阶段缓存的 refId 读取变量当前值（实测运行期 refId 不变化），
        /// 只有变量值需要每次执行重新读取，不再遍历任务树。
        /// </summary>
        private DateTime CollectNearestImageReceiveTime(DetectionScopeContext ctx)
        {
            // 1. 使用初始化阶段缓存的 refId（未缓存到说明初始化已告警，此处交由外层统一提示"未采集到触发时间"）
            string refId = _collectionRefId;
            if (string.IsNullOrWhiteSpace(refId))
                return DateTime.MaxValue;

            // 2. 按 refId 实时读取变量当前值（运行期每次触发都会刷新该变量）
            var datetimeValue = ReadCollectionTime(refId);
            if (datetimeValue != null)
            {
                return datetimeValue.Result;
            }

            LogHelper.Warning($"检测节点未能从图像节点读取触发时间: 工位={ctx?.StationName}, 检测={ctx?.DetectionName}, 变量refId={refId}");
            return DateTime.MaxValue;
        }

        /// <summary>
        /// 按refid解析读取采集时间变量，查找顺序：全局变量 → 系统变量 → 节点输出变量
        /// </summary>
        private SwDatetimeValue ReadCollectionTime(string refId)
        {
            if (string.IsNullOrEmpty(refId))
                return null;

            try
            {
                var globalVb = SdkServices.GlobalVariableManager.Get(refId);
                if (globalVb != null)
                    return SdkServices.VariableScope.WaitVariable(globalVb) as SwDatetimeValue;

                var systemVb = SdkServices.SystemVariableManager.GetVariableDefineById(refId);
                if (systemVb != null)
                    return SdkServices.VariableScope.WaitVariable(systemVb) as SwDatetimeValue;

                var elementNode = _workflowDesigner?.GetVariableElementNode(refId);
                if (elementNode != null)
                {
                    var outputs = elementNode.GetOutputs();
                    var targetOutput = outputs?.FirstOrDefault(o => o.Id == refId);
                    if (targetOutput != null)
                        return _variableScope.WaitVariable(Cancellation, targetOutput, 1) as SwDatetimeValue;
                }

                // 兜底：按引用标识直接取值（节点输出变量的 Id 即 NodeOutputId，与节点输出映射取值方式一致）
                return _variableScope.WaitVariable(Cancellation, refId, 1) as SwDatetimeValue;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"检测节点读取采集时间变量异常: refId={refId}, {ex.Message}");
            }

            return null;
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

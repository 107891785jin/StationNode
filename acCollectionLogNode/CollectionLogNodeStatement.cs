using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 采集日志节点执行语句，负责采集触发时间并打印触发日志。
    /// 执行流程：解析上下文 → 采集触发时间 → 缓存触发事件 → 写入触发日志 → 分配输出
    /// 注意：采集节点在循环中执行（只有一个节点），触发计数从收到开始信号时重置，
    ///       首次触发由 EnqueueTriggerLogEntries 内部自动判断并写入Start行。
    /// </summary>
    internal class CollectionLogNodeStatement : BaseStatement
    {
        private CollectionLogNode AlgElementNode { get; set; }
        private IVariableScope _variableScope;
        private IWorkflowDesigner _workflowDesigner;
        private CollectionContext _cachedContext;

        public CollectionLogNodeStatement(CollectionLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            ResolveCachedContext();
        }

        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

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
                SetResultNG($"执行异常: {ex.Message}");
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
            return re;
        }

        internal ExecutionResult InnerRun()
        {
            try
            {
                if (StartUp.ParamModel != null && !StartUp.ParamModel.DetectionLogEnabled)
                {
                    LogHelper.Debug($"检测日志打印已禁用，跳过采集节点");
                    return ExecutionResult.Success;
                }

                if (AlgElementNode.Inputs == null)
                {
                    LogHelper.Debug("采集日志节点参数为空");
                    return ExecutionResult.Error;
                }

                var ctx = _cachedContext;
                if (ctx == null)
                    return ExecutionResult.Error;

                // 1. 采集触发时间
                var triggerTime = CollectNearestImageReceiveTime(_variableScope, _workflowDesigner?.GetTaskTree(ElementNode));
                if (triggerTime == DateTime.MaxValue)
                {
                    LogHelper.Warning($"采集节点未采集到触发时间: 工位={ctx.StationName}, 检测={ctx.DetectionName}");
                    triggerTime = DateTime.Now;
                }

                // 2. 写入触发日志条目（首次触发时内部自动写Start行 + 清缓存 + 写"触发开始"流程日志 + 同步写检测日志触发条目）
                LogWriteManager.Instance.EnqueueTriggerLogEntries(ctx.StationName, ctx.DetectionName,
                    new List<DateTime> { triggerTime });

                // 3. 缓存触发事件（供检测日志生成使用，PairIndex由触发计数决定）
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

                // 4. 分配输出
                Assign(1, new SwDatetimeValue { Result = triggerTime });

                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                SetResultNG($"执行异常: {ex.Message}");
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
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

                _cachedContext = new CollectionContext
                {
                    StationName = stationName,
                    DetectionName = detectionName,
                    TaskTreeName = taskTreeName
                };
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"采集日志节点解析上下文失败: {ex.Message}");
            }
        }

        #endregion

        #region 触发时间采集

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
                                LogHelper.Warning($"采集节点未能从图像节点读取触发时间: 节点={node.Name}, 类型={node.NodeType}");
                            break;
                        }
                    }
                }
                return true;
            }));

            return times.Count > 0 ? times.Max() : DateTime.MaxValue;
        }

        #endregion
    }

    /// <summary>
    /// 采集节点执行上下文
    /// </summary>
    internal class CollectionContext
    {
        public string StationName { get; set; } = "默认工位";
        public string DetectionName { get; set; } = string.Empty;
        public string TaskTreeName { get; set; } = string.Empty;
    }
}

using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 接收汇总队列节点执行语句
    /// 执行流程：解析上下文 → 查找队列组 → 等待所有列有数据 → 出队 → 分配输出
    /// 在结束流程中阻塞等待所有检测流程的完成信号
    /// </summary>
    internal class ReceiveSummaryQueueNodeStatement : BaseStatement
    {
        private ReceiveSummaryQueueNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IDataQueueManager _dataQueueManager;
        private StringBuilder outputMessage = new StringBuilder();

        /// <summary>缓存的队列组Id</summary>
        private string _cachedGroupId;
        /// <summary>缓存的所有列Id列表</summary>
        private List<string> _cachedColumnIds;
        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;
        /// <summary>缓存的列数</summary>
        private int _cachedColumnCount;

        public ReceiveSummaryQueueNodeStatement(ReceiveSummaryQueueNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _dataQueueManager = ContainerBuilderHelper.Resolve<IDataQueueManager>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树、工位名、队列组Id、所有列Id，避免每次执行都重复查找
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                BoTree<AElementNode> taskTreeDynamic = taskTree;
                string taskTreeName = taskTreeDynamic?.Data?.Name ?? string.Empty;

                _cachedStationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();

                if (string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    LogHelper.Warning("接收汇总队列节点无法获取工位名称");
                    return;
                }

                ResolveQueueAndColumns();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"接收汇总队列节点解析上下文失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 查找汇总队列组和所有列
        /// </summary>
        private void ResolveQueueAndColumns()
        {
            try
            {
                if (_dataQueueManager == null || string.IsNullOrWhiteSpace(_cachedStationName))
                    return;

                string groupName = $"[{_cachedStationName}]汇总队列";
                var groups = _dataQueueManager.GetDataQueueGroups();
                if (groups == null)
                    return;

                var targetGroup = groups.FirstOrDefault(g => g?.Name == groupName);
                if (targetGroup == null)
                {
                    LogHelper.Warning($"接收汇总队列节点未找到队列组: {groupName}");
                    return;
                }

                _cachedGroupId = targetGroup.Id;

                var columns = targetGroup.Data;
                if (columns != null)
                {
                    _cachedColumnIds = columns.Select(c => c.Id).ToList();
                    _cachedColumnCount = _cachedColumnIds.Count;
                }

                if (_cachedColumnCount == 0)
                    LogHelper.Warning($"接收汇总队列节点队列组[{groupName}]没有列");
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"接收汇总队列节点查找队列失败: {ex.Message}");
            }
        }

        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

        public override ExecutionResult Run()
        {
            try
            {
                outputMessage.Clear();

                // 1. 校验缓存上下文
                if (string.IsNullOrWhiteSpace(_cachedGroupId))
                {
                    outputMessage.Append("未找到汇总队列组");
                    SetResultNG(outputMessage.ToString());
                    Assign(1, new SwBooleanVariableValue(false));
                    Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                if (_cachedColumnIds == null || _cachedColumnCount == 0)
                {
                    outputMessage.Append("汇总队列组没有检测列");
                    SetResultNG(outputMessage.ToString());
                    Assign(1, new SwBooleanVariableValue(false));
                    Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                // 2. 读取参数
                int timeoutMs = AlgElementNode.Inputs?.TimeoutMs ?? -1;
                int pollIntervalMs = AlgElementNode.Inputs?.PollIntervalMs ?? 100;
                if (pollIntervalMs <= 0)
                    pollIntervalMs = 100;

                // 3. 阻塞等待所有列有数据
                var waitResult = WaitForAllColumnsHaveData(timeoutMs, pollIntervalMs);

                if (Cancellation?.IsCancellationRequested == true)
                {
                    outputMessage.Append("接收汇总队列被取消");
                    SetResultNG(outputMessage.ToString());
                    Assign(1, new SwBooleanVariableValue(false));
                    Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                if (!waitResult.Success)
                {
                    outputMessage.Append($"等待超时: {waitResult.Message}");
                    SetResultNG(outputMessage.ToString());
                    Assign(1, new SwBooleanVariableValue(false));
                    Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                // 4. 出队所有列
                var dequeueTask = new DataQueueDequeueTask
                {
                    QueueId = _cachedGroupId,
                    ColumnIds = _cachedColumnIds.ToArray()
                };

                var dequeueInfo = _dataQueueManager.Dequeue(dequeueTask);

                int receivedCount = dequeueInfo?.Items?.Count ?? 0;
                outputMessage.Append($"已接收汇总信号: 工位={_cachedStationName}, 检测数={_cachedColumnCount}, 接收={receivedCount}");
                LogHelper.Debug(outputMessage.ToString());

                Assign(1, new SwBooleanVariableValue(true));
                Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"接收汇总队列节点执行异常", ex);
                outputMessage.Append($"执行异常: {ex.Message}");
                SetResultNG(outputMessage.ToString());
                Assign(1, new SwBooleanVariableValue(false));
                Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 阻塞等待所有列都有数据
        /// </summary>
        private (bool Success, string Message) WaitForAllColumnsHaveData(int timeoutMs, int pollIntervalMs)
        {
            var startTime = DateTime.Now;

            while (Cancellation?.IsCancellationRequested != true)
            {
                // 检查所有列是否都有数据
                bool allHaveData = true;
                var emptyColumns = new List<int>();

                for (int i = 0; i < _cachedColumnIds.Count; i++)
                {
                    int length = _dataQueueManager.GetDataQueueColumnCurrentLength(_cachedGroupId, _cachedColumnIds[i]);
                    if (length <= 0)
                    {
                        allHaveData = false;
                        emptyColumns.Add(i + 1);
                    }
                }

                if (allHaveData)
                    return (true, "所有检测列均有数据");

                // 检查超时
                if (timeoutMs > 0)
                {
                    var elapsed = (DateTime.Now - startTime).TotalMilliseconds;
                    if (elapsed >= timeoutMs)
                    {
                        return (false, $"等待超时({timeoutMs}ms)，未就绪的检测列: {string.Join(", ", emptyColumns)}");
                    }
                }

                // 等待下次轮询
                Thread.Sleep(pollIntervalMs);
            }

            return (false, "已被取消");
        }
    }
}

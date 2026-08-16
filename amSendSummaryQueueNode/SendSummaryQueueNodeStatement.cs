using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 发送汇总队列节点执行语句
    /// 执行流程：解析上下文 → 查找队列组和列 → 入队信号 → 分配输出
    /// 在检测流程中发送检测完成信号到对应工位的汇总队列
    /// </summary>
    internal class SendSummaryQueueNodeStatement : BaseStatement
    {
        private SendSummaryQueueNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IDataQueueManager _dataQueueManager;
        private StringBuilder outputMessage = new StringBuilder();

        /// <summary>缓存的队列组Id</summary>
        private string _cachedGroupId;
        /// <summary>缓存的列Id</summary>
        private string _cachedColumnId;
        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;
        /// <summary>缓存的检测名</summary>
        private string _cachedDetectionName;

        public SendSummaryQueueNodeStatement(SendSummaryQueueNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _dataQueueManager = ContainerBuilderHelper.Resolve<IDataQueueManager>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树、工位名、检测名、队列组Id、列Id，避免每次执行都重复查找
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
                _cachedDetectionName = LogElementNodeHelper.GetCameraInfo(taskTreeName) ?? string.Empty;

                if (string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    LogHelper.Warning("发送汇总队列节点无法获取工位名称");
                    return;
                }

                // 查找队列组和列
                ResolveQueueAndColumn();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"发送汇总队列节点解析上下文失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 查找汇总队列组和对应检测列
        /// </summary>
        private void ResolveQueueAndColumn()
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
                    LogHelper.Warning($"发送汇总队列节点未找到队列组: {groupName}");
                    return;
                }

                _cachedGroupId = targetGroup.Id;

                // 查找匹配的列：优先精确匹配检测名，其次按编号匹配"检测N"
                if (!string.IsNullOrWhiteSpace(_cachedDetectionName))
                {
                    var columns = targetGroup.Data;
                    if (columns != null)
                    {
                        // 精确匹配
                        var col = columns.FirstOrDefault(c => c?.Name == _cachedDetectionName);
                        if (col == null)
                        {
                            // 按编号匹配：从检测名中提取数字，查找"检测N"
                            int num = VariableHelper.ExtractNumberSuffix(_cachedDetectionName, "");
                            if (num > 0)
                            {
                                string colName = $"检测{num}";
                                col = columns.FirstOrDefault(c => c?.Name == colName);
                            }
                        }

                        if (col != null)
                        {
                            _cachedColumnId = col.Id;
                        }
                        else
                        {
                            LogHelper.Warning($"发送汇总队列节点未找到匹配的列: 检测名={_cachedDetectionName}, 队列组={groupName}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"发送汇总队列节点查找队列失败: {ex.Message}");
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
                    Assign(0, new SwBooleanVariableValue(false));
                    Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                if (string.IsNullOrWhiteSpace(_cachedColumnId))
                {
                    outputMessage.Append($"未找到检测[{_cachedDetectionName}]对应的队列");
                    SetResultNG(outputMessage.ToString());
                    Assign(0, new SwBooleanVariableValue(false));
                    Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                // 2. 获取发送值：优先使用引用变量，其次使用手动填写的值，最后默认"1"
                string sendValue = "1";
                var refKey = AlgElementNode.Inputs?.SendValueKey;
                if (!string.IsNullOrWhiteSpace(refKey))
                {
                    // 引用了文本变量，解析变量值
                    sendValue = VariableHelper.ResolveTextVariableValue(refKey, Cancellation, "发送汇总队列读取文本变量失败");
                    if (string.IsNullOrWhiteSpace(sendValue))
                    {
                        outputMessage.Append($"引用变量值读取失败");
                        SetResultNG(outputMessage.ToString());
                        Assign(0, new SwBooleanVariableValue(false));
                        Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                        return ExecutionResult.Error;
                    }
                }
                else
                {
                    // 未引用变量，使用手动填写的值
                    sendValue = AlgElementNode.Inputs?.SendValue;
                    if (string.IsNullOrWhiteSpace(sendValue))
                        sendValue = "1";
                }

                // 3. 入队
                var enqueParam = new DataQueueEnqueParam
                {
                    QueueId = _cachedGroupId
                };
                enqueParam.Items.Add(new DataQueueEnqueItem
                {
                    ColumnId = _cachedColumnId,
                    Value = new SwTextVariableValue(sendValue)
                });

                _dataQueueManager.Enqueue(enqueParam);

                outputMessage.Append($"已发送汇总信号: 工位={_cachedStationName}, 检测={_cachedDetectionName}, 值={sendValue}");
                LogHelper.Debug(outputMessage.ToString());

                Assign(0, new SwBooleanVariableValue(true));
                Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"发送汇总队列节点执行异常", ex);
                outputMessage.Append($"执行异常: {ex.Message}");
                SetResultNG(outputMessage.ToString());
                Assign(0, new SwBooleanVariableValue(false));
                Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                return ExecutionResult.Error;
            }
        }
    }
}

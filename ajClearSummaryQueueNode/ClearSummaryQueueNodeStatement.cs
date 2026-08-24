using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 清空汇总队列节点执行语句
    /// 执行流程：解析上下文 → 查找工位汇总队列组 → 清空对应检测队列
    /// 仅清空该工位汇总队列（不涉及图像队列，图像队列下版本启用）
    /// </summary>
    internal class ClearSummaryQueueNodeStatement : BaseStatement
    {
        private ClearSummaryQueueNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IDataQueueManager _dataQueueManager;
        private StringBuilder outputMessage = new StringBuilder();

        /// <summary>缓存的队列组Id</summary>
        private string _cachedGroupId;
        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;

        public ClearSummaryQueueNodeStatement(ClearSummaryQueueNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _dataQueueManager = SdkServices.DataQueueManager;
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树、工位名、队列组Id，避免每次执行都重复查找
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
                    LogHelper.Warning("清空汇总队列节点无法获取工位名称");
                    return;
                }

                ResolveQueue();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"清空汇总队列节点解析上下文失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 查找该工位的汇总队列组Id
        /// </summary>
        private void ResolveQueue()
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
                    LogHelper.Warning($"清空汇总队列节点未找到队列组: {groupName}");
                    return;
                }

                _cachedGroupId = targetGroup.Id;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"清空汇总队列节点查找队列失败: {ex.Message}");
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

                // 2. 取消检测
                if (Cancellation?.IsCancellationRequested == true)
                {
                    outputMessage.Append("清空汇总队列被取消");
                    SetResultNG(outputMessage.ToString());
                    Assign(1, new SwBooleanVariableValue(false));
                    Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                // 3. 清空该工位的汇总队列组（全部检测列）
                _dataQueueManager.ClearData(_cachedGroupId);

                outputMessage.Append($"已清空汇总队列: 工位={_cachedStationName}, 队列=[{_cachedStationName}]汇总队列");
                LogHelper.Debug(outputMessage.ToString());

                Assign(1, new SwBooleanVariableValue(true));
                Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"清空汇总队列节点执行异常", ex);
                outputMessage.Append($"执行异常: {ex.Message}");
                SetResultNG(outputMessage.ToString());
                Assign(1, new SwBooleanVariableValue(false));
                Assign(2, new SwTextVariableValue(outputMessage.ToString()));
                return ExecutionResult.Error;
            }
        }
    }
}
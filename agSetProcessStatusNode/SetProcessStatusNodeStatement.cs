using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 设置流程状态节点（统一）执行逻辑。
    /// 根据流程类型与同类型节点次序自动确定目标状态：
    /// 开始流程：设置为 1
    /// 结束流程：第 1 个设置为 2，后续设置为 0
    /// 其他流程：设置为 0
    /// </summary>
    internal class SetProcessStatusNodeStatement : BaseStatement
    {
        private SetProcessStatusNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IGlobalVariableManager _globalVariableManager;
        private string _cachedTaskTreeName;
        private bool _cachedIsInitFlow;
        private string _cachedStationName;
        private ProcessType? _cachedProcessType;
        private int _cachedCurrentIndex;
        /// <summary>缓存的当前工位流程状态变量（非初始化流程时使用）</summary>
        private VariableDefine _cachedStatusVariable;

        public SetProcessStatusNodeStatement(SetProcessStatusNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（流程名、是否初始化流程、工位名、流程类型、节点次序、状态变量等），避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                BoTree<AElementNode> taskTreeDynamic = taskTree;
                _cachedTaskTreeName = taskTreeDynamic.Data.Name;
                _cachedIsInitFlow = _cachedTaskTreeName.Contains("初始化".ToLanguage());
                _cachedStationName = LogElementNodeHelper.GetStationSegments(_cachedTaskTreeName).FirstOrDefault();
                _cachedProcessType = LogElementNodeHelper.GetProcessTypeByContains(_cachedTaskTreeName);
                _cachedCurrentIndex = CalculateCurrentIndex(taskTreeDynamic);

                // 同步节点名称
                string nodeName;
                if (_cachedIsInitFlow)
                {
                    nodeName = "设置流程状态为".ToLanguage() + "0";
                }
                else
                {
                    double targetStatus = ResolveTargetStatus(_cachedProcessType, _cachedCurrentIndex);
                    nodeName = "设置流程状态为".ToLanguage() + (int)targetStatus;
                }
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;

                // 非初始化流程时预查找当前工位的状态变量
                if (!_cachedIsInitFlow && !string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    var statusVars = VariableHelper.FindGlobalVariables(_cachedStationName, "流程状态".ToLanguage());
                    if (statusVars.Length > 0)
                        _cachedStatusVariable = statusVars[0];
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"设置流程状态节点解析上下文失败: {ex.Message}");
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
                // 1. 使用构造时缓存的任务树信息
                if (_cachedTaskTreeName == null)
                {
                    SetResultNG("无法获取任务树".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 初始化流程：将所有工位的流程状态全部重置为 0
                if (_cachedIsInitFlow)
                {
                    return ResetAllStationStatus();
                }

                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    SetResultNG("无法获取工位名称".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 2. 使用构造时缓存的流程类型与节点次序
                var processType = _cachedProcessType;
                int currentIndex = _cachedCurrentIndex;

                // 3. 根据流程类型和次序确定目标状态
                double targetStatus = ResolveTargetStatus(processType, currentIndex);

                // 4. 使用构造时缓存的状态变量并赋值
                if (_cachedStatusVariable == null)
                {
                    SetResultNG($"未找到工位[{stationName}]的状态变量");
                    return ExecutionResult.Error;
                }

                VariableHelper.SetGlobalVariableValue(_cachedStatusVariable.Id, targetStatus, _cachedStatusVariable.VariableType);

                LogHelper.Debug($"设置流程状态: 工位={stationName}, 流程={processType}, 次序={currentIndex}, 目标值={targetStatus}");
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("设置流程状态节点执行异常", ex);
                SetResultNG("执行异常:".ToLanguage()+ ex.Message);
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 根据流程类型和节点次序确定目标状态值
        /// 开始流程：1
        /// 结束流程：第 1 个=2，后续=0
        /// 其他流程：0
        /// </summary>
        private static double ResolveTargetStatus(ProcessType? processType, int currentIndex)
        {
            if (processType == ProcessType.Start)
                return 1;

            if (processType == ProcessType.End)
                return currentIndex == 0 ? 2 : 0;

            return 0;
        }

        /// <summary>
        /// 初始化流程：将所有工位的流程状态变量全部重置为 0
        /// </summary>
        private ExecutionResult ResetAllStationStatus()
        {
            try
            {
                var allVars = _globalVariableManager.GlobalVariableDefines;
                if (allVars == null)
                {
                    SetResultNG("无法获取全局变量列表".ToLanguage());
                    return ExecutionResult.Error;
                }

                string statusKey = "流程状态".ToLanguage();
                int count = 0;
                foreach (var vd in allVars)
                {
                    if (string.IsNullOrWhiteSpace(vd.Name))
                        continue;

                    if (!vd.Name.Contains(statusKey))
                        continue;

                    VariableHelper.SetGlobalVariableValue(vd.Id, 0.0, vd.VariableType);
                    count++;
                }

                LogHelper.Debug($"初始化流程：已重置 {count} 个流程状态变量为 0");
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("初始化流程重置状态异常", ex);
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                return ExecutionResult.Error;
            }
        }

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

            return index;
        }
    }
}

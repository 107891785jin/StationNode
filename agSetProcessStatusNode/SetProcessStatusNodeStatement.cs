using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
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

        public SetProcessStatusNodeStatement(SetProcessStatusNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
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
                // 1. 解析任务树与工位名称
                var workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var taskTree = workflowDesigner.GetTaskTree(ElementNode);
                if (taskTree == null)
                {
                    SetResultNG("无法获取任务树");
                    return ExecutionResult.Error;
                }

                dynamic taskTreeDynamic = taskTree;
                string taskTreeName = taskTreeDynamic.Data.Name;

                // 初始化流程：将所有工位的流程状态全部重置为 0
                if (taskTreeName.Contains("初始化".ToLanguage()))
                {
                    return ResetAllStationStatus();
                }

                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    SetResultNG("无法获取工位名称");
                    return ExecutionResult.Error;
                }

                // 2. 识别流程类型
                var processType = LogElementNodeHelper.GetProcessTypeByContains(taskTreeName);

                // 3. 计算当前节点在同类型节点中的次序
                int currentIndex = CalculateCurrentIndex(taskTreeDynamic);

                // 4. 根据流程类型和次序确定目标状态
                double targetStatus = ResolveTargetStatus(processType, currentIndex);

                // 5. 同步节点名称
                string nodeName = $"设置流程状态为{(int)targetStatus}";
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;

                // 6. 查找状态变量并赋值
                var statusVars = VariableHelper.FindGlobalVariables(stationName, "流程状态");
                if (statusVars.Length == 0)
                {
                    SetResultNG($"未找到工位[{stationName}]的状态变量");
                    return ExecutionResult.Error;
                }

                var varDef = statusVars[0];
                VariableHelper.SetGlobalVariableValue(varDef.Id, targetStatus, varDef.VariableType);

                LogHelper.Debug($"设置流程状态: 工位={stationName}, 流程={processType}, 次序={currentIndex}, 目标值={targetStatus}");
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("设置流程状态节点执行异常", ex);
                SetResultNG($"执行异常: {ex.Message}");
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
                var globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var allVars = globalVariableManager.GlobalVariableDefines;
                if (allVars == null)
                {
                    SetResultNG("无法获取全局变量列表");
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

                // 同步节点名称
                string nodeName = "设置流程状态为0";
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;

                LogHelper.Debug($"初始化流程：已重置 {count} 个流程状态变量为 0");
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("初始化流程重置状态异常", ex);
                SetResultNG($"执行异常: {ex.Message}");
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 前序遍历任务树，统计同类型节点数量并确定当前节点的次序索引
        /// </summary>
        private int CalculateCurrentIndex(dynamic taskTree)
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

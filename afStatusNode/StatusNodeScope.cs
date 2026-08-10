using System;
using System.Linq;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 状态节点执行范围：根据流程类型和节点次序，读取全局变量状态值，满足条件时执行子节点
    /// </summary>
    public class StatusNodeScope : BaseScope
    {
        public StatusNodeScope()
            : base()
        {
        }

        public StatusNodeScope(AElementNode elementNode) : base(elementNode)
        {
        }

        public override object Clone()
        {
            StatusNodeScope scope = new StatusNodeScope(this.ElementNode);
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
        /// 执行：先检查状态条件，满足时才执行子节点
        /// </summary>
        public override ExecutionResult Run()
        {
            try
            {
                // 1. 解析流程上下文
                var workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var taskTree = workflowDesigner.GetTaskTree(ElementNode);
                if (taskTree == null)
                {
                    this.SetResultNG("无法获取任务树".ToLanguage());
                    return ExecutionResult.Error;
                }

                BoTree<AElementNode> taskTreeDynamic = taskTree;
                string taskTreeName = taskTreeDynamic.Data.Name;

                // 2. 提取工位名称
                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    this.SetResultNG("无法提取工位名称".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 3. 识别流程类型
                var processType = LogElementNodeHelper.GetProcessTypeByContains(taskTreeName);
                if (processType == null)
                {
                    this.SetResultNG("无法识别流程类型".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 4. 计算当前节点在同类型节点中的次序
                int currentIndex = CalculateCurrentIndex(taskTreeDynamic);

                // 5. 从全局变量读取 [工位xxx]状态 的值
                double statusValue = ReadStationStatus(stationName);
                LogHelper.Debug($"状态节点: 工位={stationName}, 流程类型={processType}, 次序={currentIndex}, 状态值={statusValue}");

                // 6. 根据流程类型和次序判断是否应该执行
                double expectedStatus = GetExpectedStatus(processType.Value, currentIndex);
                string nodeName = $"判断流程状态为{expectedStatus}";
                if (expectedStatus != -1 && ElementNode.Name != nodeName)
                    ElementNode.Name = nodeName;

                bool shouldExecute = CheckShouldExecute(processType.Value, currentIndex, statusValue);

                if (!shouldExecute)
                {
                    LogHelper.Debug($"状态节点: 条件不满足，跳过子节点执行");
                    this.SetResultOK();
                    Assign(1,new SwBooleanVariableValue(false));
                    return ExecutionResult.Success;
                }

                // 7. 条件满足，执行子节点
                LogHelper.Debug($"状态节点: 条件满足，开始执行子节点");
                Assign(1, new SwBooleanVariableValue(true));
                return ExecuteChildren();
            }
            catch (Exception ex)
            {
                this.SetResultNG("执行异常，".ToLanguage() + ex.Message);
                Assign(1, new SwBooleanVariableValue(false));
                TipExtension.Error("状态节点执行异常");
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 前序遍历任务树，确定当前节点在同类型节点中的次序索引
        /// </summary>
        private int CalculateCurrentIndex(BoTree<AElementNode> taskTree)
        {
            var sameTypeNodes = new System.Collections.Generic.List<AElementNode>();
            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (!string.IsNullOrWhiteSpace(ElementNode.NodeType) && r.NodeType == ElementNode.NodeType)
                    sameTypeNodes.Add(r);

                return true;
            }));

            int index = sameTypeNodes.IndexOf(ElementNode);
            if (index < 0)
                index = 0;

            return index;
        }

        /// <summary>
        /// 从全局变量中读取 [工位xxx]状态 的值
        /// </summary>
        private double ReadStationStatus(string stationName)
        {
            try
            {
                var globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var allGlobalVars = globalVariableManager.GlobalVariableDefines;
                var variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();

                // 查找 [工位xxx]状态 变量
                foreach (var item in allGlobalVars)
                {
                    if (string.IsNullOrWhiteSpace(item.Name))
                        continue;

                    // 检查变量名是否包含 [工位xxx] 和 状态
                    var stationSegments = LogElementNodeHelper.GetStationSegments(item.Name);
                    if (!stationSegments.Any(s => s.Trim() == stationName.Trim()))
                        continue;

                    if (!item.Name.Contains("状态".ToLanguage()))
                        continue;

                    // 找到匹配的变量，读取值
                    var value = variableScope.WaitVariable(item);
                    if (value != null)
                    {
                        var valueStr = value.ToString();
                        if (double.TryParse(valueStr, out double statusValue))
                        {
                            return statusValue;
                        }
                    }
                }

                LogHelper.Warning($"未找到工位 [{stationName}] 的状态变量");
                return -1; // 未找到变量
            }
            catch (Exception ex)
            {
                LogHelper.Error($"读取工位状态失败: {stationName}", ex);
                return -1;
            }
        }

        /// <summary>
        /// 根据流程类型和节点次序获取期望的状态值
        /// 开始流程：第1个=1，第2个=2，第3个=0
        /// 结束流程：第1个=0，第2个=2，第3个=1
        /// </summary>
        private double GetExpectedStatus(ProcessType processType, int currentIndex)
        {
            if (processType == ProcessType.Start)
            {
                return currentIndex switch
                {
                    0 => 1,
                    1 => 2,
                    2 => 0,
                    _ => -1
                };
            }
            else if (processType == ProcessType.End)
            {
                return currentIndex switch
                {
                    0 => 0,
                    1 => 2,
                    2 => 1,
                    _ => -1
                };
            }
            return -1;
        }

        /// <summary>
        /// 根据流程类型和节点次序判断是否应该执行
        /// 开始流程：第1个=1，第2个=2，第3个=0
        /// 结束流程：第1个=0，第2个=2，第3个=1
        /// </summary>
        private bool CheckShouldExecute(ProcessType processType, int currentIndex, double statusValue)
        {
            double expectedStatus = GetExpectedStatus(processType, currentIndex);

            if (expectedStatus == -1)
            {
                // 超出预定义范围，默认执行
                return true;
            }

            return statusValue == expectedStatus;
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
                    this.SetResultNG("中途退出".ToLanguage());
                    return ExecutionResult.Error;
                }

                if (this.IsSkipOnce())
                {
                    return this.SetErrorMessage("外部原因，跳过本次执行操作。");
                }

                if (!item.ElementNode.IsEnable)
                {
                    continue;
                }

                ExecutionResult executionResult = ExecuteStatement(item);

                if (executionResult.Status != EnumExecutionStatus.Success)
                {
                    if (executionResult.Status == EnumExecutionStatus.Skip)
                    {
                        LogHandler.Info(string.Format("执行({0})跳过，".ToLanguage(), item.Text));
                        continue;
                    }

                    if (!executionResult.IsError())
                    {
                        this.SetResultNG();
                    }
                    else
                    {
                        this.SetResultOK();
                    }

                    for (int j = i + 1; j < Statements.Count; j++)
                    {
                        Statements[j].SetRunResultState(EnumRunResultState.None);
                    }

                    LogHandler.Error(string.Format("执行({})中途退出，".ToLanguage(), item.Text));
                    return executionResult;
                }

                if (executionResult.IsError())
                {
                    re = ExecutionResult.Error;
                }
            }

            if (re.IsError())
            {
                this.SetResultNG();
            }
            else
            {
                this.SetResultOK();
            }

            return re;
        }
    }
}

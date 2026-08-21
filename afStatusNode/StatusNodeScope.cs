using System;
using System.Linq;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 状态节点执行范围：根据流程类型和节点次序，读取全局变量状态值，满足条件时执行子节点
    /// </summary>
    public class StatusNodeScope : BaseScope
    {
        private IWorkflowDesigner _workflowDesigner;
        private IGlobalVariableManager _globalVariableManager;
        private IVariableScope _variableScope;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;
        /// <summary>缓存的流程类型</summary>
        private ProcessType? _cachedProcessType;
        /// <summary>缓存的当前节点在同类型节点中的次序</summary>
        private int _cachedCurrentIndex;
        /// <summary>缓存的状态变量定义</summary>
        private VariableDefine _cachedStatusVariable;

        public StatusNodeScope()
            : base()
        {
        }

        public StatusNodeScope(AElementNode elementNode) : base(elementNode)
        {
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（工位名、流程类型、节点次序、状态变量等），避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                BoTree<AElementNode> taskTreeDynamic = taskTree;
                string taskTreeName = taskTreeDynamic.Data.Name;

                _cachedStationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();
                _cachedProcessType = LogElementNodeHelper.GetProcessTypeByContains(taskTreeName);
                _cachedCurrentIndex = CalculateCurrentIndex(taskTreeDynamic);

                // 预查找状态变量
                if (!string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    _cachedStatusVariable = FindStatusVariable(_cachedStationName);
                }
                double expectedStatus = GetExpectedStatus(_cachedProcessType.Value, _cachedCurrentIndex);
                string nodeName = "判断流程状态为".ToLanguage() + expectedStatus;
                if (expectedStatus != -1 && ElementNode.Name != nodeName)
                    ElementNode.Name = nodeName;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"状态节点解析上下文失败: {ex.Message}");
            }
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
                // 1. 使用构造时缓存的工位名
                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    this.SetResultNG("无法提取工位名称".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 2. 使用构造时缓存的流程类型
                var processType = _cachedProcessType;
                if (processType == null)
                {
                    this.SetResultNG("无法识别流程类型".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 3. 使用构造时缓存的节点次序
                int currentIndex = _cachedCurrentIndex;

                // 4. 从缓存的状态变量读取值
                double statusValue = ReadStationStatus();
                LogHelper.Debug($"状态节点: 工位={stationName}, 流程类型={processType}, 次序={currentIndex}, 状态值={statusValue}");

                // 5. 根据流程类型和次序判断是否应该执行
                bool shouldExecute = CheckShouldExecute(processType.Value, currentIndex, statusValue);

                if (!shouldExecute)
                {
                    LogHelper.Debug($"状态节点: 条件不满足，跳过子节点执行");
                    this.SetResultOK();
                    Assign(1, new SwBooleanVariableValue(false));
                    return ExecutionResult.Success;
                }

                // 6. 条件满足，执行子节点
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
        /// 从全局变量中查找指定工位的状态变量（构造时一次性查找，避免每次执行重复遍历）
        /// </summary>
        private VariableDefine FindStatusVariable(string stationName)
        {
            try
            {
                var allGlobalVars = _globalVariableManager?.GlobalVariableDefines;
                if (allGlobalVars == null)
                    return null;

                foreach (var item in allGlobalVars)
                {
                    if (string.IsNullOrWhiteSpace(item.Name))
                        continue;

                    var stationSegments = LogElementNodeHelper.GetStationSegments(item.Name);
                    if (!stationSegments.Any(s => s.Trim() == stationName.Trim()))
                        continue;

                    if (!item.Name.Contains("流程状态".ToLanguage()))
                        continue;

                    return item;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"查找工位状态变量失败: {stationName}, {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// 从缓存的状态变量中读取当前状态值
        /// </summary>
        private double ReadStationStatus()
        {
            try
            {
                if (_cachedStatusVariable == null)
                {
                    LogHelper.Warning($"未找到工位 [{_cachedStationName}] 的状态变量");
                    return -1;
                }

                var value = _variableScope.WaitVariable(_cachedStatusVariable);
                if (value != null)
                {
                    var valueStr = value.ToString();
                    if (double.TryParse(valueStr, out double statusValue))
                    {
                        return statusValue;
                    }
                }

                return -1;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"读取工位状态失败: {_cachedStationName}", ex);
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
                    return this.SetErrorMessage("外部原因，跳过本次执行操作。".ToLanguage());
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

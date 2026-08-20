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
    /// 判断结束信号节点执行范围：在结束流程中循环读取结束信号地址的 PLC 寄存器值，
    /// 匹配值固定为 1（ushort 类型），匹配成功执行子节点；非结束流程直接执行子节点
    /// </summary>
    public class ReceiveEndSignalNodeScope : BaseScope
    {
        private IWorkflowDesigner _workflowDesigner;
        private IVariableScope _variableScope;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;
        /// <summary>缓存的流程类型</summary>
        private ProcessType? _cachedProcessType;
        /// <summary>缓存的结束信号地址变量定义</summary>
        private VariableDefine _cachedSignalVariable;

        public ReceiveEndSignalNodeScope()
            : base()
        {
        }

        public ReceiveEndSignalNodeScope(AElementNode elementNode) : base(elementNode)
        {
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（工位名、流程类型、信号地址变量），避免每次执行都重复获取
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

                // 预查找结束信号地址变量（精确匹配 [工位名]结束信号地址）
                if (!string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    _cachedSignalVariable = FindSignalVariable(_cachedStationName);
                }
                // 节点名称自动设置
                string nodeName = "判断结束信号".ToLanguage();
                if (ElementNode.Name != nodeName)
                    ElementNode.Name = nodeName;

            }
            catch (Exception ex)
            {
                LogHelper.Warning($"判断结束信号节点解析上下文失败: {ex.Message}");
            }
        }

        public override object Clone()
        {
            ReceiveEndSignalNodeScope scope = new ReceiveEndSignalNodeScope(this.ElementNode);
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
        /// 执行：结束流程时循环读取结束信号地址寄存器，匹配 1 后执行子节点；非结束流程直接执行子节点
        /// </summary>
        public override ExecutionResult Run()
        {
            try
            {
                // 1. 校验工位名和流程类型
                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    this.SetResultNG("无法提取工位名称".ToLanguage());
                    return ExecutionResult.Error;
                }

                var processType = _cachedProcessType;
                if (processType == null)
                {
                    this.SetResultNG("无法识别流程类型".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 2. 非结束流程时直接执行子节点
                if (processType.Value != ProcessType.End)
                {
                    LogHelper.Debug($"判断结束信号节点: 非结束流程({processType.Value})，直接执行子节点");
                    Assign(1, new SwBooleanVariableValue(true));
                    return ExecuteChildren();
                }

                // 3. 从缓存变量读取信号地址（文本类型，适配 DM1000 等格式）
                if (_cachedSignalVariable == null)
                {
                    this.SetResultNG("未找到结束信号地址变量".ToLanguage());
                    Assign(1, new SwBooleanVariableValue(false));
                    return ExecutionResult.Error;
                }

                var addressValue = _variableScope.WaitVariable(this.Cancellation, _cachedSignalVariable, 0);
                string address = addressValue?.ToString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(address))
                {
                    this.SetResultNG("结束信号地址无效".ToLanguage() + ":" + address);
                    Assign(1, new SwBooleanVariableValue(false));
                    return ExecutionResult.Error;
                }

                // 4. 从 Inputs 读取设备名和延时
                var inputs = (ElementNode as ReceiveEndSignalNode)?.Inputs;
                string deviceName = inputs?.DeviceName;
                int waitTimeMs = inputs?.WaitTimeMs ?? 1;
                if (waitTimeMs <= 0)
                    waitTimeMs = 1;

                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    this.SetResultNG("未配置设备名称".ToLanguage());
                    Assign(1, new SwBooleanVariableValue(false));
                    return ExecutionResult.Error;
                }

                // 5. 循环读取 PLC 寄存器（固定 ushort 类型，固定匹配值 1）
                LogHelper.Debug($"判断结束信号节点: 工位={stationName}, 设备={deviceName}, 地址={address}, 延时={waitTimeMs}ms");
                while (!this.Cancellation.IsCancellationRequested)
                {
                    if (DeviceDriverHelper.TryReadRegister(deviceName, address, "ushort", out double currentValue))
                    {
                        if (Math.Abs(currentValue - 1) < 0.0001)
                        {
                            LogHelper.Debug($"判断结束信号节点: 匹配成功，执行子节点");
                            Assign(1, new SwBooleanVariableValue(true));
                            return ExecuteChildren();
                        }
                    }

                    // 不匹配则等待指定延时后重试
                    this.Cancellation.Token.WaitHandle.WaitOne(waitTimeMs);
                }

                // 6. 被取消
                this.SetResultNG("中途退出".ToLanguage());
                Assign(1, new SwBooleanVariableValue(false));
                return ExecutionResult.Error;
            }
            catch (Exception ex)
            {
                this.SetResultNG("执行异常，".ToLanguage() + ex.Message);
                Assign(1, new SwBooleanVariableValue(false));
                TipExtension.Error("判断结束信号节点执行异常".ToLanguage());
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 查找工位的结束信号地址变量（关键字"结束信号地址"，精确匹配 [工位名]结束信号地址）
        /// </summary>
        private VariableDefine FindSignalVariable(string stationName)
        {
            try
            {
                var variables = VariableHelper.FindGlobalVariables(stationName, "结束信号地址".ToLanguage());
                if (variables == null || variables.Length == 0)
                    return null;

                string expectedName = $"[{stationName}]结束信号地址".ToLanguage();
                // 精确匹配优先
                var exact = variables.FirstOrDefault(v => v.Name == expectedName);
                if (exact != null)
                    return exact;

                return variables.FirstOrDefault();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"查找结束信号地址变量失败: 工位={stationName}, {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 执行所有子节点（完全复制自 StatusNodeScope）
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

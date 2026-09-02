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
    /// 信号判断节点执行范围（合并判断开始/结束信号）。
    /// 初始化时按流程类型定位信号地址关键字并同步节点名称：
    /// 开始流程 → 开始信号地址/开始信号判断；结束流程 → 结束信号地址/结束信号判断。
    /// 匹配值固定为 1（ushort 类型），匹配成功执行子节点；非开始/结束流程直接执行子节点
    /// </summary>
    public class SignalJudgeNodeScope : BaseScope
    {
        private IWorkflowDesigner _workflowDesigner;
        private IVariableScope _variableScope;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;
        /// <summary>缓存的流程类型</summary>
        private ProcessType? _cachedProcessType;
        /// <summary>缓存的信号地址变量定义</summary>
        private VariableDefine _cachedSignalVariable;
        /// <summary>缓存的工位信号监控延时（毫秒），构造时从工位配置解析一次</summary>
        private int _cachedWaitTimeMs = 1;
        /// <summary>缓存的工位设备名，构造时从工位配置解析一次（未配置时回退设备列表第一个）</summary>
        private string _cachedDeviceName;

        public SignalJudgeNodeScope()
            : base()
        {
        }

        public SignalJudgeNodeScope(AElementNode elementNode) : base(elementNode)
        {
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _variableScope = SdkServices.VariableScope;
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（工位名、流程类型、信号地址变量、节点名称）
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

                // 初始化时缓存工位设备与监控延时（从工位配置解析一次，避免每次执行重复读取）
                _cachedWaitTimeMs = StationDeviceHelper.GetMonitorTimeMs(_cachedStationName);
                if (_cachedWaitTimeMs <= 0)
                    _cachedWaitTimeMs = 1;
                _cachedDeviceName = StationDeviceHelper.GetEffectiveDeviceName(_cachedStationName);

                // 根据流程类型获取信号地址关键字并预查找信号变量
                string keyword = GetSignalKeyword(_cachedProcessType);
                if (!string.IsNullOrWhiteSpace(_cachedStationName) && !string.IsNullOrWhiteSpace(keyword))
                {
                    _cachedSignalVariable = FindSignalVariable(_cachedStationName, keyword);
                }

                // 初始化时按流程类型同步节点名称
                string nodeName = GetNodeName(_cachedProcessType);
                if (ElementNode.Name != nodeName)
                    ElementNode.Name = nodeName;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"信号判断节点解析上下文失败: {ex.Message}");
            }
        }

        /// <summary>根据流程类型返回信号地址关键字</summary>
        private static string GetSignalKeyword(ProcessType? processType)
        {
            if (processType == ProcessType.Start) return "开始信号地址".ToLanguage();
            if (processType == ProcessType.End) return "结束信号地址".ToLanguage();
            return string.Empty;
        }

        /// <summary>根据流程类型返回同步的节点名称</summary>
        private static string GetNodeName(ProcessType? processType)
        {
            if (processType == ProcessType.Start) return "开始信号判断>1".ToLanguage();
            if (processType == ProcessType.End) return "结束信号判断>1".ToLanguage();
            return "信号判断".ToLanguage();
        }

        public override object Clone()
        {
            SignalJudgeNodeScope scope = new SignalJudgeNodeScope(this.ElementNode);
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
        /// 执行：开始/结束流程时循环读取对应信号地址寄存器，匹配 1 后执行子节点；非信号流程直接执行子节点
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

                // 2. 非开始/结束流程时直接执行子节点
                if (processType.Value != ProcessType.Start && processType.Value != ProcessType.End)
                {
                    LogHelper.Debug($"信号判断节点: 非信号流程({processType.Value})，直接执行子节点");
                    Assign(1, new SwBooleanVariableValue(true));
                    return ExecuteChildren();
                }

                // 3. 从缓存变量读取信号地址（文本类型，适配 DM1000 等格式）
                if (_cachedSignalVariable == null)
                {
                    this.SetResultNG("未找到信号地址变量".ToLanguage());
                    Assign(1, new SwBooleanVariableValue(false));
                    return ExecutionResult.Error;
                }

                var addressValue = _variableScope.WaitVariable(this.Cancellation, _cachedSignalVariable, 0);
                string address = VariableHelper.NormalizeAddressText(_cachedSignalVariable, addressValue);
                if (string.IsNullOrWhiteSpace(address))
                {
                    this.SetResultNG("信号地址无效".ToLanguage() + ":" + address);
                    Assign(1, new SwBooleanVariableValue(false));
                    return ExecutionResult.Error;
                }

                // 4. 延时与设备均从工位配置读取（已由构造函数缓存，避免每次执行重复解析）
                int waitTimeMs = _cachedWaitTimeMs;

                string deviceName = _cachedDeviceName;
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    this.SetResultNG($"工位[{stationName}]未配置设备且设备列表为空".ToLanguage());
                    Assign(1, new SwBooleanVariableValue(false));
                    return ExecutionResult.Error;
                }

                // 5. 循环读取 PLC 寄存器（固定 ushort 类型，固定匹配值 1）
                LogHelper.Debug($"信号判断节点: 工位={stationName}, 设备={deviceName}, 地址={address}, 延时={waitTimeMs}ms");
                while (!this.Cancellation.IsCancellationRequested)
                {
                    if (DeviceDriverHelper.TryReadRegister(deviceName, address, "ushort", out double currentValue))
                    {
                        if (Math.Abs(currentValue - 1) < 0.0001)
                        {
                            LogHelper.Debug($"信号判断节点: 匹配成功，执行子节点");
                            Assign(1, new SwBooleanVariableValue(true));
                            Assign(2, new SwTextVariableValue($"读取{address}:{currentValue:F6}成功!"));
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
                TipExtension.Error("信号判断节点执行异常".ToLanguage());
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 查找工位的信号地址变量（关键字精确匹配优先 [工位名]{关键字}）
        /// </summary>
        private VariableDefine FindSignalVariable(string stationName, string keyword)
        {
            try
            {
                var variables = VariableHelper.FindGlobalVariables(stationName, keyword);
                if (variables == null || variables.Length == 0)
                    return null;

                string expectedName = $"[{stationName}]{keyword}";
                var exact = variables.FirstOrDefault(v => v.Name == expectedName);
                if (exact != null)
                    return exact;

                return variables.FirstOrDefault();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"查找信号地址变量失败: 工位={stationName}, {ex.Message}");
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
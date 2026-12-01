using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.Signals.Send
{
    /// <summary>
    /// 信号发送节点（合并发送开始/结束/完成信号）执行逻辑。
    /// 自动识别流程类型与节点次序确定发送目的地与值：
    ///  - 开始流程：全部发到开始信号地址，值按次序 3/4/5/6/2/0。
    ///  - 结束流程：前3个发到结束信号地址（值 3/4/2），第4个及以后发到完成信号地址（值 1）。
    /// 非开始/结束流程时跳过执行。
    /// </summary>
    internal class SignalSendNodeStatement : BaseStatement
    {
        private SignalSendNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IVariableScope _variableScope;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;
        /// <summary>缓存的流程类型</summary>
        private ProcessType? _cachedProcessType;
        /// <summary>缓存的当前节点在同类型节点中的次序</summary>
        private int _cachedCurrentIndex;
        /// <summary>缓存的信号地址关键字（开始信号地址/结束信号地址/完成信号地址）</summary>
        private string _cachedAddressKeyword;
        /// <summary>缓存的发送值</summary>
        private double _sendValue;

        public SignalSendNodeStatement(SignalSendNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _variableScope = SdkServices.VariableScope;
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（工位名、流程类型、信号地址关键字、节点次序、发送值、节点名称）
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var ident = NodeIdentifier.Resolve(_workflowDesigner, ElementNode);
                if (ident == null)
                    return;

                _cachedStationName = ident.StationName;
                _cachedProcessType = ident.ProcessType;
                _cachedCurrentIndex = ident.CurrentIndex;

                var processType = _cachedProcessType;
                string addressKeyword;
                double sendValue;
                string nodeName;

                if (processType == ProcessType.Start)
                {
                    // 开始流程：全部发开始信号，值按次序 3/4/5/6/2/0
                    addressKeyword = FlowNameMatcher.START_SIGNAL_ADDRESS;
                    sendValue = ResolveSendValue(processType.Value, _cachedCurrentIndex);
                    nodeName = "开始信号发送".ToLanguage() + sendValue;
                }
                else if (processType == ProcessType.End)
                {
                    if (_cachedCurrentIndex >= 3)
                    {
                        // 结束流程第4个及以后发完成信号（值 1）
                        addressKeyword = FlowNameMatcher.COMPLETE_SIGNAL_ADDRESS;
                        sendValue = 1;
                        nodeName = "完成信号发送".ToLanguage();
                    }
                    else
                    {
                        // 结束流程前3个发结束信号，值按次序 3/4/2
                        addressKeyword = FlowNameMatcher.END_SIGNAL_ADDRESS;
                        sendValue = ResolveSendValue(processType.Value, _cachedCurrentIndex);
                        nodeName = "结束信号发送".ToLanguage() + sendValue;
                    }
                }
                else
                {
                    // 非开始/结束流程：跳过执行
                    addressKeyword = string.Empty;
                    sendValue = 0;
                    nodeName = "信号发送".ToLanguage();
                }

                _cachedAddressKeyword = addressKeyword;
                _sendValue = sendValue;

                // 同步节点名称
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"信号发送节点解析上下文失败: {ex.Message}");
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
                // 1. 校验工位名和流程类型
                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    return FailWithOutputs("无法获取工位名称".ToLanguage());
                }

                var processType = _cachedProcessType;
                if (processType == null)
                {
                    return FailWithOutputs("无法识别流程类型".ToLanguage());
                }

                // 2. 非开始/结束流程时跳过执行
                if (processType != ProcessType.Start && processType != ProcessType.End)
                {
                    Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                    SetResultOK();
                    return ExecutionResult.Success;
                }

                string addressKeyword = _cachedAddressKeyword;
                if (string.IsNullOrWhiteSpace(addressKeyword))
                {
                    return FailWithOutputs("无法识别信号地址关键字".ToLanguage());
                }

                // 3. 从全局变量查找 [工位名]开始/结束信号地址（精确匹配）
                var signalVars = VariableHelper.FindGlobalVariables(stationName, addressKeyword);
                string exactName = $"[{stationName}]{addressKeyword}";
                VariableDefine targetVariable = signalVars.FirstOrDefault(v => v.Name == exactName);
                if (targetVariable == null && signalVars.Length > 0)
                    targetVariable = signalVars[0];

                if (targetVariable == null)
                {
                    return FailWithOutputs($"未找到工位[{stationName}]的{addressKeyword}变量".ToLanguage());
                }

                // 4. 通过 WaitVariable 读取地址值（文本类型，适配 DM1000 等格式）
                var value = _variableScope.WaitVariable(Cancellation, targetVariable, 0);
                string address = VariableHelper.NormalizeAddressText(targetVariable, value);

                if (string.IsNullOrWhiteSpace(address))
                {
                    return FailWithOutputs($"{addressKeyword}无效: ".ToLanguage() + value);
                }

                // 5. 从工位设备配置读取设备名（未配置时回退到设备列表第一个，避免新增工位未配置设备时报错）
                string deviceName = StationDeviceHelper.GetEffectiveDeviceName(stationName);
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    return FailWithOutputs($"工位[{stationName}]未配置设备且设备列表为空".ToLanguage());
                }

                // 6. 调用 DeviceDriverHelper.WriteRegister 写入
                bool success = DeviceDriverHelper.WriteRegister(deviceName, address, _sendValue, "ushort");

                LogHelper.Debug($"发送信号: 工位={stationName}, 流程={processType}, 次序={_cachedCurrentIndex}, 地址={address}, 发送值={_sendValue}, 设备={deviceName}, 结果={success}");

                if (success)
                {
                    Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                    Assign(2, new SwTextVariableValue($"写入{address}:{_sendValue:F6}成功!"));
                    SetResultOK();
                    return ExecutionResult.Success;
                }
                else
                {
                    string reason = $"写入信号失败: 设备={deviceName}, 地址={address}, 值={_sendValue}".ToLanguage();
                    SetResultNG(reason);
                    Assign(1, new SwTextVariableValue($"错误：{reason}！"));
                    Assign(2, new SwTextVariableValue($"写入{address}:{_sendValue:F6}失败!"));
                    return ExecutionResult.Error;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("信号发送节点执行异常", ex);
                return FailWithOutputs($"执行异常: {ex.Message}".ToLanguage());
            }
        }

        /// <summary>失败时统一设置 NG 状态并输出：返回信息=索引1(错误：原因！)，返回 Error</summary>
        private ExecutionResult FailWithOutputs(string reason)
        {
            SetResultNG(reason);
            Assign(1, new SwTextVariableValue($"错误：{reason}！"));
            return ExecutionResult.Error;
        }

        /// <summary>
        /// 根据流程类型与节点次序确定发送值：
        /// 开始流程 = 3/4/5/6/2；结束流程 = 3/4/2。
        /// </summary>
        private static double ResolveSendValue(ProcessType processType, int currentIndex)
        {
            return processType == ProcessType.Start
                ? FlowIndexMap.SignalSendValueStart(currentIndex)
                : FlowIndexMap.SignalSendValueEnd(currentIndex);
        }

    }
}
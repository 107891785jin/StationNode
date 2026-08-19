using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System;
using System.Linq;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 发送完成信号节点执行逻辑。
    /// 自动识别当前工位的完成信号地址，向 PLC 寄存器写入固定值 1（ushort 类型）。
    /// 任何流程都执行。
    /// </summary>
    internal class SendCompleteSignalNodeStatement : BaseStatement
    {
        private SendCompleteSignalNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IVariableScope _variableScope;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;

        /// <summary>缓存的完成信号地址变量（构造时预查找）</summary>
        private VariableDefine _cachedCompleteSignalVariable;

        public SendCompleteSignalNodeStatement(SendCompleteSignalNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树获取工位名，避免每次执行都重复获取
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

                // 预查找完成信号地址变量
                if (!string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    var addrVars = VariableHelper.FindGlobalVariables(_cachedStationName, "完成信号地址");
                    if (addrVars != null && addrVars.Length > 0)
                    {
                        string exactName = $"[{_cachedStationName}]完成信号地址";
                        _cachedCompleteSignalVariable = addrVars.FirstOrDefault(v => v.Name == exactName) ?? addrVars[0];
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"发送完成信号节点解析上下文失败: {ex.Message}");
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
                // 1. 校验工位名
                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    SetResultNG("无法获取工位名称");
                    return ExecutionResult.Error;
                }

                // 2. 使用构造时缓存的完成信号地址变量（缓存未命中时回退查找）
                VariableDefine addrVar = _cachedCompleteSignalVariable;
                if (addrVar == null)
                {
                    var addrVars = VariableHelper.FindGlobalVariables(stationName, "完成信号地址");
                    if (addrVars == null || addrVars.Length == 0)
                    {
                        SetResultNG($"未找到工位[{stationName}]的完成信号地址变量");
                        return ExecutionResult.Error;
                    }

                    string exactName = $"[{stationName}]完成信号地址";
                    addrVar = addrVars.FirstOrDefault(v => v.Name == exactName) ?? addrVars[0];
                }

                // 3. 通过 WaitVariable 读取地址值（文本类型，适配 DM1000 等格式）
                var value = _variableScope.WaitVariable(Cancellation, addrVar, 0);
                string address = value?.ToString() ?? string.Empty;

                if (string.IsNullOrWhiteSpace(address))
                {
                    SetResultNG($"完成信号地址无效: {value}");
                    return ExecutionResult.Error;
                }

                // 4. 从 Inputs 读取设备名
                string deviceName = AlgElementNode.Inputs?.DeviceName;
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    SetResultNG("未配置设备名称");
                    return ExecutionResult.Error;
                }

                // 5. 同步节点名称
                string nodeName = "发送完成信号".ToLanguage();
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;

                // 6. 调用 WriteRegister 写入固定值 1（ushort）
                bool ok = DeviceDriverHelper.WriteRegister(deviceName, address, 1, "ushort");
                if (!ok)
                {
                    SetResultNG($"写入完成信号失败: 设备={deviceName}, 地址={address}");
                    return ExecutionResult.Error;
                }

                LogHelper.Debug($"发送完成信号: 工位={stationName}, 设备={deviceName}, 地址={address}, 值=1");
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("发送完成信号节点执行异常", ex);
                SetResultNG($"执行异常: {ex.Message}");
                return ExecutionResult.Error;
            }
        }
    }
}

using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 发送结束信号节点执行逻辑。
    /// 自动识别结束流程，向对应工位的结束信号地址发送固定值。
    /// 发送值按节点次序自动确定：第1个=3，第2个=4，第3个=2，其他=0。
    /// 非结束流程时跳过执行。
    /// </summary>
    internal class SendEndSignalNodeStatement : BaseStatement
    {
        private SendEndSignalNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IVariableScope _variableScope;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;
        /// <summary>缓存的流程类型</summary>
        private ProcessType? _cachedProcessType;
        /// <summary>缓存的当前节点在同类型节点中的次序</summary>
        private int _cachedCurrentIndex;

        /// <summary>缓存的当前节点的发送值</summary>
        private double _sendValue;

        public SendEndSignalNodeStatement(SendEndSignalNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（工位名、流程类型、节点次序），避免每次执行都重复获取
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
                // 根据节点次序确定发送值：第1个=3，第2个=4，第3个=2，其他=0
                _sendValue = ResolveSendValue(_cachedCurrentIndex);

                // 同步节点名称
                string nodeName = $"发送结束信号为".ToLanguage() + _sendValue;
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;

            }
            catch (Exception ex)
            {
                LogHelper.Warning($"发送结束信号节点解析上下文失败: {ex.Message}");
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
                    SetResultNG("无法获取工位名称".ToLanguage());
                    return ExecutionResult.Error;
                }

                var processType = _cachedProcessType;
                if (processType == null)
                {
                    SetResultNG("无法识别流程类型".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 2. 非结束流程时跳过执行
                if (processType != ProcessType.End)
                {
                    SetResultOK();
                    return ExecutionResult.Success;
                }

                // 3. 从全局变量查找 [工位名]结束信号地址（精确匹配）
                string addressKeyword = "结束信号地址".ToLanguage();
                var signalVars = VariableHelper.FindGlobalVariables(stationName, addressKeyword);
                string exactName = $"[{stationName}]{addressKeyword}";
                VariableDefine targetVariable = signalVars.FirstOrDefault(v => v.Name == exactName);
                if (targetVariable == null && signalVars.Length > 0)
                    targetVariable = signalVars[0];

                if (targetVariable == null)
                {
                    SetResultNG($"未找到工位[{stationName}]的结束信号地址变量".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 4. 通过 WaitVariable 读取地址值（文本类型，适配 DM1000 等格式）
                var value = _variableScope.WaitVariable(Cancellation, targetVariable, 0);
                string address = value?.ToString() ?? string.Empty;

                if (string.IsNullOrWhiteSpace(address))
                {
                    SetResultNG($"结束信号地址无效: {value}".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 5. 从 Inputs 读取设备名
                string deviceName = AlgElementNode.Inputs?.DeviceName;
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    SetResultNG("未配置设备名称".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 6. 调用 DeviceDriverHelper.WriteRegister 写入
                bool success = DeviceDriverHelper.WriteRegister(deviceName, address, _sendValue, "ushort");

                LogHelper.Debug($"发送结束信号: 工位={stationName}, 流程={processType}, 次序={_cachedCurrentIndex}, 地址={address}, 发送值={_sendValue}, 设备={deviceName}, 结果={success}");

                if (success)
                {
                    SetResultOK();
                    return ExecutionResult.Success;
                }
                else
                {
                    SetResultNG($"写入结束信号失败: 设备={deviceName}, 地址={address}, 值={_sendValue}".ToLanguage());
                    return ExecutionResult.Error;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("发送结束信号节点执行异常", ex);
                SetResultNG($"执行异常: ".ToLanguage() + ex.Message);
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 根据节点次序确定发送值
        /// 第1个(index=0)=3，第2个(index=1)=4，第3个(index=2)=2，其他=0
        /// </summary>
        private static double ResolveSendValue(int currentIndex)
        {
            return currentIndex switch
            {
                0 => 3,
                1 => 4,
                2 => 2,
                _ => 0
            };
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

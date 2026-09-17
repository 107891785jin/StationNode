using System.Collections.Generic;
using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;

namespace Samsun.SGamma.StationNode.Runtime.Abstractions
{
    /// <summary>
    /// 设备访问网关：抽象 PLC 寄存器读写与设备列表获取。
    /// 所有读写操作应先判断设备连接状态；未连接时读取返回空、写入返回 false。
    /// 供设备访问层（SgammaDeviceGateway）与上层业务解耦使用。
    /// </summary>
    public interface IDeviceGateway
    {
        /// <summary>获取所有可用设备名称列表</summary>
        IReadOnlyList<string> GetDeviceNames();

        /// <summary>尝试读取单个 PLC 寄存器值（单值便捷封装）</summary>
        bool TryReadRegister(string deviceName, string address, string dataType, out double value);

        /// <summary>按 DeviceReadItem 读取连续寄存器，返回值数组；失败或未连接返回空数组</summary>
        IVariableValue[] ReadRegister(DeviceReadItem item);

        /// <summary>向 PLC 写入单个值</summary>
        bool WriteRegister(DeviceWriteItem item, IVariableValue value);

        /// <summary>向 PLC 写入连续数组值</summary>
        bool WriteRegister(DeviceWriteItem item, IVariableValue[] values);
    }
}
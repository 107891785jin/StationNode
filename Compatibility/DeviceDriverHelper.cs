using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using Samsun.SGamma.StationNode.Runtime.SGamma;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Compatibility
{
    /// <summary>
    /// 设备驱动辅助类（Legacy compatibility facade. 新代码禁止依赖）。
    /// 内部委托 <see cref="SgammaDeviceGateway"/> 完成 PLC 寄存器读写与设备列表获取，
    /// 保留原有 public 方法签名与行为，供既有节点继续调用；新代码应依赖 IDeviceGateway。
    /// </summary>
    internal static class DeviceDriverHelper
    {
        private static readonly object _sync = new();
        private static SgammaDeviceGateway _gateway;

        private static SgammaDeviceGateway Gateway
        {
            get
            {
                if (_gateway == null)
                {
                    lock (_sync)
                    {
                        _gateway ??= new SgammaDeviceGateway(SdkServices.DeviceDriverManager);
                    }
                }
                return _gateway;
            }
        }

        /// <summary>获取所有可用设备名称列表</summary>
        public static List<string> GetDeviceNames()
        {
            var names = Gateway.GetDeviceNames();
            return names as List<string> ?? new List<string>(names);
        }

        /// <summary>尝试读取单个 PLC 寄存器值（单值便捷封装）</summary>
        public static bool TryReadRegister(string deviceName, string address, string dataType, out double value)
        {
            return Gateway.TryReadRegister(deviceName, address, dataType, out value);
        }

        /// <summary>统一寄存器读取：从首地址按 DeviceReadItem 的 DataType 读取数据</summary>
        public static IVariableValue[] ReadRegister(DeviceReadItem deviceReadItem)
        {
            return Gateway.ReadRegister(deviceReadItem);
        }

        /// <summary>便捷：向 PLC 写入单个数值（内部构造 DeviceWriteItem 走单写）</summary>
        public static bool WriteRegister(string deviceName, string address, double value, string dataType)
        {
            var writeItem = new DeviceWriteItem
            {
                DeviceDriveName = deviceName,
                Address = address,
                DataType = dataType
            };
            return WriteRegister(writeItem, new SwNumberVariableValue(value));
        }

        /// <summary>单写：向 PLC 写入单个值</summary>
        public static bool WriteRegister(DeviceWriteItem writeItem, IVariableValue value)
        {
            return Gateway.WriteRegister(writeItem, value);
        }

        /// <summary>连续写：向 PLC 写入连续数组值</summary>
        public static bool WriteRegister(DeviceWriteItem writeItem, IVariableValue[] values)
        {
            return Gateway.WriteRegister(writeItem, values);
        }
    }
}
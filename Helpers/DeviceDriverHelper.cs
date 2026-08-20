using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using System.Collections.Generic;
using System.Linq;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 设备驱动辅助类，封装 PLC 寄存器读写和设备列表获取
    /// </summary>
    internal static class DeviceDriverHelper
    {
        #region 服务缓存（只 Resolve 一次）

        private static IDeviceDriverManager _deviceDriverManager;

        /// <summary>缓存的设备驱动管理器（首次访问时 Resolve，之后复用）</summary>
        private static IDeviceDriverManager DeviceDriverManager =>
            _deviceDriverManager ??= ContainerBuilderHelper.Resolve<IDeviceDriverManager>();

        #endregion

        /// <summary>
        /// 获取所有可用设备名称列表
        /// </summary>
        public static List<string> GetDeviceNames()
        {
            try
            {
                return DeviceDriverManager?.GetDeviceDriveInfos()?.Select(e => e.DeviceName).ToList()
                    ?? new List<string>();
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"获取设备列表失败: {ex.Message}");
                return new List<string>();
            }
        }

        /// <summary>
        /// 读取 PLC 寄存器值（文本地址，适配 DM1000 等格式）
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="address">寄存器地址（文本格式，如 "DM1000"）</param>
        /// <param name="dataType">数据类型（如 "ushort"）</param>
        /// <returns>读取到的值列表，失败返回空列表</returns>
        public static List<double> ReadRegister(string deviceName, string address, string dataType)
        {
            try
            {
                var result = DeviceDriverManager?.Read(new DeviceReadItem()
                {
                    Address = address,
                    DataLen = 1,
                    DataType = dataType,
                    DeviceDriveName = deviceName
                }, address);

                return result?.Select(r => (double)r.ToDecimal()).ToList() ?? new List<double>();
            }
            catch (System.Exception ex)
            {
                LogHelper.Error($"读取PLC寄存器失败: 设备={deviceName}, 地址={address}, {ex.Message}", ex);
                return new List<double>();
            }
        }

        /// <summary>
        /// 尝试读取单个 PLC 寄存器值（文本地址）
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="address">寄存器地址（文本格式）</param>
        /// <param name="dataType">数据类型（如 "ushort"）</param>
        /// <param name="value">读取到的值</param>
        /// <returns>是否读取成功</returns>
        public static bool TryReadRegister(string deviceName, string address, string dataType, out double value)
        {
            var values = ReadRegister(deviceName, address, dataType);
            if (values.Count > 0)
            {
                value = values[0];
                return true;
            }
            value = 0;
            return false;
        }

        /// <summary>
        /// 向 PLC 寄存器写入值（文本地址，适配 DM1000 等格式）
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="address">寄存器地址（文本格式，如 "DM1000"）</param>
        /// <param name="value">写入值</param>
        /// <param name="dataType">数据类型（如 "ushort"、"bool" 等）</param>
        /// <returns>是否写入成功</returns>
        public static bool WriteRegister(string deviceName, string address, double value, string dataType)
        {
            try
            {
                DeviceDriverManager?.Write(deviceName, address, dataType, value.ToString(), 1);
                return true;
            }
            catch (System.Exception ex)
            {
                LogHelper.Error($"写入PLC寄存器失败: 设备={deviceName}, 地址={address}, 值={value}, {ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// 向 PLC 寄存器写入连续数组类型值
        /// </summary>
        /// <param name="writeItem"></param>
        /// <param name="address"></param>
        /// <param name="values"></param>
        /// <returns></returns>
        public static bool WriteRegister(DeviceWriteItem writeItem, string address, IVariableValue[] values)
        {
            try
            {
                DeviceDriverManager?.Write(writeItem, address, values);
                return true;
            }
            catch (System.Exception ex)
            {
                LogHelper.Error($"写入PLC寄存器失败: 设备={writeItem.DeviceDriveName}, 地址={address}, 值={values}, {ex.Message}", ex);
                return false;
            }
        }
    }
}

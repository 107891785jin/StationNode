using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using System.Collections.Generic;
using System.Linq;
using System.Text;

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
            _deviceDriverManager ??= SdkServices.DeviceDriverManager;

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
            catch (Exception ex)
            {
                LogHelper.Warning($"获取设备列表失败: {ex.Message}");
                return new List<string>();
            }
        }

        /// <summary>
        /// 判断设备是否已连接（连接异常时默认false）
        /// </summary>
        private static bool IsDeviceConnected(string deviceName)
        {
            try
            {
                if (!GetDeviceNames().Contains(deviceName))
                    return false;

                if (!DeviceDriverManager.IsConnect(deviceName))
                {
                    DeviceDriverManager.Connect(DeviceDriverManager.GetDeviceDriveInfo(deviceName));
                }
                return DeviceDriverManager?.IsConnect(deviceName) ?? false;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"判断设备连接状态失败: 设备={deviceName}, {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 尝试读取单个 PLC 寄存器值（基于统一 ReadRegister 的单值便捷封装，文本地址）
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="address">寄存器地址（文本格式）</param>
        /// <param name="dataType">数据类型（如 "ushort"）</param>
        /// <param name="value">读取到的值</param>
        /// <returns>是否读取成功</returns>
        public static bool TryReadRegister(string deviceName, string address, string dataType, out double value)
        {
            var values = ReadRegister(new DeviceReadItem
            {
                DeviceDriveName = deviceName,
                Address = address,
                DataType = dataType,
                DataLen = 1
            });
            if (values != null && values.Length > 0 && values[0] != null)
            {
                value = (double)values[0].ToDecimal();
                return true;
            }
            value = 0;
            return false;
        }

        /// <summary>
        /// 统一的寄存器读取函数：从首地址按 DeviceReadItem 的 DataType 读取 dataLen 个连续寄存器的值。
        /// 类型由 dataType 区分（ushort/short/uint/int/string/...）。读取前先判断设备是否已连接。
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="startAddress">连续块首地址（文本格式）</param>
        /// <param name="dataType">数据类型（如 "ushort"、"short"、"string" 等）</param>
        /// <param name="dataLen">数据长度（连续寄存器数量）</param>
        /// <returns>读取到的值数组，失败或未连接返回空数组</returns>
        public static IVariableValue[] ReadRegister(DeviceReadItem deviceReadItem)
        {
            try
            {
                if (!IsDeviceConnected(deviceReadItem.DeviceDriveName))
                {
                    LogHelper.Warning($"设备未连接，跳过读取: 设备={deviceReadItem.DeviceDriveName}, 地址={deviceReadItem.Address}");
                    return Array.Empty<IVariableValue>();
                }

                return DeviceDriverManager?.Read(deviceReadItem, deviceReadItem.Address) ?? Array.Empty<IVariableValue>();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"读取PLC寄存器失败: 设备={deviceReadItem.DeviceDriveName}, 首地址={deviceReadItem.Address}, 数量={deviceReadItem.DataLen}, 类型={deviceReadItem.DataType}, {ex.Message}", ex);
                return Array.Empty<IVariableValue>();
            }
        }

        /// <summary>
        /// 连续读取多个地址的数值（批量请求）。返回列表按地址入参顺序一一对应，缺失项为 null。
        /// 统一走 IDeviceDriverManager.ReadNumbers，避免逐地址通讯。
        /// 返回 null 表示读取失败，调用方自动降级为逐地址读取。
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="addresses">寄存器地址列表（文本格式）</param>
        /// <param name="dataType">数据类型（如 "ushort"、"uint" 等）</param>
        public static List<SwNumberVariableValue> ReadNumbers(string deviceName, List<string> addresses, string dataType)
        {
            if (addresses == null || addresses.Count == 0)
                return new List<SwNumberVariableValue>();

            try
            {
                if (!IsDeviceConnected(deviceName))
                {
                    LogHelper.Warning($"设备未连接，跳过连续读取: 设备={deviceName}, 地址数={addresses.Count}");
                    return null;
                }

                return DeviceDriverManager.ReadNumbers(deviceName, addresses, dataType) ?? new List<SwNumberVariableValue>();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"连续读取PLC寄存器失败: 设备={deviceName}, 地址数={addresses.Count}, 类型={dataType}, {ex.Message}", ex);
                return null;
            }
        }

        /// <summary>
        /// 便捷：向 PLC 写入单个数值（内部构造 DeviceWriteItem 走单写；文本地址）
        /// </summary>
        /// <param name="deviceName">设备名称</param>
        /// <param name="address">寄存器地址（文本格式，如 "DM1000"）</param>
        /// <param name="value">写入值</param>
        /// <param name="dataType">数据类型（如 "ushort"、"bool" 等）</param>
        /// <returns>是否写入成功</returns>
        public static bool WriteRegister(string deviceName, string address, double value, string dataType)
        {
            var writeItem = new DeviceWriteItem
            {
                DeviceDriveName = deviceName,
                Address = address,
                DataType = dataType
            };
            return WriteRegister(writeItem, (IVariableValue)new SwNumberVariableValue(value));
        }

        /// <summary>
        /// 单写：向 PLC 写入单个值（DeviceWriteItem 承载设备/地址/数据类型；写入前判断设备连接）
        /// </summary>
        /// <param name="writeItem">写入项（设备/地址/数据类型）</param>
        /// <param name="address">寄存器地址（文本格式）</param>
        /// <param name="value">单个写入值</param>
        /// <returns>是否写入成功</returns>
        public static bool WriteRegister(DeviceWriteItem writeItem,  IVariableValue value)
        {
            try
            {
                if (writeItem != null && !IsDeviceConnected(writeItem.DeviceDriveName))
                {
                    LogHelper.Warning($"设备未连接，跳过写入: 设备={writeItem.DeviceDriveName}, 地址={writeItem.Address}");
                    return false;
                }
                DeviceDriverManager?.Write(writeItem, writeItem.Address, value);
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"写入PLC寄存器失败: 设备={writeItem?.DeviceDriveName}, 地址={writeItem?.Address}, 值={value}, {ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// 连续写：向 PLC 写入连续数组值（DeviceWriteItem 承载设备/首地址/数据类型；写入前判断设备连接）
        /// </summary>
        /// <param name="writeItem">写入项（设备/地址/数据类型）</param>
        /// <param name="values">连续写入值数组</param>
        /// <returns>是否写入成功</returns>
        public static bool WriteRegister(DeviceWriteItem writeItem, IVariableValue[] values)
        {
            try
            {
                if (writeItem != null && !IsDeviceConnected(writeItem.DeviceDriveName))
                {
                    LogHelper.Warning($"设备未连接，跳过写入: 设备={writeItem.DeviceDriveName}, 地址={writeItem.Address}");
                    return false;
                }
                DeviceDriverManager?.Write(writeItem, writeItem.Address, values);
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"写入PLC寄存器失败: 设备={writeItem?.DeviceDriveName}, 地址={writeItem?.Address}, 值={values}, {ex.Message}", ex);
                return false;
            }
        }
    }
}

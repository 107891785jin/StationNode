using System;
using System.Collections.Generic;
using System.Linq;
using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Runtime.Abstractions;

namespace Samsun.SGamma.StationNode.Runtime.SGamma
{
    /// <summary>
    /// 基于 SGamma SDK 的设备访问网关默认实现。
    /// 封装设备枚举、自动连接、寄存器读写与异常处理，供上层通过 IDeviceGateway 使用。
    /// </summary>
    internal sealed class SgammaDeviceGateway : IDeviceGateway
    {
        private readonly IDeviceDriverManager _manager;

        public SgammaDeviceGateway(IDeviceDriverManager manager)
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        public IReadOnlyList<string> GetDeviceNames()
        {
            try
            {
                return _manager?.GetDeviceDriveInfos()?.Select(e => e.DeviceName).ToList()
                    ?? new List<string>();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"获取设备列表失败: {ex.Message}");
                return new List<string>();
            }
        }

        public bool TryReadRegister(string deviceName, string address, string dataType, out double value)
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

        public IVariableValue[] ReadRegister(DeviceReadItem item)
        {
            try
            {
                if (item == null)
                    return Array.Empty<IVariableValue>();

                if (!IsDeviceConnected(item.DeviceDriveName))
                {
                    LogHelper.Warning($"设备未连接，跳过读取: 设备={item.DeviceDriveName}, 地址={item.Address}");
                    return Array.Empty<IVariableValue>();
                }

                return _manager?.Read(item, item.Address) ?? Array.Empty<IVariableValue>();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"读取PLC寄存器失败: 设备={item?.DeviceDriveName}, 首地址={item?.Address}, 数量={item?.DataLen}, 类型={item?.DataType}, {ex.Message}", ex);
                return Array.Empty<IVariableValue>();
            }
        }

        public bool WriteRegister(DeviceWriteItem item, IVariableValue value)
        {
            try
            {
                if (item != null && !IsDeviceConnected(item.DeviceDriveName))
                {
                    LogHelper.Warning($"设备未连接，跳过写入: 设备={item.DeviceDriveName}, 地址={item.Address}");
                    return false;
                }
                _manager?.Write(item, item.Address, value);
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"写入PLC寄存器失败: 设备={item?.DeviceDriveName}, 地址={item?.Address}, 值={value}, {ex.Message}", ex);
                return false;
            }
        }

        public bool WriteRegister(DeviceWriteItem item, IVariableValue[] values)
        {
            try
            {
                if (item != null && !IsDeviceConnected(item.DeviceDriveName))
                {
                    LogHelper.Warning($"设备未连接，跳过写入: 设备={item.DeviceDriveName}, 地址={item.Address}");
                    return false;
                }
                _manager?.Write(item, item.Address, values);
                return true;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"写入PLC寄存器失败: 设备={item?.DeviceDriveName}, 地址={item?.Address}, 值={values}, {ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// 判断设备是否已连接（未列表内不通过；未连接尝试先连接；连接状态判断异常返回 false）
        /// </summary>
        private bool IsDeviceConnected(string deviceName)
        {
            try
            {
                if (!GetDeviceNames().Contains(deviceName))
                    return false;

                if (!_manager.IsConnect(deviceName))
                {
                    _manager.Connect(_manager.GetDeviceDriveInfo(deviceName));
                }
                return _manager?.IsConnect(deviceName) ?? false;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"判断设备连接状态失败: 设备={deviceName}, {ex.Message}");
                return false;
            }
        }
    }
}
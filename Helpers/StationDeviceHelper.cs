using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 工位设备配置辅助类：持久化工位 -> 设备 的一一映射。
    /// 信号交互节点不再在节点上选择设备，而是通过工位名直接读取此处配置的设备。
    /// 配置存储在独立配置键（工位设备）中，不会被“工位配置”更新后清理影响。
    /// </summary>
    internal static class StationDeviceHelper
    {
        private const string Section = "工位参数";
        private const string Key = "工位设备";

        /// <summary>缓存的工位设备映射（首次读取后缓存，避免每次执行都反序列化）</summary>
        private static Dictionary<string, string> _cache;
        private static readonly object _lock = new object();

        /// <summary>
        /// 加载工位设备映射（带缓存）
        /// </summary>
        private static Dictionary<string, string> LoadDeviceMap()
        {
            if (_cache != null)
                return _cache;

            lock (_lock)
            {
                if (_cache != null)
                    return _cache;

                var map = new Dictionary<string, string>();
                try
                {
                    var config = SdkServices.Config;
                    if (config != null)
                    {
                        string json = config.ReadConfig(Section, Key, "");
                        if (!string.IsNullOrWhiteSpace(json))
                        {
                            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
                            if (parsed != null)
                                map = new Dictionary<string, string>(parsed, System.StringComparer.OrdinalIgnoreCase);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    LogHelper.Warning($"加载工位设备配置失败: {ex.Message}");
                }

                _cache = map;
                return _cache;
            }
        }

        /// <summary>
        /// 根据工位名获取其配置的设备名；未配置或无工位时返回空字符串
        /// </summary>
        public static string GetDeviceName(string stationName)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return string.Empty;

            var map = LoadDeviceMap();
            if (map.TryGetValue(stationName, out var device) && !string.IsNullOrWhiteSpace(device))
                return device;

            return string.Empty;
        }

        /// <summary>
        /// 保存工位设备映射并更新缓存
        /// </summary>
        /// <param name="devices">工位名 -> 设备名 映射（忽略空设备名的条目）</param>
        public static void SaveDevices(IEnumerable<KeyValuePair<string, string>> devices)
        {
            var model = devices ?? new Dictionary<string, string>();
            var map = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var kv in model)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value))
                    continue;
                map[kv.Key.Trim()] = kv.Value.Trim();
            }

            var config = SdkServices.Config;
            if (config == null)
                return;

            config.WriteConfig(Section, Key, JsonSerializer.Serialize(map));

            lock (_lock)
            {
                _cache = map;
            }
        }

        /// <summary>
        /// 获取当前已配置的工位设备映射（仅非空设备条目）
        /// </summary>
        public static Dictionary<string, string> GetAllDevices()
        {
            var map = LoadDeviceMap();
            return map.Where(kv => !string.IsNullOrWhiteSpace(kv.Value))
                      .ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        #region 信号监控延时

        private const string MonitorKey = "信号监控延时";

        /// <summary>缓存的工位信号监控延时映射（首次读取后缓存）</summary>
        private static Dictionary<string, int> _monitorCache;

        /// <summary>
        /// 加载工位信号监控延时映射（带缓存）
        /// </summary>
        private static Dictionary<string, int> LoadMonitorMap()
        {
            if (_monitorCache != null)
                return _monitorCache;

            lock (_lock)
            {
                if (_monitorCache != null)
                    return _monitorCache;

                var map = new Dictionary<string, int>();
                try
                {
                    var config = SdkServices.Config;
                    if (config != null)
                    {
                        string json = config.ReadConfig(Section, MonitorKey, "");
                        if (!string.IsNullOrWhiteSpace(json))
                        {
                            var parsed = JsonSerializer.Deserialize<Dictionary<string, int>>(json);
                            if (parsed != null)
                                map = new Dictionary<string, int>(parsed, System.StringComparer.OrdinalIgnoreCase);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    LogHelper.Warning($"加载信号监控延时配置失败: {ex.Message}");
                }

                _monitorCache = map;
                return _monitorCache;
            }
        }

        /// <summary>
        /// 根据工位名获取其信号监控延时（毫秒）；未配置时返回默认值 1
        /// </summary>
        public static int GetMonitorTimeMs(string stationName)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return 1;

            var map = LoadMonitorMap();
            if (map.TryGetValue(stationName, out var ms) && ms > 0)
                return ms;

            return 1;
        }

        /// <summary>
        /// 保存工位信号监控延时映射并更新缓存（忽略无效条目）
        /// </summary>
        /// <param name="monitorTimes">工位名 -> 延时（毫秒）</param>
        public static void SaveMonitorTimes(IEnumerable<KeyValuePair<string, int>> monitorTimes)
        {
            var model = monitorTimes ?? new Dictionary<string, int>();
            var map = new Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var kv in model)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value < 1)
                    continue;
                map[kv.Key.Trim()] = kv.Value;
            }

            var config = SdkServices.Config;
            if (config == null)
                return;

            config.WriteConfig(Section, MonitorKey, JsonSerializer.Serialize(map));

            lock (_lock)
            {
                _monitorCache = map;
            }
        }

        /// <summary>
        /// 获取当前已配置的工位信号监控延时映射
        /// </summary>
        public static Dictionary<string, int> GetAllMonitorTimes()
        {
            return LoadMonitorMap();
        }

        #endregion
    }
}
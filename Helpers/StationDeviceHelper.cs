using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 工位设备配置记录：以工位名称为主键，存储该工位的设备与信号监控延时。
    /// 同一工位名可能出现在多个任务（TaskId 不同）中，均视为同一工位，共用一份设备/延时配置。
    /// </summary>
    internal class StationDeviceRecord
    {
        /// <summary>工位名称（主键）</summary>
        public string StationName { get; set; }

        /// <summary>该工位对应的设备</summary>
        public string Device { get; set; }

        /// <summary>该工位信号监控延时（毫秒）</summary>
        public int MonitorTimeMs { get; set; } = 1;
    }

    /// <summary>
    /// 工位设备配置辅助类：以工位名为 key 持久化 设备/监控延时 配置。
    /// 信号交互节点按工位名直接查询即可取得对应配置。
    /// </summary>
    internal static class StationDeviceHelper
    {
        private const string Section = "工位参数";
        private const string Key = "工位设备配置";

        /// <summary>缓存的 工位名 -> 工位设备记录（首次读取后缓存，避免每次执行都反序列化）</summary>
        private static Dictionary<string, StationDeviceRecord> _cache;
        private static readonly object _lock = new object();

        /// <summary>
        /// 加载工位名->工位设备记录 映射（带缓存）
        /// </summary>
        private static Dictionary<string, StationDeviceRecord> LoadRecords()
        {
            if (_cache != null)
                return _cache;

            lock (_lock)
            {
                if (_cache != null)
                    return _cache;

                var map = new Dictionary<string, StationDeviceRecord>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    var config = SdkServices.Config;
                    if (config != null)
                    {
                        string json = config.ReadConfig(Section, Key, "");
                        if (!string.IsNullOrWhiteSpace(json))
                        {
                            var parsed = JsonSerializer.Deserialize<Dictionary<string, StationDeviceRecord>>(json);
                            if (parsed != null)
                                map = new Dictionary<string, StationDeviceRecord>(parsed, StringComparer.OrdinalIgnoreCase);
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogHelper.Warning($"加载工位设备配置失败: {ex.Message}");
                }

                _cache = map;
                return _cache;
            }
        }

        /// <summary>
        /// 获取全部 任务id->工位设备记录 的副本（用于界面加载）
        /// </summary>
        public static Dictionary<string, StationDeviceRecord> GetAllRecords()
        {
            return new Dictionary<string, StationDeviceRecord>(LoadRecords(), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 保存 任务id->工位设备记录 映射并更新缓存（忽略缺少任务 id 或工位名的记录）
        /// </summary>
        public static void SaveRecords(IEnumerable<StationDeviceRecord> records)
        {
            var map = new Dictionary<string, StationDeviceRecord>(StringComparer.OrdinalIgnoreCase);
            if (records != null)
            {
                foreach (var r in records)
                {
                    if (r == null || string.IsNullOrWhiteSpace(r.StationName))
                        continue;
                    map[r.StationName] = new StationDeviceRecord
                    {
                        StationName = r.StationName.Trim(),
                        Device = r.Device?.Trim() ?? string.Empty,
                        MonitorTimeMs = r.MonitorTimeMs < 1 ? 1 : r.MonitorTimeMs
                    };
                }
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
        /// 清理已不存在的工位缓存：仅保留仍在任务列表（通过工位名提取）中出现的工位名，
        /// 其余从配置与缓存中删除。
        /// 有效名判定按多语言等价比较，避免译文工位名把已配置的工位误判为"已删除"而清空配置。
        /// Copy-on-write：构建新映射后原子替换 _cache，不原地修改已发布的缓存，保证运行时并发只读安全。
        /// </summary>
        public static void PruneStaleRecords(IEnumerable<string> validStationNames)
        {
            var valid = validStationNames == null
                ? new List<string>()
                : validStationNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()).ToList();
            var validSet = new HashSet<string>(valid, StringComparer.OrdinalIgnoreCase);

            bool IsValid(string stationName)
            {
                if (string.IsNullOrWhiteSpace(stationName))
                    return false;

                if (validSet.Contains(stationName))
                    return true;

                try
                {
                    return valid.Any(name => NameNormalizer.AreEquivalent(name, stationName));
                }
                catch (Exception ex)
                {
                    LogHelper.Debug($"工位设备配置清理等价比较失败，按有效保留: {stationName}, {ex.Message}");
                    return true;
                }
            }

            Dictionary<string, StationDeviceRecord> newMap;

            lock (_lock)
            {
                var current = LoadRecords();
                newMap = current
                    .Where(x => IsValid(x.Key))
                    .ToDictionary(
                        x => x.Key,
                        x => x.Value,
                        StringComparer.OrdinalIgnoreCase);

                _cache = newMap;
            }

            var config = SdkServices.Config;
            if (config != null)
                config.WriteConfig(Section, Key, JsonSerializer.Serialize(newMap));
        }

        #region 运行时按工位名查询

        /// <summary>
        /// 根据工位名获取其配置的设备名；未配置时返回空字符串
        /// </summary>
        public static string GetDeviceName(string stationName)
        {
            return Lookup(stationName)?.Device ?? string.Empty;
        }

        /// <summary>
        /// 获取生效的工位设备名：
        /// 优先返回工位配置的设备；若工位未配置（或未找到工位），则回退到设备列表的第一个。
        /// 设备列表也为空时返回空字符串，由调用方决定是否报错。
        /// </summary>
        public static string GetEffectiveDeviceName(string stationName)
        {
            var configured = Lookup(stationName)?.Device;
            if (!string.IsNullOrWhiteSpace(configured))
                return configured;

            var devices = DeviceDriverHelper.GetDeviceNames();
            return devices.Count > 0 ? devices[0] : string.Empty;
        }

        /// <summary>
        /// 根据工位名获取其信号监控延时（毫秒）；未配置时返回默认值 1
        /// </summary>
        public static int GetMonitorTimeMs(string stationName)
        {
            var record = Lookup(stationName);
            return record != null && record.MonitorTimeMs > 0 ? record.MonitorTimeMs : 1;
        }

        /// <summary>
        /// 按工位名查找配置：先精确匹配；未命中时按多语言等价匹配。
        /// 工位名可能以译文写法录入（英文/泰语界面），等价匹配可避免读不到中文配置。
        /// </summary>
        private static StationDeviceRecord Lookup(string stationName)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return null;

            string key = stationName.Trim();
            var map = LoadRecords();
            if (map.TryGetValue(key, out var record))
                return record;

            try
            {
                foreach (var kvp in map)
                {
                    if (!NameNormalizer.AreEquivalent(kvp.Key, key))
                        continue;

                    LogHelper.Debug($"工位设备配置按等价名命中: 查询={key}, 配置={kvp.Key}");
                    return kvp.Value;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"工位设备配置等价匹配失败: {key}, {ex.Message}");
            }

            return null;
        }

        #endregion
    }
}
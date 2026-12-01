using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 工位MQ配置记录：以工位名称为主键，存储该工位的类型(手动机/直线搬运/直线飞拍/MQ)、互斥流程与阶段超时。
    /// 同一工位名可能出现在多个任务（TaskId 不同）中，均视为同一工位，共用一份MQ配置。
    /// </summary>
    internal class StationMqRecord
    {
        /// <summary>工位名称（主键）</summary>
        public string StationName { get; set; }

        /// <summary>工位类型：手动机 / 直线搬运 / 直线飞拍 / MQ</summary>
        public string Type { get; set; } = "直线飞拍";

        /// <summary>互斥流程（与本工位成对互卡的工位名）</summary>
        public string NextStationName { get; set; }

        /// <summary>MQ 阶段超时时间（毫秒），默认 5 秒</summary>
        public int TimeoutMs { get; set; } = 5000;
    }

    /// <summary>
    /// 工位MQ配置辅助类：以工位名为 key 持久化 类型/互斥流程/超时 配置。
    /// 设置流程状态节点在互斥卡控时按工位名查询互斥工位与超时时间（所有工位类型均参与）。
    /// </summary>
    internal static class StationMqHelper
    {
        private const string Section = "工位参数";
        private const string Key = "MQ工位配置";

        /// <summary>缓存的 工位名 -> 工位MQ记录（首次读取后缓存，避免每次执行都反序列化）</summary>
        private static Dictionary<string, StationMqRecord> _cache;
        private static readonly object _lock = new object();

        /// <summary>
        /// 加载工位名->工位MQ记录 映射（带缓存）
        /// </summary>
        private static Dictionary<string, StationMqRecord> LoadRecords()
        {
            if (_cache != null)
                return _cache;

            lock (_lock)
            {
                if (_cache != null)
                    return _cache;

                var map = new Dictionary<string, StationMqRecord>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    var config = SdkServices.Config;
                    if (config != null)
                    {
                        string json = config.ReadConfig(Section, Key, "");
                        if (!string.IsNullOrWhiteSpace(json))
                        {
                            var parsed = JsonSerializer.Deserialize<Dictionary<string, StationMqRecord>>(json);
                            if (parsed != null)
                                map = new Dictionary<string, StationMqRecord>(parsed, StringComparer.OrdinalIgnoreCase);
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogHelper.Warning($"加载工位MQ配置失败: {ex.Message}");
                }

                _cache = map;
                return _cache;
            }
        }

        /// <summary>
        /// 获取全部 工位名->工位MQ记录 的副本（用于界面加载）
        /// </summary>
        public static Dictionary<string, StationMqRecord> GetAllRecords()
        {
            return new Dictionary<string, StationMqRecord>(LoadRecords(), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 保存 工位名->工位MQ记录 映射并更新缓存（忽略缺少工位名的记录）
        /// </summary>
        public static void SaveRecords(IEnumerable<StationMqRecord> records)
        {
            var map = new Dictionary<string, StationMqRecord>(StringComparer.OrdinalIgnoreCase);
            if (records != null)
            {
                foreach (var r in records)
                {
                    if (r == null || string.IsNullOrWhiteSpace(r.StationName))
                        continue;
                    map[r.StationName] = new StationMqRecord
                    {
                        StationName = r.StationName.Trim(),
                        Type = string.IsNullOrWhiteSpace(r.Type) ? "直线飞拍" : r.Type.Trim(),
                        NextStationName = string.IsNullOrWhiteSpace(r.NextStationName)
                            ? string.Empty
                            : r.NextStationName.Trim(),
                        TimeoutMs = r.TimeoutMs < 1 ? 5000 : r.TimeoutMs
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
        /// 其余从配置与缓存中删除（与 <see cref="StationDeviceHelper.PruneStaleRecords"/> 对齐）。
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
                    LogHelper.Debug($"工位MQ配置清理等价比较失败，按有效保留: {stationName}, {ex.Message}");
                    return true;
                }
            }

            Dictionary<string, StationMqRecord> newMap;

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
        /// 获取指定工位的互斥等待超时时间（毫秒）；未配置时返回默认值 5000
        /// </summary>
        public static int GetTimeoutMs(string stationName)
        {
            var record = Lookup(stationName);
            return record != null && record.TimeoutMs > 0 ? record.TimeoutMs : 5000;
        }

        /// <summary>
        /// 查询当前工位配置的「互斥流程」工位名称（成对互卡）：
        /// 工位在配置了互斥流程时，运行期卡其互斥流程工位（对方亦卡本工位），所有工位类型均参与；
        /// 未配置返回 null（无卡控）。
        /// </summary>
        /// <param name="currentStationName">当前工位名称</param>
        /// <returns>互斥流程工位名称；无卡控时返回 null</returns>
        public static string GetBlockedStageName(string currentStationName)
        {
            if (string.IsNullOrWhiteSpace(currentStationName))
                return null;

            var record = Lookup(currentStationName);
            if (record == null || string.IsNullOrWhiteSpace(record.NextStationName))
                return null;

            return record.NextStationName.Trim();
        }

        /// <summary>
        /// 按工位名查找配置：先精确匹配；未命中时按多语言等价匹配。
        /// 工位名可能以译文写法录入（英文/泰语界面），等价匹配可避免读不到中文配置。
        /// </summary>
        private static StationMqRecord Lookup(string stationName)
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

                    LogHelper.Debug($"工位MQ配置按等价名命中: 查询={key}, 配置={kvp.Key}");
                    return kvp.Value;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"工位MQ配置等价匹配失败: {key}, {ex.Message}");
            }

            return null;
        }

        #endregion
    }
}
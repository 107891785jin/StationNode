using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 工位MQ配置记录：以工位名称为主键，存储该工位的类型(飞拍/MQ)、MQ阶段工位列表与阶段超时。
    /// 同一工位名可能出现在多个任务（TaskId 不同）中，均视为同一工位，共用一份MQ配置。
    /// </summary>
    internal class StationMqRecord
    {
        /// <summary>工位名称（主键）</summary>
        public string StationName { get; set; }

        /// <summary>工位类型：飞拍 / MQ</summary>
        public string Type { get; set; } = "飞拍";

        /// <summary>后段流程（本工位卡控的目标工位名，两两直接卡控）</summary>
        public string NextStationName { get; set; }

        /// <summary>MQ 阶段超时时间（毫秒），默认 5 秒</summary>
        public int TimeoutMs { get; set; } = 5000;
    }

    /// <summary>
    /// 工位MQ配置辅助类：以工位名为 key 持久化 类型/阶段/超时 配置。
    /// 设置流程状态节点在 MQ 卡控时按工位名查询被卡阶段工位与超时时间。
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
                        Type = string.IsNullOrWhiteSpace(r.Type) ? "飞拍" : r.Type.Trim(),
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
        /// Copy-on-write：构建新映射后原子替换 _cache，不原地修改已发布的缓存，保证运行时并发只读安全。
        /// </summary>
        public static void PruneStaleRecords(IEnumerable<string> validStationNames)
        {
            var valid = validStationNames == null
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(
                    validStationNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()),
                    StringComparer.OrdinalIgnoreCase);

            Dictionary<string, StationMqRecord> newMap;

            lock (_lock)
            {
                var current = LoadRecords();
                newMap = current
                    .Where(x => valid.Contains(x.Key))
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
        /// 判断指定工位是否为 MQ 类型
        /// </summary>
        public static bool IsMq(string stationName)
        {
            var record = Lookup(stationName);
            return record != null && "MQ".Equals(record.Type, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 获取指定 MQ 工位的阶段超时时间（毫秒）；未配置或非MQ时返回默认值 5000
        /// </summary>
        public static int GetTimeoutMs(string stationName)
        {
            var record = Lookup(stationName);
            return record != null && record.TimeoutMs > 0 ? record.TimeoutMs : 5000;
        }

        /// <summary>
        /// 查询当前工位配置的「后段流程」工位名称（两两直接卡控）：
        /// MQ 工位在配置了后段流程时，运行期直接卡其后段流程工位；未配置返回 null（无卡控）。
        /// </summary>
        /// <param name="currentStationName">当前工位名称</param>
        /// <returns>后段流程工位名称；无卡控时返回 null</returns>
        public static string GetBlockedStageName(string currentStationName)
        {
            if (string.IsNullOrWhiteSpace(currentStationName))
                return null;

            var record = Lookup(currentStationName);
            if (record == null || string.IsNullOrWhiteSpace(record.NextStationName))
                return null;

            return record.NextStationName.Trim();
        }

        private static StationMqRecord Lookup(string stationName)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return null;
            var map = LoadRecords();
            return map.TryGetValue(stationName.Trim(), out var record) ? record : null;
        }

        #endregion
    }
}
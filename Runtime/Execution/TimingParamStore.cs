using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using System;
using System.Collections.Generic;
using System.Text.Json;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Runtime.Execution
{
    /// <summary>
    /// 流程级耗时参数存储：同一流程内的耗时节点共用一套参数。
    /// 数据以“流程 TaskId（稳定标识）→ <see cref="FlowTimingParam"/>”缓存在内存中，
    /// 并以一张 JSON 表整体持久化到 IConfig（分区“流程计时参数”，键“节点参数”）。
    /// <para>
    /// 使用 TaskId 作为 key：流程改名时 TaskId 不变，参数自动跟随，无需迁移。
    /// 当无法解析 TaskId 时，回退使用“名:流程名”作为 key，保证唯一性。
    /// </para>
    /// </summary>
    public static class TimingParamStore
    {
        /// <summary>配置分区名</summary>
        public const string Section = "流程计时参数";

        /// <summary>参数表配置键（整表 JSON）</summary>
        private const string TableKey = "节点参数";

        private const string DefaultKey = "默认流程";

        /// <summary>流程 key（TaskId 或名字回退）→ 耗时参数</summary>
        private static readonly Dictionary<string, FlowTimingParam> _cache =
            new Dictionary<string, FlowTimingParam>(StringComparer.OrdinalIgnoreCase);

        private static readonly object _sync = new object();

        private static bool _loaded;

        /// <summary>
        /// 解析指定节点所属流程的存取 key：优先用稳定 TaskId，无法解析时回退为“名:流程名”。
        /// 同一流程所有耗时节点解析出的 key 一致，从而共用一套参数，且流程改名后 key 不变。
        /// </summary>
        public static string ResolveKey(AElementNode node)
        {
            string taskId = ResolveTaskId(node);
            if (!string.IsNullOrWhiteSpace(taskId))
                return taskId;

            return "名:" + ResolveFlowName(node);
        }

        /// <summary>
        /// 读取某流程key的共享耗时参数；未配置时返回默认值（阈值-1全打印，间隔100）。
        /// </summary>
        public static FlowTimingParam Get(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                key = DefaultKey;

            lock (_sync)
            {
                EnsureLoadedLocked();

                if (_cache.TryGetValue(key, out var cached))
                    return new FlowTimingParam(cached);
            }

            return new FlowTimingParam();
        }

        /// <summary>
        /// 写入某流程key的共享耗时参数并持久化；同流程所有耗时节点共读同一份。
        /// </summary>
        public static void Set(string key, int thresholdMs, int statisticsInterval)
        {
            if (string.IsNullOrWhiteSpace(key))
                key = DefaultKey;
            if (statisticsInterval <= 0)
                statisticsInterval = 100;

            lock (_sync)
            {
                EnsureLoadedLocked();

                _cache[key] = new FlowTimingParam
                {
                    ThresholdMs = thresholdMs,
                    StatisticsInterval = statisticsInterval
                };

                PersistLocked();
            }
        }

        /// <summary>解析节点所属流程的 TaskId（无法解析返回空）</summary>
        private static string ResolveTaskId(AElementNode node)
        {
            try
            {
                var designer = SdkServices.WorkflowDesigner;
                if (designer == null)
                    return string.Empty;

                var taskTree = designer.GetTaskTree(node);
                string name = taskTree?.Data?.Name;
                if (string.IsNullOrWhiteSpace(name))
                    return string.Empty;

                string norm = Normalize(name);
                var flows = designer.GetTaskNameAndIds();
                if (flows == null)
                    return string.Empty;

                foreach (var pair in flows)
                {
                    string flowName = pair.Item1;
                    if (string.IsNullOrWhiteSpace(flowName))
                        continue;
                    if (Normalize(flowName) == norm)
                        return pair.Item2 ?? string.Empty;
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"解析流程TaskId失败: {ex.Message}");
            }

            return string.Empty;
        }

        /// <summary>解析指定节点所属流程的规范化流程名</summary>
        private static string ResolveFlowName(AElementNode node)
        {
            try
            {
                var taskTree = SdkServices.WorkflowDesigner?.GetTaskTree(node);
                string name = taskTree?.Data?.Name ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name))
                    return DefaultKey;
                return Normalize(name);
            }
            catch
            {
                return DefaultKey;
            }
        }

        private static string Normalize(string name)
        {
            return name.Replace("<", "《").Replace(">", "》");
        }

        /// <summary>确保缓存已从配置加载</summary>
        private static void EnsureLoadedLocked()
        {
            if (_loaded)
                return;

            _cache.Clear();
            var config = SdkServices.Config;
            if (config != null)
            {
                try
                {
                    string json = config.ReadConfig(Section, TableKey, "");
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        var dict = JsonSerializer.Deserialize<Dictionary<string, FlowTimingParam>>(json);
                        if (dict != null)
                        {
                            foreach (var kv in dict)
                            {
                                if (!string.IsNullOrWhiteSpace(kv.Key))
                                    _cache[kv.Key] = kv.Value ?? new FlowTimingParam();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogHelper.Warning($"读取流程计时参数表失败: {ex.Message}");
                }
            }

            _loaded = true;
        }

        /// <summary>将整表 JSON 持久化到配置</summary>
        private static void PersistLocked()
        {
            var config = SdkServices.Config;
            if (config == null)
                return;

            try
            {
                string json = JsonSerializer.Serialize(_cache);
                config.WriteConfig(Section, TableKey, json);
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"写入流程计时参数表失败: {ex.Message}");
            }
        }
    }
}
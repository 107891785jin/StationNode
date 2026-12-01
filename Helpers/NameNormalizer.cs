using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 名称归一化与等价判定。
    ///
    /// 解决的问题：工位名、检测名在**设计态**按当时界面语言写入（工位1 / Station1 / สถานี1），
    /// 运行期语言切换后，直接用字符串相等比较会全部失配（设备配置、全局变量、队列组、流程名）。
    /// 本类把名称归一为“语义等价类”：同编号 + 同关键字语义即视为同一工位/检测。
    ///
    /// 设计约束：
    /// - 纯内存计算，不访问工作流设计器/工位参数服务，避免与工程加载互相递归、避免界面线程互等；
    /// - 变体集合按名称缓存（30 秒 TTL，copy-on-write + volatile），语言切换后自动失效；
    /// - 任何异常都退化为“字符串相等”判定，不影响主流程。
    /// </summary>
    internal static class NameNormalizer
    {
        /// <summary>名称变体缓存有效期（毫秒）</summary>
        private const int CACHE_TTL_MS = 30_000;

        /// <summary>缓存条目上限，超限整体清空</summary>
        private const int CACHE_MAX_ENTRIES = 256;

        /// <summary>工位段正则：[xxx]</summary>
        private static readonly Regex StationSegmentPattern = new(@"\[([^\]]+)\]", RegexOptions.Compiled);

        /// <summary>连续空白正则</summary>
        private static readonly Regex WhitespacePattern = new(@"\s+", RegexOptions.Compiled);

        /// <summary>名称变体缓存</summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, VariantEntry> VariantCache
            = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>缓存条目</summary>
        private sealed class VariantEntry
        {
            public VariantEntry(HashSet<string> variants, long expireTicks)
            {
                Variants = variants;
                ExpireTicks = expireTicks;
            }

            public HashSet<string> Variants { get; }

            public long ExpireTicks { get; }
        }

        /// <summary>
        /// 清空名称变体缓存（语言切换后调用，使新语言写法立即生效）
        /// </summary>
        public static void InvalidateCache()
        {
            VariantCache.Clear();
        }

        #region 基础归一

        /// <summary>
        /// 名称归一：去中括号、去首尾空白、压缩内部空白。
        /// </summary>
        public static string Normalize(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            try
            {
                string value = StationSegmentPattern.Replace(name, " ");
                value = WhitespacePattern.Replace(value, " ").Trim();
                return value;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"名称归一失败，返回原文: 名称={name}, {ex.Message}");
                return name.Trim();
            }
        }

        /// <summary>
        /// 提取名称末尾的编号（无编号返回 0）。
        /// </summary>
        public static int ExtractTrailingNumber(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return 0;

            string value = name.Trim();
            int end = value.Length;
            while (end > 0 && char.IsDigit(value[end - 1]))
                end--;

            if (end == value.Length)
                return 0;

            return int.TryParse(value.AsSpan(end), out int number) ? number : 0;
        }

        /// <summary>
        /// 移除名称末尾编号后的前缀部分（无编号返回原值）。
        /// </summary>
        public static string RemoveTrailingNumber(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            string value = name.Trim();
            int end = value.Length;
            while (end > 0 && char.IsDigit(value[end - 1]))
                end--;

            return value[..end].Trim();
        }

        /// <summary>
        /// 去掉名称中所有“工位”关键字的语言写法，仅保留业务前缀（如 工位1/Station1 → 1）。
        /// </summary>
        public static string RemoveStationKeyword(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return string.Empty;

            try
            {
                string value = name.Trim();
                foreach (var variant in FlowNameMatcher.GetKeywordVariants(FlowNameMatcher.StationKeyword))
                {
                    if (variant.Length == 0)
                        continue;
                    value = ReplaceAllIgnoreCase(value, variant, string.Empty);
                }

                return WhitespacePattern.Replace(value, " ").Trim();
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"剔除工位关键字失败: 名称={name}, {ex.Message}");
                return name.Trim();
            }
        }

        #endregion

        #region 等价判定

        /// <summary>
        /// 判断两个名称是否指向同一工位/检测（跨语言、忽略大小写与中括号差异）。
        /// </summary>
        public static bool AreEquivalent(string left, string right)
        {
            string a = Normalize(left);
            string b = Normalize(right);

            if (a.Length == 0 || b.Length == 0)
                return false;

            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
                return true;

            try
            {
                int numberA = ExtractTrailingNumber(a);
                int numberB = ExtractTrailingNumber(b);

                // 编号明确不同：一定不是同一工位（工位1 ≠ 工位11）
                if ((numberA > 0 || numberB > 0) && numberA != numberB)
                    return false;

                foreach (var variant in GetNameVariants(a))
                {
                    if (string.Equals(variant, b, StringComparison.OrdinalIgnoreCase))
                        return true;
                }

                foreach (var variant in GetNameVariants(b))
                {
                    if (string.Equals(variant, a, StringComparison.OrdinalIgnoreCase))
                        return true;
                }

                // 关键字缀不同语言但业务语义一致：工位1 / Station1 / สถานี1
                if (numberA > 0 && string.Equals(RemoveStationKeyword(a), RemoveStationKeyword(b), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"名称等价判定失败，退化为字符串比较: {a} / {b}, {ex.Message}");
            }

            return false;
        }

        /// <summary>
        /// 在候选名称中查找与目标等价的项；无匹配返回 null。
        /// </summary>
        public static string FindEquivalent(string target, IEnumerable<string> candidates)
        {
            if (string.IsNullOrWhiteSpace(target) || candidates == null)
                return null;

            string trimmed = target.Trim();
            string found = null;

            foreach (var candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate))
                    continue;

                if (string.Equals(candidate.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                    return candidate.Trim();

                // 等价候选作为兜底，优先返回第一个
                if (found == null && AreEquivalent(candidate, trimmed))
                    found = candidate.Trim();
            }

            return found;
        }

        /// <summary>
        /// 获取名称的工位关键字替换变体（工位1 → Station1 / สถานี1 …）。
        /// 返回集合为内部缓存，调用方只读，禁止修改。
        /// </summary>
        public static HashSet<string> GetNameVariants(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string key = name.Trim();
            long now = Environment.TickCount64;

            if (VariantCache.TryGetValue(key, out var exists) && exists.ExpireTicks > now)
                return exists.Variants;

            var variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { key };
            try
            {
                var stationVariants = FlowNameMatcher.GetKeywordVariants(FlowNameMatcher.StationKeyword);
                foreach (var current in stationVariants)
                {
                    if (string.IsNullOrEmpty(current) || key.IndexOf(current, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    foreach (var replacement in stationVariants)
                    {
                        if (string.IsNullOrEmpty(replacement) ||
                            string.Equals(replacement, current, StringComparison.OrdinalIgnoreCase))
                            continue;

                        variants.Add(ReplaceAllIgnoreCase(key, current, replacement));
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"构建工位名变体失败，退化为原始名称: 名称={key}, {ex.Message}");
            }

            if (VariantCache.Count > CACHE_MAX_ENTRIES)
                VariantCache.Clear();

            VariantCache[key] = new VariantEntry(variants, now + CACHE_TTL_MS);
            return variants;
        }

        #endregion

        #region 检测名归一

        /// <summary>
        /// 检测名归一为“检测N”：
        /// - 有末尾编号：统一为“检测 + 编号”（相机1/采集1/Detection1 → 检测1）；
        /// - 无编号：仅做“采集/检测”同义归并为“检测”。
        /// 归一结果用于检测日志文件名（《检测N》）与汇总队列列名比对，保证跨语言一致。
        /// </summary>
        public static string NormalizeDetectionName(string rawDetectionName)
        {
            if (string.IsNullOrWhiteSpace(rawDetectionName))
                return string.Empty;

            string value = Normalize(rawDetectionName);
            int number = ExtractTrailingNumber(value);

            return number > 0
                ? $"{FlowNameMatcher.DetectKeyword}{number}"
                : FlowNameMatcher.DetectKeyword;
        }

        /// <summary>
        /// 从任务名中提取检测编号（检测1 / Detection2 / การตรวจสอบ3 均可识别）。
        /// </summary>
        /// <param name="taskName">任务树名称</param>
        /// <param name="number">检测编号，未识别返回 0</param>
        /// <returns>是否识别成功</returns>
        public static bool TryGetDetectionNumber(string taskName, out int number)
        {
            number = 0;
            if (!TryLocateDetectionNumber(taskName, out _, out _, out int found))
                return false;

            number = found;
            return true;
        }

        /// <summary>
        /// 将任务名中的检测编号替换为目标编号，保留原有语言写法（检测1 → 检测3 / Detection1 → Detection3）。
        /// 未找到“检测+编号”结构时返回原名称。
        /// </summary>
        public static string ReplaceDetectionNumber(string taskName, int targetNumber)
        {
            if (string.IsNullOrWhiteSpace(taskName) || targetNumber <= 0)
                return taskName;

            try
            {
                if (!TryLocateDetectionNumber(taskName, out int digitStart, out int digitEnd, out _))
                    return taskName;

                return string.Concat(
                    taskName.AsSpan(0, digitStart),
                    targetNumber.ToString(),
                    taskName.AsSpan(digitEnd));
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"替换检测编号失败，返回原名称: 名称={taskName}, {ex.Message}");
                return taskName;
            }
        }

        /// <summary>
        /// 定位任务名中“检测关键字 + 可选空格 + 数字”的数字区间
        /// </summary>
        private static bool TryLocateDetectionNumber(string taskName, out int digitStart, out int digitEnd, out int number)
        {
            digitStart = 0;
            digitEnd = 0;
            number = 0;

            if (string.IsNullOrWhiteSpace(taskName))
                return false;

            try
            {
                foreach (var variant in FlowNameMatcher.GetKeywordVariants(FlowNameMatcher.DetectKeyword))
                {
                    if (variant.Length == 0)
                        continue;

                    int searchStart = 0;
                    while (searchStart < taskName.Length)
                    {
                        int index = taskName.IndexOf(variant, searchStart, StringComparison.OrdinalIgnoreCase);
                        if (index < 0)
                            break;

                        int start = index + variant.Length;
                        while (start < taskName.Length && taskName[start] == ' ')
                            start++;

                        int end = start;
                        while (end < taskName.Length && char.IsDigit(taskName[end]))
                            end++;

                        if (end > start && int.TryParse(taskName.AsSpan(start, end - start), out int parsed))
                        {
                            digitStart = start;
                            digitEnd = end;
                            number = parsed;
                            return true;
                        }

                        searchStart = index + variant.Length;
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"定位检测编号失败: 名称={taskName}, {ex.Message}");
            }

            return false;
        }

        /// <summary>
        /// 将任务名第一个工位段（[xxx]）替换为目标工位名；无工位段时返回原名称。
        /// </summary>
        public static string ReplaceStationSegment(string taskName, string targetStationName)
        {
            if (string.IsNullOrWhiteSpace(taskName) || string.IsNullOrWhiteSpace(targetStationName))
                return taskName;

            try
            {
                var match = StationSegmentPattern.Match(taskName);
                if (!match.Success)
                    return taskName;

                var group = match.Groups[1];
                return string.Concat(
                    taskName.AsSpan(0, group.Index),
                    targetStationName.Trim(),
                    taskName.AsSpan(group.Index + group.Length));
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"替换工位段失败，返回原名称: 名称={taskName}, {ex.Message}");
                return taskName;
            }
        }

        #endregion

        #region 内部工具

        private static string ReplaceAllIgnoreCase(string source, string oldValue, string newValue)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(oldValue))
                return source;

            var builder = new StringBuilder(source.Length);
            int start = 0;
            while (true)
            {
                int index = source.IndexOf(oldValue, start, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                {
                    builder.Append(source, start, source.Length - start);
                    break;
                }

                builder.Append(source, start, index - start);
                builder.Append(newValue);
                start = index + oldValue.Length;
            }

            return builder.ToString();
        }

        #endregion
    }
}

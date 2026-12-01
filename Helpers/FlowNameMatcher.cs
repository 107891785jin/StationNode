using Samsun.SGamma.Language;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 名称关键字多语言匹配器。
    ///
    /// 背景：任务树名称、全局变量名、队列列名等“名称类”标识在**设计态**生成并持久化到工程文件，
    /// 其文本取决于当时的界面语言；而运行期界面语言可能已被切换（中文/英文/泰语…）。
    /// 原实现统一使用 <c>"关键字".ToLanguage()</c> 与运行期语言比对，一旦设计语言与运行语言不一致，
    /// 流程类型识别、工位提取、变量查找全部失效。
    ///
    /// 因此本类把“关键字”还原为**语言无关的语义集合**：原始中文 + 内置英文别名 +
    /// 宿主全部语言词条译文（含反向映射兜底），任何匹配都对该集合整体成立。
    ///
    /// 并发与故障隔离：
    /// - 词表快照与关键字变体均采用 copy-on-write + volatile 发布，读路径无锁；
    /// - 重建仅允许单线程进入（Interlocked 守卫），其余线程继续使用旧快照，避免界面线程与工作线程互等；
    /// - 词表读取（宿主 SDK）全程 try/catch 隔离，任何异常都回退为“原始中文关键字”，
    ///   保证语言组件故障不会中断生产流程。
    /// </summary>
    internal static class FlowNameMatcher
    {
        #region 关键字常量（原始中文名，仅作匹配语义标识，禁止翻译）

        /// <summary>开始</summary>
        public const string StartKeyword = "开始";

        /// <summary>采集</summary>
        public const string CollectKeyword = "采集";

        /// <summary>检测</summary>
        public const string DetectKeyword = "检测";

        /// <summary>结束</summary>
        public const string EndKeyword = "结束";

        /// <summary>初始化</summary>
        public const string InitKeyword = "初始化";

        /// <summary>复位</summary>
        public const string ResetKeyword = "复位";

        /// <summary>工位</summary>
        public const string StationKeyword = "工位";

        /// <summary>流程状态</summary>
        public const string ProcessStatusKeyword = "流程状态";

        /// <summary>虚拟码</summary>
        public const string VirtualCodeKeyword = "虚拟码";

        /// <summary>开始信号地址</summary>
        public const string StartAddressKeyword = "开始信号地址";

        /// <summary>结束信号地址</summary>
        public const string EndAddressKeyword = "结束信号地址";

        /// <summary>完成信号地址</summary>
        public const string CompleteAddressKeyword = "完成信号地址";

        /// <summary>分档信号地址</summary>
        public const string BinAddressKeyword = "分档信号地址";

        /// <summary>分档</summary>
        public const string BinKeyword = "分档";

        /// <summary>分档结果</summary>
        public const string BinResultKeyword = "分档结果";

        #endregion

        #region 常量与静态资源

        /// <summary>词表/变体缓存有效期（毫秒）。语言切换后最迟该时长内自动生效</summary>
        private const int CACHE_TTL_MS = 60_000;

        /// <summary>变体缓存条目上限，超限整体清空，防止异常调用导致无界增长</summary>
        private const int VARIANT_CACHE_MAX_ENTRIES = 256;

        /// <summary>工位段正则：[xxx]</summary>
        private static readonly Regex StationSegmentPattern = new(@"\[([^\]]+)\]", RegexOptions.Compiled);

        /// <summary>空结果（只读，禁止调用方修改）</summary>
        private static readonly HashSet<string> EmptyVariants = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 内置英文别名：宿主词条缺失（未导入词条表/未配置英文）时的兜底，
        /// 保证英文设计态名称在中文界面下同样可识别。
        /// </summary>
        private static readonly Dictionary<string, string[]> BuiltInAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            [StartKeyword] = new[] { "Start" },
            [CollectKeyword] = new[] { "Collect", "Collecting", "Acquisition", "Acquire", "Capture" },
            [DetectKeyword] = new[] { "Detect", "Detection", "Inspect", "Inspection" },
            [EndKeyword] = new[] { "End", "Finish" },
            [InitKeyword] = new[] { "Init", "Initialize", "Initialization" },
            [ResetKeyword] = new[] { "Reset" },
            [StationKeyword] = new[] { "Station" },
            [ProcessStatusKeyword] = new[] { "ProcessStatus", "Process Status", "FlowStatus", "ProcessState" },
            [VirtualCodeKeyword] = new[] { "VirtualCode", "Virtual Code" },
            [StartAddressKeyword] = new[] { "StartSignalAddress", "StartAddress" },
            [EndAddressKeyword] = new[] { "EndSignalAddress", "EndAddress" },
            [CompleteAddressKeyword] = new[] { "CompleteSignalAddress", "CompleteAddress", "FinishSignalAddress" },
            [BinAddressKeyword] = new[] { "BinSignalAddress", "BinAddress", "GradeSignalAddress" },
            [BinKeyword] = new[] { "Bin", "Binning", "Grade" },
            [BinResultKeyword] = new[] { "BinResult", "BinningResult", "GradeResult" },
        };

        /// <summary>关键字变体缓存（关键字 → 变体集合）</summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, VariantEntry> VariantCache
            = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>宿主词表快照（每个语言一份字典）</summary>
        private static Dictionary<string, string>[] _languageSnapshot;

        /// <summary>词表快照过期时间戳（Environment.TickCount64）</summary>
        private static long _languageSnapshotExpireTicks;

        /// <summary>词表重建守卫：0=空闲，1=重建中</summary>
        private static int _rebuilding;

        /// <summary>缓存条目：变体集合 + 过期时间</summary>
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

        #endregion

        #region 变体获取

        /// <summary>
        /// 静态构造：订阅宿主语言切换事件，使新语言立即生效（否则需等待缓存过期）
        /// </summary>
        static FlowNameMatcher()
        {
            try
            {
                LocalizationManager.CultureChanged += OnCultureChanged;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"订阅语言切换事件失败，依赖缓存过期自动生效: {ex.Message}");
            }
        }

        private static void OnCultureChanged(object sender, EventArgs e)
        {
            try
            {
                InvalidateCache();
                NameNormalizer.InvalidateCache();
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"语言切换清理多语言缓存失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 获取关键字的全部语言写法（含原始中文、内置英文别名、宿主词条译文）。
        /// 返回集合为内部缓存，调用方只读，禁止修改。
        /// </summary>
        /// <param name="keyword">原始中文关键字</param>
        public static HashSet<string> GetKeywordVariants(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return EmptyVariants;

            string key = keyword.Trim();
            long now = Environment.TickCount64;

            if (VariantCache.TryGetValue(key, out var exists) && exists.ExpireTicks > now)
                return exists.Variants;

            HashSet<string> variants;
            try
            {
                variants = BuildVariants(key);
            }
            catch (Exception ex)
            {
                // 匹配失败必须降级为原始关键字，不能因词表异常影响生产流程
                LogHelper.Debug($"构建多语言关键字变体失败，降级为原始关键字: 关键字={key}, {ex.Message}");
                variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { key };
            }

            if (VariantCache.Count > VARIANT_CACHE_MAX_ENTRIES)
                VariantCache.Clear();

            VariantCache[key] = new VariantEntry(variants, now + CACHE_TTL_MS);
            return variants;
        }

        private static HashSet<string> BuildVariants(string keyword)
        {
            var variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { keyword };

            if (BuiltInAliases.TryGetValue(keyword, out var aliases))
            {
                foreach (var alias in aliases)
                {
                    if (!string.IsNullOrWhiteSpace(alias))
                        variants.Add(alias.Trim());
                }
            }

            string current = keyword.ToLanguage();
            if (!string.IsNullOrWhiteSpace(current))
                variants.Add(current.Trim());

            foreach (var dictionary in GetLanguageDictionaries())
            {
                // 词条方向一：原文 → 译文
                if (dictionary.TryGetValue(keyword, out var translated) && !string.IsNullOrWhiteSpace(translated))
                    variants.Add(translated.Trim());

                // 词条方向二：译文 → 原文（部分语言包以译文为键），反向兜底
                foreach (var pair in dictionary)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null)
                        continue;
                    if (string.Equals(pair.Value.Trim(), keyword, StringComparison.OrdinalIgnoreCase))
                        variants.Add(pair.Key.Trim());
                }
            }

            variants.Remove(string.Empty);
            return variants;
        }

        /// <summary>
        /// 获取宿主全部语言词表快照（60 秒缓存）。
        /// 单线程重建、其余线程沿用旧快照，避免持锁调用宿主 SDK。
        /// </summary>
        private static Dictionary<string, string>[] GetLanguageDictionaries()
        {
            long now = Environment.TickCount64;
            var snapshot = Volatile.Read(ref _languageSnapshot);
            if (snapshot != null && now < Volatile.Read(ref _languageSnapshotExpireTicks))
                return snapshot;

            // 已有线程在重建：直接沿用旧快照（首次加载时可能为空数组），不阻塞生产线程
            if (Interlocked.CompareExchange(ref _rebuilding, 1, 0) != 0)
                return snapshot ?? Array.Empty<Dictionary<string, string>>();

            try
            {
                var dictionaries = new List<Dictionary<string, string>>();
                var languages = new List<string>();

                try
                {
                    var provider = LocalizationManager.GetLanguageTypes;
                    var list = provider?.Invoke();
                    if (list != null)
                    {
                        foreach (var language in list)
                        {
                            if (!string.IsNullOrWhiteSpace(language))
                                languages.Add(language.Trim());
                        }
                    }
                }
                catch (Exception ex)
                {
                    LogHelper.Debug($"获取宿主语言列表失败: {ex.Message}");
                }

                // 当前语言可能不在语言列表中（未注册），单独补入
                string current = LocalizationManager.CurrentLanguage;
                if (!string.IsNullOrWhiteSpace(current) && !languages.Exists(l => string.Equals(l, current, StringComparison.OrdinalIgnoreCase)))
                    languages.Add(current.Trim());

                foreach (var language in languages)
                {
                    try
                    {
                        var dictionary = LocalizationManager.GetLanguageDict(language);
                        if (dictionary != null && dictionary.Count > 0)
                            dictionaries.Add(dictionary);
                    }
                    catch (Exception ex)
                    {
                        LogHelper.Debug($"读取语言词表失败，跳过该语言: 语言={language}, {ex.Message}");
                    }
                }

                var result = dictionaries.ToArray();
                Volatile.Write(ref _languageSnapshotExpireTicks, now + CACHE_TTL_MS);
                Volatile.Write(ref _languageSnapshot, result);
                return result;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"刷新多语言词表快照失败，沿用上一次快照: {ex.Message}");
                Volatile.Write(ref _languageSnapshotExpireTicks, now + CACHE_TTL_MS);
                var fallback = snapshot ?? Array.Empty<Dictionary<string, string>>();
                Volatile.Write(ref _languageSnapshot, fallback);
                return fallback;
            }
            finally
            {
                Interlocked.Exchange(ref _rebuilding, 0);
            }
        }

        /// <summary>
        /// 清空缓存（语言切换后可主动调用，使新语言立即生效）
        /// </summary>
        public static void InvalidateCache()
        {
            VariantCache.Clear();
            Volatile.Write(ref _languageSnapshotExpireTicks, 0);
        }

        #endregion

        #region 匹配方法

        /// <summary>
        /// 文本是否包含关键字的任一语言写法
        /// </summary>
        /// <param name="text">待匹配文本（任务名/变量名/列名等）</param>
        /// <param name="keyword">原始中文关键字</param>
        public static bool ContainsKeyword(string text, string keyword)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(keyword))
                return false;

            foreach (var variant in GetKeywordVariants(keyword))
            {
                if (text.IndexOf(variant, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 文本是否与关键字整体等价（忽略大小写与首尾空白，允许任一语言写法）
        /// </summary>
        public static bool IsKeyword(string text, string keyword)
        {
            if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(keyword))
                return false;

            string trimmed = text.Trim();
            foreach (var variant in GetKeywordVariants(keyword))
            {
                if (string.Equals(trimmed, variant, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 任务树名称是否包含关键字：先剔除工位段（[xxx]）再匹配，
        /// 避免工位名中恰好含关键字造成误判。
        /// </summary>
        public static bool TaskNameContains(string taskTreeName, string keyword)
        {
            if (string.IsNullOrWhiteSpace(taskTreeName))
                return false;

            string scope = StripStationSegments(taskTreeName);
            if (string.IsNullOrEmpty(scope))
                scope = taskTreeName;

            return ContainsKeyword(scope, keyword);
        }

        /// <summary>
        /// 剔除文本中的工位段（[xxx]），返回剩余内容（已去首尾空白）
        /// </summary>
        public static string StripStationSegments(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return string.Empty;

            try
            {
                return StationSegmentPattern.Replace(source, " ").Trim();
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"剔除工位段失败，返回原文: {ex.Message}");
                return source.Trim();
            }
        }

        /// <summary>
        /// 用替换值替换文本中**首次出现**的关键字写法（保留原写法所在位置与其余内容不变）。
        /// 用于复制流程时保留设计态写法，只调整编号或工位名。
        /// </summary>
        /// <param name="source">原始文本</param>
        /// <param name="keyword">原始中文关键字</param>
        /// <param name="replacement">替换值</param>
        /// <param name="replaceAll">是否替换全部出现位置</param>
        public static string ReplaceKeyword(string source, string keyword, string replacement, bool replaceAll = false)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrWhiteSpace(keyword))
                return source;

            string result = source;
            foreach (var variant in GetKeywordVariants(keyword))
            {
                int index = result.IndexOf(variant, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    continue;

                result = replaceAll
                    ? ReplaceAllIgnoreCase(result, variant, replacement ?? string.Empty)
                    : string.Concat(result.AsSpan(0, index), replacement ?? string.Empty, result.AsSpan(index + variant.Length));
                break;
            }

            return result;
        }

        private static string ReplaceAllIgnoreCase(string source, string oldValue, string newValue)
        {
            if (string.IsNullOrEmpty(oldValue))
                return source;

            var builder = new System.Text.StringBuilder(source.Length);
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

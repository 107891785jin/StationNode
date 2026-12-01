using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Compatibility;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 名称归一化器：把可能被翻译成当前界面语言的「名称段」还原为持久化原始名。
    ///
    /// 背景：任务名中的 [工位段]、&lt;检测段&gt;、全局变量名、队列组名中的工位段，
    /// 以及工位设备/MQ 配置的键，都是创建时写入的原始文本，**不随界面语言变化**。
    /// 当历史数据或跨语言录入把这些段落写成了译文时，直接做字符串相等比较会全部断链
    /// （变量找不到、设备/MQ 配置读不到、队列列匹配失败、工位被误判为"已删除"而清理配置）。
    ///
    /// 本类只做内存态归一化，**不修改任何持久化数据**；任何异常一律回退原始值，不阻断主流程。
    ///
    /// 并发安全：注册表快照为不可变对象（copy-on-write + volatile 发布），运行期多工位线程并发只读安全。
    /// </summary>
    public static class NameNormalizer
    {
        /// <summary>已知工位名注册表的缓存有效期（毫秒）。工位配置由界面低频修改，过期重建即可感知新增/改名工位</summary>
        private const int REGISTRY_TTL_MS = 30000;

        private static readonly object _registryLock = new object();

        /// <summary>当前注册表快照（不可变，整体替换发布，禁止原地修改）</summary>
        private static volatile StationRegistry _registry;

        /// <summary>名称末尾数字（用于"检测N"列的容错匹配）</summary>
        private static readonly Regex TrailingNumberPattern = new(@"(\d+)\s*$", RegexOptions.Compiled);

        #region 工位名归一化

        /// <summary>
        /// 归一化工位名：优先按持久化原始名返回（命中工位设备/MQ 配置键或全局变量名的工位段），
        /// 传入译文时返回其对应的原始名；无法识别时原样返回（去空白）。
        /// </summary>
        /// <param name="rawStationName">从中括号或配置中取得的工位名，可能是译文</param>
        /// <returns>归一化后的工位名；入参为空时原样返回</returns>
        public static string ToCanonicalStationName(string rawStationName)
        {
            if (string.IsNullOrWhiteSpace(rawStationName))
                return rawStationName;

            string trimmed = rawStationName.Trim();
            try
            {
                // 注册表已按已知工位名建立了「译文 + 原始名 → 原始名」索引，此处为 O(1) 查找
                if (GetRegistry().TranslationToCanonical.TryGetValue(trimmed, out var canonical)
                    && !string.IsNullOrWhiteSpace(canonical))
                    return canonical;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"工位名归一化失败，回退原始名: {trimmed}, {ex.Message}");
            }

            return trimmed;
        }

        #endregion

        #region 名称等价比较

        /// <summary>
        /// 判断两个名称是否指向同一对象：完全相同（忽略大小写）、或任一方是另一方的语言译文/同义写法。
        /// 用于替换原先的字符串相等比较，使译文与原始名可以互相命中，且与当前界面语言无关。
        /// </summary>
        /// <param name="a">名称 A（允许为空）</param>
        /// <param name="b">名称 B（允许为空）</param>
        /// <returns>等价返回 true；任一为空返回 false</returns>
        public static bool AreEquivalent(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
                return false;

            string left = a.Trim();
            string right = b.Trim();

            if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase))
                return true;

            try
            {
                // 1. 已知工位名：直接比归一化结果（O(1)，运行期高频调用路径）
                var translations = GetRegistry().TranslationToCanonical;
                if (translations.TryGetValue(left, out var canonicalLeft)
                    && translations.TryGetValue(right, out var canonicalRight))
                {
                    return string.Equals(canonicalLeft, canonicalRight, StringComparison.OrdinalIgnoreCase);
                }

                // 2. 其余名称（工位译文、检测N 列名等）：按全部语言译文/同义写法双向比较
                return FlowNameMatcher.IsEquivalent(left, right);
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"名称等价比较失败，按不相等处理: {left} / {right}, {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// 提取名称末尾的数字（如 "检测12" / "Camera12" → 12）。
        /// 供"检测N"队列列的容错匹配使用，无数字返回 0。
        /// </summary>
        /// <param name="text">待解析名称</param>
        /// <returns>末尾数字；无数字或解析失败返回 0</returns>
        public static int ExtractTrailingNumber(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;

            var match = TrailingNumberPattern.Match(text.Trim());
            return match.Success && int.TryParse(match.Groups[1].Value, out int number) ? number : 0;
        }

        #endregion

        #region 已知工位名注册表

        /// <summary>不可变的工位名注册表快照</summary>
        private sealed class StationRegistry
        {
            public StationRegistry(Dictionary<string, string> translationToCanonical, long createdTick)
            {
                TranslationToCanonical = translationToCanonical;
                CreatedTick = createdTick;
            }

            /// <summary>译文（含原始名自身）→ 原始名</summary>
            public Dictionary<string, string> TranslationToCanonical { get; }

            /// <summary>快照创建时刻（Environment.TickCount64）</summary>
            public long CreatedTick { get; }
        }

        /// <summary>获取注册表快照：未过期直接复用，过期后加锁重建（并发下只有一个线程重建）</summary>
        private static StationRegistry GetRegistry()
        {
            var snapshot = _registry;
            if (snapshot != null && Environment.TickCount64 - snapshot.CreatedTick < REGISTRY_TTL_MS)
                return snapshot;

            lock (_registryLock)
            {
                snapshot = _registry;
                if (snapshot != null && Environment.TickCount64 - snapshot.CreatedTick < REGISTRY_TTL_MS)
                    return snapshot;

                var rebuilt = BuildRegistry();
                _registry = rebuilt;
                return rebuilt;
            }
        }

        /// <summary>
        /// 采集已知工位原始名：工位设备/MQ 配置键 + 全局变量名中的工位段。
        /// 全部来源都读取失败时返回空注册表（归一化自动退化为"原样返回"）。
        /// </summary>
        /// <remarks>
        /// 这里刻意不查询工作流任务列表与工位参数服务：注册表会被节点执行热路径（日志/信号/队列节点）调用，
        /// 而工作流查询属于 SDK/界面侧能力，放在持锁构建中既有性能开销，也有与界面线程互等的风险。
        /// </remarks>
        private static StationRegistry BuildRegistry()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                foreach (var key in StationDeviceHelper.GetAllRecords().Keys)
                    AddName(names, key);
                foreach (var key in StationMqHelper.GetAllRecords().Keys)
                    AddName(names, key);
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"读取工位配置键失败，工位名归一化将仅依赖变量名: {ex.Message}");
            }

            try
            {
                var defines = SdkServices.GlobalVariableManager?.GlobalVariableDefines;
                if (defines != null)
                {
                    foreach (var define in defines)
                    {
                        if (string.IsNullOrWhiteSpace(define?.Name))
                            continue;

                        // 变量名形如 [工位1]开始信号地址 / [工位1]虚拟码1，中括号段即工位原始名
                        foreach (var segment in LogElementNodeHelper.GetStationSegments(define.Name))
                            AddName(names, segment);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"读取全局变量工位段失败，工位名归一化将仅依赖工位配置: {ex.Message}");
            }

            var canonicalNames = new string[names.Count];
            names.CopyTo(canonicalNames);

            var translations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in canonicalNames)
            {
                // 原始名自身：命中时返回配置中的原始大小写，保证按名拼装变量/队列名时能精确命中
                translations[name] = name;

                try
                {
                    // 各语言译文（含中文原始名与内置同义写法）：按名称建立的索引与当前界面语言无关
                    foreach (var variant in FlowNameMatcher.GetKeywordVariants(name))
                        AddTranslation(translations, variant, name);

                    // 关键字替换组合：工位1 → Station1 / สถานี1（工位关键字换成各语言写法，编号保持）
                    foreach (var composed in BuildKeywordComposedVariants(name))
                        AddTranslation(translations, composed, name);
                }
                catch (Exception ex)
                {
                    LogHelper.Debug($"工位名译文解析失败: {name}, {ex.Message}");
                }
            }

            return new StationRegistry(translations, Environment.TickCount64);
        }

        /// <summary>
        /// 生成"工位关键字替换"组合写法：把名称中的工位关键字换成各语言写法，其余部分（编号等）保持不变。
        /// 例如 "工位1" → "Station1"、"สถานี1"。
        /// </summary>
        private static IEnumerable<string> BuildKeywordComposedVariants(string name)
        {
            var keywordVariants = FlowNameMatcher.GetKeywordVariants(FlowNameMatcher.STATION);

            // 定位名称中已存在的工位关键字写法（原文或任一译文）
            foreach (var keyword in keywordVariants)
            {
                if (string.IsNullOrWhiteSpace(keyword))
                    continue;

                int index = name.IndexOf(keyword.Trim(), StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    continue;

                string prefix = name.Substring(0, index);
                string suffix = name.Substring(index + keyword.Trim().Length);

                foreach (var target in keywordVariants)
                {
                    if (string.IsNullOrWhiteSpace(target))
                        continue;

                    yield return prefix + target.Trim() + suffix;
                }

                yield break;
            }
        }

        /// <summary>登记译文 → 原始名：译文冲突时保留先出现的原始名，避免来回抖动</summary>
        private static void AddTranslation(Dictionary<string, string> translations, string variant, string canonicalName)
        {
            if (string.IsNullOrWhiteSpace(variant))
                return;

            string key = variant.Trim();
            if (key.Length == 0 || string.Equals(key, canonicalName, StringComparison.Ordinal))
                return;

            if (!translations.ContainsKey(key))
                translations[key] = canonicalName;
        }

        /// <summary>加入注册表：去空白后长度非空的名称</summary>
        private static void AddName(HashSet<string> names, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return;

            var trimmed = name.Trim();
            if (trimmed.Length > 0)
                names.Add(trimmed);
        }

        #endregion
    }
}

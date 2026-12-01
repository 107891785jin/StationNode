using Samsun.SGamma.Common;
using Samsun.SGamma.Language;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 流程/节点名称匹配器。
    ///
    /// 工作流任务名、节点名、变量名均为创建时写入的原始文本，**不随界面语言变化**；
    /// 但现场存在"在英文/泰语界面下创建流程"的情况（如 [工位1]&lt;began&gt;、initialization），
    /// 因此按名称做的流程类型判断必须**与当前界面语言无关**：
    /// 匹配时同时接受「原始名 + 宿主语言字典中该关键字的全部语言译文 + 内置同义写法」。
    ///
    /// 数据来源：宿主语言字典（T_Language）按语言分列保存了每个 Key 的译文，
    /// 通过反射读取该类型（Samsun.SGamma.Common.UI 的 LocalizationManager）取得全部语言字典；
    /// 字典不可用时退化为内置别名表，保证任何情况下都能匹配中文原始名。
    ///
    /// 并发安全：变体表为 ConcurrentDictionary 缓存 + TTL 整表失效，多线程并发只读；
    /// 故障隔离：所有反射/字典读取均 try/catch，失败只记 Debug 日志并回退原始名，不影响主流程。
    /// </summary>
    public static class FlowNameMatcher
    {
        #region 名称关键字（原始名，禁止翻译）

        /// <summary>开始流程关键字</summary>
        public const string START = "开始";

        /// <summary>采集流程关键字</summary>
        public const string COLLECTION = "采集";

        /// <summary>检测流程关键字</summary>
        public const string DETECTION = "检测";

        /// <summary>结束流程关键字</summary>
        public const string END = "结束";

        /// <summary>初始化流程关键字</summary>
        public const string INIT = "初始化";

        /// <summary>复位流程关键字</summary>
        public const string RESET = "复位";

        /// <summary>工位段关键字（任务名中的 [xxx工位]）</summary>
        public const string STATION = "工位";

        /// <summary>流程状态变量名关键字</summary>
        public const string STATUS_VARIABLE = "流程状态";

        /// <summary>虚拟码变量名关键字</summary>
        public const string VIRTUAL_CODE_VARIABLE = "虚拟码";

        /// <summary>开始信号地址变量名关键字</summary>
        public const string START_SIGNAL_ADDRESS = "开始信号地址";

        /// <summary>结束信号地址变量名关键字</summary>
        public const string END_SIGNAL_ADDRESS = "结束信号地址";

        /// <summary>完成信号地址变量名关键字</summary>
        public const string COMPLETE_SIGNAL_ADDRESS = "完成信号地址";

        /// <summary>分档信号地址变量名关键字</summary>
        public const string BIN_SIGNAL_ADDRESS = "分档信号地址";

        #endregion

        #region 多语言变体

        /// <summary>变体缓存有效期（毫秒）：语言字典由人工低频维护，过期后整表失效重建即可感知新增译文</summary>
        private const int VARIANT_CACHE_TTL_MS = 60000;

        /// <summary>宿主语言服务所在程序集（同一类型名在多个程序集都存在，必须是这一个才持有语言字典）</summary>
        private const string LOCALIZATION_ASSEMBLY = "Samsun.SGamma.Common.UI";

        /// <summary>宿主语言服务类型全名</summary>
        private const string LOCALIZATION_TYPE = "Samsun.SGamma.Language.LocalizationManager";

        /// <summary>
        /// 内置同义写法兜底：字典缺失、宿主接口不可用或在非中文界面下录入的流程名仍可识别。
        /// 仅用于「识别」，不参与任何名称拼装与持久化。
        /// </summary>
        private static readonly Dictionary<string, string[]> FallbackAliases = new(StringComparer.Ordinal)
        {
            [START] = new[] { "start", "begin", "began", "beginning", "startup" },
            [COLLECTION] = new[] { "collection", "collect", "acquisition", "acquire", "capture" },
            [DETECTION] = new[] { "detection", "detect", "inspection", "inspect" },
            [END] = new[] { "end", "ending", "finish", "stop" },
            [INIT] = new[] { "init", "initialize", "initialization", "initialisation" },
            [RESET] = new[] { "reset", "restore" },
            [STATION] = new[] { "station" },
            [STATUS_VARIABLE] = new[] { "workflow status", "process status", "status" },
            [VIRTUAL_CODE_VARIABLE] = new[] { "virtual code", "virtualcode" },
            [START_SIGNAL_ADDRESS] = new[] { "start signal address" },
            [END_SIGNAL_ADDRESS] = new[] { "end signal address" },
            [COMPLETE_SIGNAL_ADDRESS] = new[] { "complete signal address" },
            [BIN_SIGNAL_ADDRESS] = new[] { "bin signal address" },
        };

        /// <summary>关键字 → 全部可识别写法（原始名、各语言译文、内置别名）</summary>
        private static readonly ConcurrentDictionary<string, string[]> VariantCache = new(StringComparer.Ordinal);

        private static long _variantCacheTick = Environment.TickCount64;

        /// <summary>宿主语言服务类型（只解析一次，避免反复扫描 AppDomain 程序集）</summary>
        private static Type _managerType;

        /// <summary>宿主各语言字典快照（不可变数组，整体替换发布）</summary>
        private static IDictionary[] _languageDictSnapshot = Array.Empty<IDictionary>();

        /// <summary>字典快照构建时刻（Environment.TickCount64，0 表示尚未构建）</summary>
        private static long _languageDictTick;

        private static readonly object _languageDictLock = new object();

        /// <summary>
        /// 取得关键字的全部可识别写法：原始名 + 宿主字典中各语言译文 + 内置别名。
        /// 结果按关键字缓存，非高频重建；任何异常都返回至少包含原始名的数组。
        /// </summary>
        /// <param name="keyword">中文原始关键字</param>
        /// <returns>写法数组（永不为 null）</returns>
        public static string[] GetKeywordVariants(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return Array.Empty<string>();

            EnsureVariantCacheFresh();
            return VariantCache.GetOrAdd(keyword, BuildVariants);
        }

        /// <summary>缓存过期时整表失效（并发下只有一个线程执行清理，其余继续读旧值，不影响正确性）</summary>
        private static void EnsureVariantCacheFresh()
        {
            long now = Environment.TickCount64;
            long built = Interlocked.Read(ref _variantCacheTick);
            if (now - built < VARIANT_CACHE_TTL_MS)
                return;

            if (Interlocked.CompareExchange(ref _variantCacheTick, now, built) == built)
                VariantCache.Clear();
        }

        /// <summary>构建单个关键字的写法集合</summary>
        private static string[] BuildVariants(string keyword)
        {
            var variants = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                variants.Add(keyword.Trim());

                if (FallbackAliases.TryGetValue(keyword, out var aliases))
                {
                    foreach (var alias in aliases)
                        AddVariant(variants, alias);
                }

                try
                {
                    foreach (var dictionary in GetLanguageDictionaries())
                    {
                        if (dictionary == null || !dictionary.Contains(keyword))
                            continue;

                        AddVariant(variants, dictionary[keyword] as string);
                    }
                }
                catch (Exception ex)
                {
                    LogHelper.Debug($"读取宿主语言字典失败，仅使用原始名与别名: {keyword}, {ex.Message}");
                }

                AddVariant(variants, keyword.ToLanguage());
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"构建名称变体失败，回退原始名: {keyword}, {ex.Message}");
                return new[] { keyword };
            }

            return variants.Where(v => !string.IsNullOrWhiteSpace(v)).ToArray();
        }

        private static void AddVariant(HashSet<string> variants, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            variants.Add(value.Trim());
        }

        /// <summary>
        /// 读取宿主字典中每一种语言的「Key → 译文」映射。
        /// 结果按 TTL 缓存快照：反射与程序集扫描每个有效期只发生一次，不进入节点执行热路径。
        /// </summary>
        /// <returns>语言字典快照；宿主接口不可用时为空数组</returns>
        private static IReadOnlyList<IDictionary> GetLanguageDictionaries()
        {
            long built = Interlocked.Read(ref _languageDictTick);
            if (built != 0 && Environment.TickCount64 - built < VARIANT_CACHE_TTL_MS)
                return _languageDictSnapshot;

            lock (_languageDictLock)
            {
                built = _languageDictTick;
                if (built != 0 && Environment.TickCount64 - built < VARIANT_CACHE_TTL_MS)
                    return _languageDictSnapshot;

                var rebuilt = BuildLanguageDictionaries();
                Volatile.Write(ref _languageDictSnapshot, rebuilt);
                Interlocked.Exchange(ref _languageDictTick, Environment.TickCount64);
                return rebuilt;
            }
        }

        /// <summary>构建全语言字典快照（失败返回空数组，调用方自动退化为原始名 + 内置别名）</summary>
        private static IDictionary[] BuildLanguageDictionaries()
        {
            var result = new List<IDictionary>();

            Type managerType = FindLocalizationManagerType();
            if (managerType == null)
                return Array.Empty<IDictionary>();

            // 首选：直接读取宿主的全语言字典（语言 → Key/译文），不依赖宿主是否已挂接语言列表委托
            try
            {
                var field = managerType.GetField("languageDic",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);

                object target = field != null && !field.IsStatic ? GetManagerInstance(managerType) : null;
                if (field?.GetValue(target) is IDictionary allLanguages)
                {
                    foreach (var value in allLanguages.Values)
                    {
                        if (value is IDictionary dictionary)
                            result.Add(dictionary);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"读取宿主全语言字典失败: {ex.Message}");
            }

            if (result.Count > 0)
                return result.ToArray();

            foreach (var language in GetConfiguredLanguages(managerType))
            {
                var dictionary = InvokeGetLanguageDict(managerType, language);
                if (dictionary != null)
                    result.Add(dictionary);
            }

            return result.ToArray();
        }

        /// <summary>
        /// 在已加载程序集中查找持有语言字典的宿主语言服务类型。
        /// 解析成功后静态缓存：程序集扫描只发生一次，不会进入每次匹配。
        /// </summary>
        private static Type FindLocalizationManagerType()
        {
            var cached = Volatile.Read(ref _managerType);
            if (cached != null)
                return cached;

            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(assembly.GetName().Name, LOCALIZATION_ASSEMBLY, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var type = assembly.GetType(LOCALIZATION_TYPE, false);
                    if (type != null)
                    {
                        Volatile.Write(ref _managerType, type);
                        return type;
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"查找宿主语言服务类型失败: {ex.Message}");
            }

            return null;
        }

        /// <summary>取得宿主已配置的语言列表（含界面当前语言作为兜底）</summary>
        private static List<string> GetConfiguredLanguages(Type managerType)
        {
            var languages = new List<string>();

            try
            {
                // 宿主通过 GetLanguageTypes 委托字段提供语言列表
                var field = managerType.GetField("GetLanguageTypes",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);

                if (field?.GetValue(field.IsStatic ? null : GetManagerInstance(managerType)) is Delegate provider
                    && provider.DynamicInvoke() is IEnumerable items)
                {
                    foreach (var item in items)
                    {
                        var name = item as string ?? GetNameProperty(item);
                        if (!string.IsNullOrWhiteSpace(name) && !languages.Contains(name))
                            languages.Add(name.Trim());
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"读取宿主语言列表失败: {ex.Message}");
            }

            if (languages.Count == 0)
            {
                try
                {
                    string current = LocalizationManager.CurrentLanguage;
                    if (!string.IsNullOrWhiteSpace(current))
                        languages.Add(current.Trim());
                }
                catch (Exception ex)
                {
                    LogHelper.Debug($"读取当前语言失败: {ex.Message}");
                }
            }

            return languages;
        }

        /// <summary>取得宿主语言服务实例（静态类型返回 null 即可）</summary>
        private static object GetManagerInstance(Type managerType)
        {
            try
            {
                var property = managerType.GetProperty("Instance",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

                return property?.GetValue(null);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>取语言对象的名称（兼容以对象形式返回语言列表的宿主实现）</summary>
        private static string GetNameProperty(object item)
        {
            if (item == null)
                return null;

            try
            {
                var type = item.GetType();
                var property = type.GetProperty("Name", BindingFlags.Public | BindingFlags.Instance)
                               ?? type.GetProperty("Language", BindingFlags.Public | BindingFlags.Instance);
                if (property != null)
                    return property.GetValue(item) as string;

                var field = type.GetField("Name", BindingFlags.Public | BindingFlags.Instance)
                            ?? type.GetField("Language", BindingFlags.Public | BindingFlags.Instance);
                return field?.GetValue(item) as string;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>调用宿主的 GetLanguageDict(string) 取得指定语言的字典</summary>
        private static IDictionary InvokeGetLanguageDict(Type managerType, string language)
        {
            try
            {
                var method = managerType.GetMethod("GetLanguageDict",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance,
                    null,
                    new[] { typeof(string) },
                    null);

                if (method == null)
                    return null;

                object target = method.IsStatic ? null : GetManagerInstance(managerType);
                return method.Invoke(target, new object[] { language }) as IDictionary;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"读取语言字典失败: {language}, {ex.Message}");
                return null;
            }
        }

        #endregion

        private static readonly Regex StationSegmentPattern = new(@"\[[^\]]*\]", RegexOptions.Compiled);

        /// <summary>
        /// 去掉任务名中的工位段（[xxx工位]），避免工位名称里的关键字干扰流程类型判断。
        /// 例如 "[检测工位A]开始流程" 去掉工位段后为 "开始流程"。
        /// </summary>
        public static string StripStationSegments(string source)
        {
            if (string.IsNullOrEmpty(source))
                return string.Empty;

            return StationSegmentPattern.Replace(source, string.Empty).Trim();
        }

        /// <summary>任务名（含工位段）是否包含指定流程关键字</summary>
        public static bool TaskNameContains(string taskTreeName, string keyword)
        {
            return ContainsKeyword(StripStationSegments(taskTreeName), keyword);
        }

        /// <summary>
        /// 文本是否包含指定关键字：命中原始名、任一语言译文或内置别名即可，忽略大小写。
        /// </summary>
        public static bool ContainsKeyword(string source, string keyword)
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(keyword))
                return false;

            foreach (var variant in GetKeywordVariants(keyword))
            {
                if (source.IndexOf(variant, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        /// <summary>去除首尾空白后是否与指定关键字（原始名、任一语言译文或内置别名）一致，忽略大小写</summary>
        public static bool IsKeyword(string source, string keyword)
        {
            if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(keyword))
                return false;

            string trimmed = source.Trim();
            foreach (var variant in GetKeywordVariants(keyword))
            {
                if (string.Equals(trimmed, variant, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 两个名称是否指向同一对象：完全相同，或任一方是另一方的语言译文/同义写法（忽略大小写）。
        /// 用于工位名、相机段、队列列名等"译名与原始名混用"场景的等价比较。
        /// </summary>
        public static bool IsEquivalent(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
                return false;

            string left = a.Trim();
            string right = b.Trim();

            if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase))
                return true;

            foreach (var variant in GetKeywordVariants(left))
            {
                if (string.Equals(variant, right, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            foreach (var variant in GetKeywordVariants(right))
            {
                if (string.Equals(variant, left, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}

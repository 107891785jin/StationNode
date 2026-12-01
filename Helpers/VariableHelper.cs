using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using System;
using System.Globalization;
using System.Linq;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 变量操作辅助类
    /// </summary>
    internal static class VariableHelper
    {

        /// <summary>
        /// 获取当前流程的工位名称
        /// </summary>
        /// <param name="elementNode">当前节点</param>
        /// <returns>工位名称，失败返回null</returns>
        public static string GetCurrentStationName(AElementNode elementNode)
        {
            var taskTree = SdkServices.WorkflowDesigner.GetTaskTree(elementNode);
            if (taskTree == null)
                return null;

            BoTree<AElementNode> taskTreeDynamic = taskTree;
            string taskTreeName = taskTreeDynamic.Data.Name;

            return LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();
        }

        /// <summary>
        /// 根据工位名称和关键字查找全局变量。
        /// 工位名按名称等价类比较（工位1 / Station1 / สถานี1 视为同一工位），
        /// 关键字对全部语言写法成立，避免设计态语言与运行期语言不一致导致查找为空。
        /// </summary>
        /// <param name="stationName">工位名称</param>
        /// <param name="keyword">变量名关键字（如"虚拟码"、"流程状态"）</param>
        /// <returns>变量定义数组</returns>
        public static VariableDefine[] FindGlobalVariables(string stationName, string keyword)
        {
            if (string.IsNullOrWhiteSpace(stationName) || string.IsNullOrWhiteSpace(keyword))
                return Array.Empty<VariableDefine>();

            var allGlobalVars = SdkServices.GlobalVariableManager.GlobalVariableDefines;
            if (allGlobalVars == null)
                return Array.Empty<VariableDefine>();

            return allGlobalVars.Where(item =>
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Name))
                    return false;

                // 检查是否是当前工位的变量（名称等价比较，容忍中括号与语言差异）
                var stationSegments = LogElementNodeHelper.GetStationSegments(item.Name);
                if (!stationSegments.Any(s => NameNormalizer.AreEquivalent(s, stationName)))
                    return false;

                // 检查是否包含关键字（任意语言写法）
                return FlowNameMatcher.ContainsKeyword(item.Name, keyword);
            }).ToArray();
        }

        /// <summary>
        /// 设置全局变量的运行时值
        /// </summary>
        /// <param name="variableId">变量ID</param>
        /// <param name="value">值</param>
        /// <param name="variableType">变量类型</param>
        public static void SetGlobalVariableValue(string variableId, object value, EnumVariableType variableType)
        {
            switch (variableType)
            {
                case EnumVariableType.Text:
                    SdkServices.VariableScope.AssignVariable(variableId, new SwTextVariableValue(value?.ToString() ?? ""));
                    break;
                case EnumVariableType.Number:
                    if (value is double d)
                        SdkServices.VariableScope.AssignVariable(variableId, new SwNumberVariableValue(d));
                    else if (value is int i)
                        SdkServices.VariableScope.AssignVariable(variableId, new SwNumberVariableValue(i));
                    else if (double.TryParse(value?.ToString(), out double parsed))
                        SdkServices.VariableScope.AssignVariable(variableId, new SwNumberVariableValue(parsed));
                    break;
                case EnumVariableType.Boolean:
                    if (value is bool b)
                        SdkServices.VariableScope.AssignVariable(variableId, new SwBooleanVariableValue(b));
                    else if (bool.TryParse(value?.ToString(), out bool parsed))
                        SdkServices.VariableScope.AssignVariable(variableId, new SwBooleanVariableValue(parsed));
                    break;
                default:
                    throw new NotSupportedException($"不支持的变量类型: {variableType}");
            }
        }

        /// <summary>
        /// 从变量名中提取数字后缀。
        /// 前缀关键字对全部语言写法成立（虚拟码 / VirtualCode / รหัสเสมือน）；
        /// 前缀为空时直接取名称末尾数字（原实现使用 LastIndexOf("") 恒返回长度，导致空前缀永远取不到编号）。
        /// </summary>
        /// <param name="variableName">变量名，如 [工位1]虚拟码2</param>
        /// <param name="prefix">前缀关键字（如"虚拟码"）；为空表示不限定前缀</param>
        /// <returns>数字后缀，失败返回0</returns>
        public static int ExtractNumberSuffix(string variableName, string prefix)
        {
            if (string.IsNullOrWhiteSpace(variableName))
                return 0;

            try
            {
                string remainder = variableName;

                if (!string.IsNullOrWhiteSpace(prefix))
                {
                    // 取所有关键字写法中“最靠后结束”的命中位置，兼容多语言与重复出现
                    int bestEnd = -1;
                    foreach (var variant in FlowNameMatcher.GetKeywordVariants(prefix))
                    {
                        if (string.IsNullOrEmpty(variant))
                            continue;

                        int index = variableName.LastIndexOf(variant, StringComparison.OrdinalIgnoreCase);
                        if (index < 0)
                            continue;

                        int end = index + variant.Length;
                        if (end > bestEnd)
                            bestEnd = end;
                    }

                    if (bestEnd < 0)
                        return 0;

                    remainder = variableName.Substring(bestEnd);
                }

                // 取末尾连续数字
                int numberStart = remainder.Length;
                while (numberStart > 0 && (char.IsDigit(remainder[numberStart - 1]) || remainder[numberStart - 1] == ' '))
                    numberStart--;

                if (numberStart >= remainder.Length)
                    return 0;

                string numberPart = remainder.Substring(numberStart).Trim();
                if (int.TryParse(numberPart, out int result))
                    return result;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"提取数字后缀失败: 变量名={variableName}, 前缀={prefix}, {ex.Message}");
            }
            return 0;
        }

        /// <summary>
        /// 解析文本类型变量的值，按"全局变量 → 系统变量 → 节点输出变量"三级顺序查找
        /// </summary>
        /// <param name="key">变量键（全局变量ID/系统变量ID/节点输出变量ID）</param>
        /// <param name="cancellation">取消令牌源，用于节点输出变量读取超时控制</param>
        /// <param name="logContext">日志上下文描述，用于失败时记录警告日志</param>
        /// <returns>变量值字符串；未找到或失败时返回空字符串</returns>
        public static string ResolveTextVariableValue(string key, CancellationTokenSource cancellation, string logContext)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;

            try
            {
                // 1. 尝试全局变量
                var globalVb = SdkServices.GlobalVariableManager.Get(key);
                if (globalVb != null)
                {
                    var value = SdkServices.VariableScope.WaitVariable(globalVb).ToString();
                    return value ?? string.Empty;
                }

                // 2. 尝试系统变量
                var systemVb = SdkServices.SystemVariableManager.GetVariableDefineById(key);
                if (systemVb != null)
                {
                    var value = SdkServices.VariableScope.WaitVariable(systemVb).ToString();
                    return value ?? string.Empty;
                }

                // 3. 尝试节点输出变量
                var elementNode = SdkServices.WorkflowDesigner.GetVariableElementNode(key);
                if (elementNode != null)
                {
                    var outputs = elementNode.GetOutputs();
                    var targetOutput = outputs?.FirstOrDefault(o => o.Id == key);
                    if (targetOutput != null)
                    {
                        var textValue = (SdkServices.VariableScope.WaitVariable(cancellation, targetOutput, 1) as SwTextVariableValue)?.Result;
                        return textValue ?? string.Empty;
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"{logContext}: Key={key}, {ex.Message}");
            }

            return string.Empty;
        }

        /// <summary>
        /// 规范化信号地址文本。
        /// 当地址变量为数字类型(SwNumber)时，自动将其转换为文本并去除多余尾零（如 1.000000 → 1），
        /// 以适配 DM1000 等需要文本地址的读写场景。
        /// </summary>
        /// <param name="variable">地址变量定义（用于判断类型）</param>
        /// <param name="rawValue">WaitVariable 读取到的原始值</param>
        /// <returns>规范化后的文本地址</returns>
        public static string NormalizeAddressText(VariableDefine variable, object rawValue)
        {
            if (rawValue == null)
                return string.Empty;

            var text = rawValue?.ToString() ?? string.Empty;
            if (variable != null && variable.VariableType == EnumVariableType.Number)
            {
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                    return number.ToString("0.############", CultureInfo.InvariantCulture);
            }

            return text;
        }
    }
}

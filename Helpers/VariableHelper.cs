using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.SDK;
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using Samsun.SGamma.StationNode.Compatibility;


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
        /// <remarks>返回值已归一化为持久化原始名，可直接用于拼装变量名、队列组名等配置键。</remarks>
        /// <param name="elementNode">当前节点</param>
        /// <returns>工位名称，失败返回null</returns>
        public static string GetCurrentStationName(AElementNode elementNode)
        {
            var taskTree = SdkServices.WorkflowDesigner.GetTaskTree(elementNode);
            if (taskTree == null)
                return null;

            BoTree<AElementNode> taskTreeDynamic = taskTree;
            string taskTreeName = taskTreeDynamic.Data.Name;

            return LogElementNodeHelper.GetStationName(taskTreeName);
        }

        /// <summary>
        /// 根据工位名称和关键字查找全局变量
        /// </summary>
        /// <remarks>
        /// 工位名按多语言等价比较（译文与原始名互通），关键字按多语言变体匹配，
        /// 使英文/泰语界面下录入的变量名（如 [Station1]Virtual Code1）仍能被正确命中。
        /// </remarks>
        /// <param name="stationName">工位名称</param>
        /// <param name="keyword">变量名关键字（如"虚拟码"、"状态"）</param>
        /// <returns>变量定义数组</returns>
        public static VariableDefine[] FindGlobalVariables(string stationName, string keyword)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return Array.Empty<VariableDefine>();

            var allGlobalVars = SdkServices.GlobalVariableManager.GlobalVariableDefines;

            return allGlobalVars.Where(item =>
            {
                if (string.IsNullOrWhiteSpace(item.Name))
                    return false;

                // 检查是否是当前工位的变量
                var stationSegments = LogElementNodeHelper.GetStationSegments(item.Name);
                if (!stationSegments.Any(s => NameNormalizer.AreEquivalent(s, stationName)))
                    return false;

                // 检查是否包含关键字（工位段已排除在变量名之外，此处仅比对剩余部分即可）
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
        /// 读取指定变量的运行时数值（用于 MQ 卡控等按值轮询场景）。
        /// 读取失败或无法转换为数值时返回 double.NaN（调用方应视为"未取到值"继续轮询）。
        /// </summary>
        /// <param name="variableId">变量ID</param>
        /// <returns>变量数值；失败返回 double.NaN</returns>
        public static double GetVariableNumberValue(string variableId)
        {
            try
            {
                var val = SdkServices.VariableScope.WaitVariable(new CancellationTokenSource(), variableId, 50);
                if (val != null && double.TryParse(val.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double parsed))
                    return parsed;
                return double.NaN;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"读取变量数值失败: {variableId}, {ex.Message}");
                return double.NaN;
            }
        }

        /// <summary>
        /// 从变量名中提取数字后缀
        /// </summary>
        /// <remarks>
        /// 前缀按多语言变体匹配（虚拟码 / Virtual Code / ...），取最后一次命中的位置；
        /// 前缀为空时按"名称末尾数字"提取（用于 &lt;相机1&gt; → 检测1 之类的列名匹配）。
        /// </remarks>
        /// <param name="variableName">变量名</param>
        /// <param name="prefix">前缀（如"虚拟码"）</param>
        /// <returns>数字后缀，失败返回0</returns>
        public static int ExtractNumberSuffix(string variableName, string prefix)
        {
            if (string.IsNullOrWhiteSpace(variableName))
                return 0;

            try
            {
                if (string.IsNullOrWhiteSpace(prefix))
                    return NameNormalizer.ExtractTrailingNumber(variableName);

                int index = -1;
                int matchedLength = 0;

                foreach (var variant in FlowNameMatcher.GetKeywordVariants(prefix))
                {
                    if (string.IsNullOrWhiteSpace(variant))
                        continue;

                    int variantIndex = variableName.LastIndexOf(variant.Trim(), StringComparison.OrdinalIgnoreCase);
                    if (variantIndex > index || (variantIndex == index && variant.Trim().Length > matchedLength))
                    {
                        index = variantIndex;
                        matchedLength = variant.Trim().Length;
                    }
                }

                if (index < 0)
                    return 0;

                string numberPart = variableName.Substring(index + matchedLength).Trim();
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

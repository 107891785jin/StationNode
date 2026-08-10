using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using System;
using System.Linq;

namespace Samsun.SGamma.FlowTools.LogElementNode.Helpers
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
            var workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            var taskTree = workflowDesigner.GetTaskTree(elementNode);
            if (taskTree == null)
                return null;

            BoTree<AElementNode> taskTreeDynamic = taskTree;
            string taskTreeName = taskTreeDynamic.Data.Name;

            return LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();
        }

        /// <summary>
        /// 根据工位名称和关键字查找全局变量
        /// </summary>
        /// <param name="stationName">工位名称</param>
        /// <param name="keyword">变量名关键字（如"虚拟码"、"状态"）</param>
        /// <returns>变量定义数组</returns>
        public static VariableDefine[] FindGlobalVariables(string stationName, string keyword)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return Array.Empty<VariableDefine>();

            var globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
            var allGlobalVars = globalVariableManager.GlobalVariableDefines;

            return allGlobalVars.Where(item =>
            {
                if (string.IsNullOrWhiteSpace(item.Name))
                    return false;

                // 检查是否是当前工位的变量
                var stationSegments = LogElementNodeHelper.GetStationSegments(item.Name);
                if (!stationSegments.Any(s => s.Trim() == stationName.Trim()))
                    return false;

                // 检查是否包含关键字
                return item.Name.Contains(keyword);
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
            var variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();

            switch (variableType)
            {
                case EnumVariableType.Text:
                    variableScope.AssignVariable(variableId, new SwTextVariableValue(value?.ToString() ?? ""));
                    break;
                case EnumVariableType.Number:
                    if (value is double d)
                        variableScope.AssignVariable(variableId, new SwNumberVariableValue(d));
                    else if (value is int i)
                        variableScope.AssignVariable(variableId, new SwNumberVariableValue(i));
                    else if (double.TryParse(value?.ToString(), out double parsed))
                        variableScope.AssignVariable(variableId, new SwNumberVariableValue(parsed));
                    break;
                case EnumVariableType.Boolean:
                    if (value is bool b)
                        variableScope.AssignVariable(variableId, new SwBooleanVariableValue(b));
                    else if (bool.TryParse(value?.ToString(), out bool parsed))
                        variableScope.AssignVariable(variableId, new SwBooleanVariableValue(parsed));
                    break;
                default:
                    throw new NotSupportedException($"不支持的变量类型: {variableType}");
            }
        }

        /// <summary>
        /// 从变量名中提取数字后缀
        /// </summary>
        /// <param name="variableName">变量名</param>
        /// <param name="prefix">前缀（如"虚拟码"）</param>
        /// <returns>数字后缀，失败返回0</returns>
        public static int ExtractNumberSuffix(string variableName, string prefix)
        {
            try
            {
                int index = variableName.LastIndexOf(prefix);
                if (index < 0)
                    return 0;

                string numberPart = variableName.Substring(index + prefix.Length);
                if (int.TryParse(numberPart, out int result))
                    return result;
            }
            catch
            {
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
                IVariableScope variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();

                // 1. 尝试全局变量
                var globalVbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var globalVb = globalVbManager.Get(key);
                if (globalVb != null)
                {
                    var value = variableScope.WaitVariable(globalVb).ToString();
                    return value ?? string.Empty;
                }

                // 2. 尝试系统变量
                var systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
                var systemVb = systemVbManager.GetVariableDefineById(key);
                if (systemVb != null)
                {
                    var value = variableScope.WaitVariable(systemVb).ToString();
                    return value ?? string.Empty;
                }

                // 3. 尝试节点输出变量
                var designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var elementNode = designer.GetVariableElementNode(key);
                if (elementNode != null)
                {
                    var outputs = elementNode.GetOutputs();
                    var targetOutput = outputs?.FirstOrDefault(o => o.Id == key);
                    if (targetOutput != null)
                    {
                        var textValue = (variableScope.WaitVariable(cancellation, targetOutput, 1) as SwTextVariableValue)?.Result;
                        return textValue ?? string.Empty;
                    }
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"{logContext}: Key={key}, {ex.Message}");
            }

            return string.Empty;
        }
    }
}

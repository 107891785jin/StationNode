using Samsun.SGamma.Common.UI.Helpers;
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

            dynamic taskTreeDynamic = taskTree;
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
    }
}

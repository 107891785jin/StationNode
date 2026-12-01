using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.ResetVirtualCode
{
    /// <summary>
    /// 重置虚拟码节点执行逻辑
    /// 重置规则：虚拟码1=-1，虚拟码2=-2，虚拟码3=-3...
    /// 虚拟码是 Text 类型，格式为 "-序号"
    /// </summary>
    internal class ResetVirtualCodeNodeStatement : BaseStatement
    {
        private ResetVirtualCodeNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;

        /// <summary>
        /// 缓存的虚拟码重置项：变量Id + 重置值，构造时一次性解析，避免每次执行重复查找
        /// </summary>
        private List<(string VariableId, string ResetValue)> _cachedResetItems;

        /// <summary>
        /// 缓存的工位名（用于日志输出）
        /// </summary>
        private string _cachedStationName;

        public ResetVirtualCodeNodeStatement(ResetVirtualCodeNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树、工位名、虚拟码变量列表及对应重置值，避免每次执行都重复查找
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                BoTree<AElementNode> taskTreeDynamic = taskTree;
                string taskTreeName = taskTreeDynamic?.Data?.Name ?? string.Empty;
                _cachedStationName = LogElementNodeHelper.GetStationName(taskTreeName);

                if (string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    LogHelper.Warning("重置虚拟码节点无法获取工位名称");
                    return;
                }

                // 查找当前工位的所有虚拟码变量
                var virtualCodeVars = VariableHelper.FindGlobalVariables(_cachedStationName, FlowNameMatcher.VIRTUAL_CODE_VARIABLE);
                if (virtualCodeVars.Length == 0)
                {
                    LogHelper.Warning($"未找到工位[{_cachedStationName}]的虚拟码变量");
                    return;
                }

                // 预计算每个虚拟码的重置值
                _cachedResetItems = new List<(string, string)>();
                foreach (var varDef in virtualCodeVars)
                {
                    int virtualCodeIndex = VariableHelper.ExtractNumberSuffix(varDef.Name, FlowNameMatcher.VIRTUAL_CODE_VARIABLE);
                    if (virtualCodeIndex <= 0)
                        continue;

                    string resetValue = $"-{virtualCodeIndex}";
                    _cachedResetItems.Add((varDef.Id, resetValue));
                }

                if (_cachedResetItems.Count == 0)
                    LogHelper.Warning($"工位[{_cachedStationName}]未找到有效的虚拟码变量");
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"重置虚拟码节点解析上下文失败: {ex.Message}");
            }
        }

        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

        public override ExecutionResult Run()
        {
            try
            {
                // 1. 使用构造时缓存的工位名
                if (string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    return FailWithOutputs("无法获取任务树或工位名称".ToLanguage());
                }

                // 2. 使用构造时缓存的虚拟码重置项
                if (_cachedResetItems == null || _cachedResetItems.Count == 0)
                {
                    return FailWithOutputs($"未找到工位[{_cachedStationName}]的有效虚拟码变量".ToLanguage());
                }

                // 3. 直接重置每个虚拟码（无需重复查找）
                int resetCount = 0;
                foreach (var (variableId, resetValue) in _cachedResetItems)
                {
                    VariableHelper.SetGlobalVariableValue(variableId, resetValue, EnumVariableType.Text);
                    resetCount++;
                    LogHelper.Debug($"重置虚拟码: {resetValue}");
                }

                LogHelper.Debug($"工位[{_cachedStationName}]重置虚拟码完成，共 {resetCount} 个");

                // 输出：返回信息=索引1(成功"成功！")
                Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"重置虚拟码节点执行异常", ex);
                return FailWithOutputs($"执行异常: " + ex.Message);
            }
        }

        /// <summary>失败时统一设置 NG 状态并输出：返回信息=索引1(错误：原因！)，返回 Error</summary>
        private ExecutionResult FailWithOutputs(string reason)
        {
            SetResultNG(reason);
            Assign(1, new SwTextVariableValue($"错误：{reason}！"));
            return ExecutionResult.Error;
        }
    }
}

using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.StationNode.Features.VirtualCodeSet.Models;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using Samsun.SGamma.Language;
using System;
using System.Collections.Generic;
using System.Linq;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.VirtualCodeSet
{
    /// <summary>
    /// 虚拟码设置节点执行范围（参考信号判断节点的 Scope 模式）。
    /// 执行流程：遍历映射集合，读取节点输出值并赋值到目标变量，然后根据虚拟码状态决定后续：
    /// 虚拟码状态正常 → 不执行子节点；虚拟码状态异常 → 执行子节点。
    /// </summary>
    public class VirtualCodeSetNodeScope : StationScopeBase
    {
        private VirtualCodeSetNode AlgElementNode { get; set; }

        private IVariableScope _variableScope;

        public VirtualCodeSetNodeScope()
            : base()
        {
        }

        public VirtualCodeSetNodeScope(AElementNode elementNode) : base(elementNode)
        {
            AlgElementNode = (VirtualCodeSetNode)elementNode;
            _variableScope = SdkServices.VariableScope;
        }

        public override object Clone()
        {
            VirtualCodeSetNodeScope scope = new VirtualCodeSetNodeScope(this.ElementNode);
            scope.Id = Id;
            foreach (IStatement statement in Statements)
            {
                scope.AddStatement((IStatement)statement.Clone());
            }

            return scope;
        }

        public override EnumValidationStatus Validate()
        {
            this.ValidationScope.Define(this.OutputDefines, this.TaskId);
            return base.Validate();
        }

        /// <summary>
        /// 执行节点逻辑：将左列节点输出值赋值到右列对应的目标变量，
        /// 虚拟码状态正常时直接返回成功（不执行子节点），状态异常时执行子节点。
        /// </summary>
        public override ExecutionResult Run()
        {
            try
            {
                var viewModel = AlgElementNode.Inputs;
                if (viewModel == null)
                {
                    LogHelper.Debug("参数为空");
                    Assign(1, new SwTextVariableValue("错误：参数为空！".ToLanguage()));
                    Assign(2, new SwBooleanVariableValue(false));
                    Assign(3, new SwTextVariableValue("参数为空".ToLanguage()));
                    SetResultNG("参数为空".ToLanguage());
                    return ExecuteChildrenCore();
                }

                // 收集所有映射的变量值，用于检测重复
                var variableValues = new Dictionary<string, string>();
                var duplicateMessages = new List<string>();

                for (int i = 0; i < viewModel.Mappings.Count; ++i)
                {
                    var mapping = viewModel.Mappings[i];
                    if (string.IsNullOrWhiteSpace(mapping.NodeOutputId))
                    {
                        LogHelper.Warning($"映射[{mapping.ItemLabel}]节点输出为空，跳过");
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(mapping.VariableId))
                    {
                        LogHelper.Warning($"映射[{mapping.ItemLabel}]目标变量为空，跳过");
                        continue;
                    }

                    var value = _variableScope.WaitVariable(this.Cancellation, mapping.NodeOutputId, 1);

                    if (value == null)
                    {
                        LogHelper.Warning($"映射[{mapping.ItemLabel}]获取节点输出值失败");
                        continue;
                    }
                    var valueStr = value.ToString();

                    // 检测重复值
                    if (variableValues.ContainsValue(valueStr))
                    {
                        var duplicateKey = variableValues.FirstOrDefault(x => x.Value == valueStr).Key;
                        duplicateMessages.Add($"{duplicateKey}与{mapping.VariableName}重复");
                    }
                    else
                    {
                        variableValues[mapping.VariableName] = valueStr;
                    }

                    bool success = false;

                    if (value.GetType() == typeof(SwNumberVariableValue))
                    {
                        // 处理数字类型的逻辑
                        var str = value.ToDecimal().ToString("F0");
                        success = _variableScope.AssignVariable(mapping.VariableId, new SwTextVariableValue(str));
                    }
                    else
                    {
                        LogHelper.Info($"开始{mapping.ItemLabel}");
                        success = _variableScope.AssignVariable(mapping.VariableId, value);
                        LogHelper.Info($"完成{mapping.ItemLabel}，值：{value}");
                    }

                    if (!success)
                    {
                        LogHelper.Warning($"映射[{mapping.ItemLabel}]赋值变量[{mapping.VariableName}]失败");
                    }
                    else
                    {
                        LogHelper.Info($"映射[{mapping.ItemLabel}] {mapping.NodeOutputName} -> {mapping.VariableName} 赋值成功");
                    }
                }

                // 虚拟码状态：存在重复值视为异常（赋值失败仅记录警告，不改变状态判定）
                bool virtualCodeOk = duplicateMessages.Count == 0;
                Assign(2, new SwBooleanVariableValue(virtualCodeOk));

                if (virtualCodeOk)
                {
                    // 虚拟码状态正常，不执行子节点
                    Assign(3, new SwTextVariableValue("执行成功"));
                    Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                    SetResultOK();
                    return ExecutionResult.Success;
                }

                // 虚拟码状态异常，执行子节点
                var errorMsg = string.Join("\n", duplicateMessages);
                Assign(1, new SwTextVariableValue(errorMsg));
                Assign(3, new SwTextVariableValue(errorMsg));
                LogHelper.Warning($"虚拟码状态异常，执行子节点: {errorMsg}");
                return ExecuteChildrenCore();
            }
            catch (Exception ex)
            {
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行异常", ex);
                Assign(1, new SwTextVariableValue($"错误：执行异常：{ex.Message}！"));
                Assign(2, new SwBooleanVariableValue(false));
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                return ExecuteChildrenCore();
            }
        }
    }
}
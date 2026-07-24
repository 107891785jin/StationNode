using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 重置虚拟码节点执行逻辑
    /// 重置规则：虚拟码1=-1，虚拟码2=-2，虚拟码3=-3...
    /// 虚拟码是 Text 类型，格式为 "-序号"
    /// </summary>
    internal class ResetVirtualCodeNodeStatement : BaseStatement
    {
        private ResetVirtualCodeNode AlgElementNode { get; set; }

        public ResetVirtualCodeNodeStatement(ResetVirtualCodeNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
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
                // 1. 获取当前工位名称
                string stationName = VariableHelper.GetCurrentStationName(AlgElementNode);
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    Assign(0, new SwBooleanVariableValue(false));
                    Assign(1, new SwTextVariableValue("无法获取任务树或工位名称"));
                    return ExecutionResult.Error;
                }

                // 2. 查找当前工位的所有虚拟码变量
                var virtualCodeVars = VariableHelper.FindGlobalVariables(stationName, "虚拟码");
                if (virtualCodeVars.Length == 0)
                {
                    Assign(0, new SwBooleanVariableValue(false));
                    Assign(1, new SwTextVariableValue($"未找到工位[{stationName}]的虚拟码变量"));
                    return ExecutionResult.Error;
                }

                // 3. 重置每个虚拟码
                int resetCount = 0;
                foreach (var varDef in virtualCodeVars)
                {
                    // 提取虚拟码序号
                    int virtualCodeIndex = VariableHelper.ExtractNumberSuffix(varDef.Name, "虚拟码");
                    if (virtualCodeIndex <= 0)
                        continue;

                    // 虚拟码是 Text 类型，值为 "-序号"
                    string resetValue = $"-{virtualCodeIndex}";
                    VariableHelper.SetGlobalVariableValue(varDef.Id, resetValue, varDef.VariableType);
                    
                    resetCount++;
                    LogHelper.Debug($"重置虚拟码: {varDef.Name} = {resetValue}");
                }

                if (resetCount == 0)
                {
                    Assign(0, new SwBooleanVariableValue(false));
                    Assign(1, new SwTextVariableValue($"未找到有效的虚拟码变量"));
                    return ExecutionResult.Error;
                }

                Assign(0, new SwBooleanVariableValue(true));
                Assign(1, new SwTextVariableValue($"成功重置{resetCount}个虚拟码"));
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"重置虚拟码节点执行异常", ex);
                Assign(0, new SwBooleanVariableValue(false));
                Assign(1, new SwTextVariableValue($"执行异常: {ex.Message}"));
                return ExecutionResult.Error;
            }
        }
    }
}

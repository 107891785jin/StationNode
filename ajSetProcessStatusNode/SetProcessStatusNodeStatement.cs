using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 设置流程状态节点执行逻辑（通用基类）
    /// 流程状态是 Number 类型
    /// </summary>
    internal abstract class SetProcessStatusNodeStatementBase : BaseStatement
    {
        protected SetProcessStatusNodeStatementBase(AElementNode elementNode) : base(elementNode) { }

        protected abstract double TargetStatus { get; }
        protected abstract string NodeTypeName { get; }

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
                string stationName = VariableHelper.GetCurrentStationName(ElementNode);
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    Assign(0, new SwBooleanVariableValue(false));
                    Assign(1, new SwTextVariableValue("无法获取任务树或工位名称"));
                    return ExecutionResult.Error;
                }

                // 2. 查找当前工位的状态变量
                var statusVars = VariableHelper.FindGlobalVariables(stationName, "状态");
                if (statusVars.Length == 0)
                {
                    Assign(0, new SwBooleanVariableValue(false));
                    Assign(1, new SwTextVariableValue($"未找到工位[{stationName}]的状态变量"));
                    return ExecutionResult.Error;
                }

                // 3. 设置状态值（Number 类型）
                var varDef = statusVars[0];
                VariableHelper.SetGlobalVariableValue(varDef.Id, TargetStatus, varDef.VariableType);
                
                LogHelper.Debug($"设置流程状态: {varDef.Name} = {TargetStatus}");

                Assign(0, new SwBooleanVariableValue(true));
                Assign(1, new SwTextVariableValue($"成功设置工位[{stationName}]状态为{TargetStatus}"));
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"{NodeTypeName}节点执行异常", ex);
                Assign(0, new SwBooleanVariableValue(false));
                Assign(1, new SwTextVariableValue($"执行异常: {ex.Message}"));
                return ExecutionResult.Error;
            }
        }
    }

    /// <summary>
    /// 设置流程状态为0节点执行逻辑
    /// </summary>
    internal class SetProcessStatus0NodeStatement : SetProcessStatusNodeStatementBase
    {
        public SetProcessStatus0NodeStatement(SetProcessStatus0Node elementNode) : base(elementNode)
        {
        }

        protected override double TargetStatus => 0;
        protected override string NodeTypeName => "设置流程状态为0";
    }

    /// <summary>
    /// 设置流程状态为1节点执行逻辑
    /// </summary>
    internal class SetProcessStatus1NodeStatement : SetProcessStatusNodeStatementBase
    {
        public SetProcessStatus1NodeStatement(SetProcessStatus1Node elementNode) : base(elementNode)
        {
        }

        protected override double TargetStatus => 1;
        protected override string NodeTypeName => "设置流程状态为1";
    }

    /// <summary>
    /// 设置流程状态为2节点执行逻辑
    /// </summary>
    internal class SetProcessStatus2NodeStatement : SetProcessStatusNodeStatementBase
    {
        public SetProcessStatus2NodeStatement(SetProcessStatus2Node elementNode) : base(elementNode)
        {
        }

        protected override double TargetStatus => 2;
        protected override string NodeTypeName => "设置流程状态为2";
    }
}

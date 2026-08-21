using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 设置全局变量节点执行
    /// </summary>
    internal class VirtualCodeSetNodeStatement : BaseStatement
    {
        /// <summary>
        /// 当前节点对象
        /// </summary>
        private VirtualCodeSetNode AlgElementNode { get; set; }

        private IVariableScope _variableScope;

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="elementNode"> 当前节点对象 </param>
        public VirtualCodeSetNodeStatement(VirtualCodeSetNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
        }

        /// <summary>
        /// 验证输出定义
        /// </summary>
        /// <returns> 验证结果 </returns>
        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

        /// <summary>
        /// 执行节点逻辑：将左列节点输出值赋值到右列对应的目标变量
        /// </summary>
        /// <returns> 执行结果 </returns>
        public override ExecutionResult Run()
        {
            var executionResult = ExecuteCore();

            try
            {
                if (executionResult.IsSuccess())
                {
                    SetResultOK();
                }
                else
                {
                    SetResultNG();
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                return ExecutionResult.Error;
            }

            return executionResult;
        }

        /// <summary>
        /// 执行核心逻辑：遍历映射集合，读取节点输出值并赋值到目标变量
        /// </summary>
        /// <returns> 执行结果 </returns>
        internal ExecutionResult ExecuteCore()
        {
            try
            {
                var viewModel = AlgElementNode.Inputs;
                if (viewModel == null)
                {
                    LogHelper.Debug("参数为空");
                    Assign(2, new SwBooleanVariableValue(false));
                    Assign(3, new SwTextVariableValue("参数为空"));
                    SetResultNG("参数为空".ToLanguage());
                    return ExecutionResult.Error;
                }

                // 收集所有映射的变量值，用于检测重复
                var variableValues = new Dictionary<string, string>();
                var duplicateMessages = new List<string>();

                for(int i = 0;i< viewModel.Mappings.Count;++i  )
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

                    var value = _variableScope.WaitVariable(Cancellation, InputDefines[i].RefId, 1);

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
                        duplicateMessages.Add($"虚拟码{duplicateKey}与虚拟码{mapping.VariableName}重复");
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

                // 设置输出
                if (duplicateMessages.Count > 0)
                {
                    var errorMsg = string.Join("; ", duplicateMessages);
                    LogHelper.Warning($"检测到重复值: {errorMsg}");
                    Assign(1, new SwBooleanVariableValue(false));
                    Assign(2, new SwTextVariableValue(errorMsg));
                }
                else
                {
                    Assign(1, new SwBooleanVariableValue(true));
                    Assign(2, new SwTextVariableValue("执行成功"));
                }

                return ExecutionResult.Success;
            }
            catch (System.Exception ex)
            {
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行异常", ex);
                Assign(1, new SwBooleanVariableValue(false));
                Assign(2, new SwTextVariableValue($"执行异常: {ex.Message}"));
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                return ExecutionResult.Error;
            }
        }
    }
}

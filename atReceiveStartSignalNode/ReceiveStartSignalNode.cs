using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.ViewModels;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 判断开始信号节点定义
    /// 在开始流程中循环读取开始信号地址的 PLC 寄存器值，匹配值固定为 1（ushort 类型）。
    /// 匹配成功执行子节点，非开始流程直接执行子节点
    /// </summary>
    public class ReceiveStartSignalNode : AElementNode, IScopeElement
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "ReceiveStartSignalNode";

        /// <summary>输入参数</summary>
        public WinReceiveStartSignalNodeVM Inputs { get; set; }

        public ReceiveStartSignalNode()
        {
            this.NodeType = StrNodeType;
            this.DefaultName = "判断开始信号".ToLanguage();
            this.Name = "判断开始信号".ToLanguage();
            this.CanHasChildren = true;
            this.Inputs = new WinReceiveStartSignalNodeVM();

            this.OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("判断值".ToLanguage(), EnumVariableType.Boolean)
            };
        }
    }
}

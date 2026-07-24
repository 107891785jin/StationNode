using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 重置虚拟码节点定义
    /// </summary>
    public class ResetVirtualCodeNode : AElementNode
    {
        public const string StrNodeType = "ResetVirtualCodeNode";

        /// <summary>输入参数</summary>
        public WinResetVirtualCodeNodeVM Inputs { get; set; }

        public ResetVirtualCodeNode()
        {
            DefaultName = "重置虚拟码".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinResetVirtualCodeNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean),
                new VariableDefine("输出文本", EnumVariableType.Text)
            };
        }
    }
}

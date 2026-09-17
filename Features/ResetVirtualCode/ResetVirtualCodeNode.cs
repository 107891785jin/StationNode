using Samsun.SGamma.StationNode.Features.ResetVirtualCode.Presentation;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.ResetVirtualCode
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
            DefaultName = NodeNames.VirtualCodeReset.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinResetVirtualCodeNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

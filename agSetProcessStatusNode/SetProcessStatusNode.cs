using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 设置流程状态节点（统一）：根据所处流程类型与次序自动确定目标状态值。
    /// 开始流程：设置为 1
    /// 结束流程：第 1 个设置为 2，后续设置为 0
    /// 其他流程：设置为 0
    /// </summary>
    public class SetProcessStatusNode : AElementNode
    {
        public const string StrNodeType = "SetProcessStatusNode";

        /// <summary>输入参数</summary>
        public WinSetProcessStatusNodeVM Inputs { get; set; }

        public SetProcessStatusNode()
        {
            DefaultName = "流程状态设置节点".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSetProcessStatusNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean)
            };
        }
    }
}

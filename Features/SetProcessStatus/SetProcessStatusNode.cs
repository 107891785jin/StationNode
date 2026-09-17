using Samsun.SGamma.StationNode.Features.SetProcessStatus.Presentation;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.SetProcessStatus
{
    /// <summary>
    /// 设置流程状态节点（统一）：根据所处流程类型与次序自动确定目标状态值。
    /// 开始流程：设置为 1
    /// 结束流程：第 1 个设置为 2，后续设置为 0
    /// 其他流程：设置为 0
    /// </summary>
    public class SetProcessStatusNode : AElementNode, IScopeElement
    {
        public const string StrNodeType = "SetProcessStatusNode";

        /// <summary>输入参数</summary>
        public WinSetProcessStatusNodeVM Inputs { get; set; }

        public SetProcessStatusNode()
        {
            DefaultName = NodeNames.StatusSet.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            this.CanHasChildren = true;
            Inputs = new WinSetProcessStatusNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

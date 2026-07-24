using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 设置流程状态为2节点定义
    /// </summary>
    public class SetProcessStatus2Node : AElementNode
    {
        public const string StrNodeType = "SetProcessStatus2Node";

        /// <summary>输入参数</summary>
        public WinSetProcessStatusNodeVM Inputs { get; set; }

        public SetProcessStatus2Node()
        {
            DefaultName = "设置流程状态为2".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSetProcessStatusNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean),
                new VariableDefine("输出文本", EnumVariableType.Text)
            };
        }
    }
}

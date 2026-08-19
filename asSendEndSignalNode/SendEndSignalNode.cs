using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 发送结束信号节点：自动识别结束流程，向对应工位的结束信号地址发送固定值。
    /// 发送值按节点次序自动确定：第1个=3，第2个=4，第3个=2。
    /// </summary>
    public class SendEndSignalNode : AElementNode
    {
        public const string StrNodeType = "SendEndSignalNode";

        /// <summary>输入参数</summary>
        public WinSendEndSignalNodeVM Inputs { get; set; }

        public SendEndSignalNode()
        {
            DefaultName = "发送结束信号节点".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSendEndSignalNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态".ToLanguage(), EnumVariableType.Boolean)
            };
        }
    }
}

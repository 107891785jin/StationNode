using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.Signals.SendBin.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.Signals.SendBin
{
    /// <summary>
    /// 发送分档信号节点（普通节点）：
    /// 调用获取分档结果算法，自动识别对应工位的分档信号地址，
    /// 按顺序发送分档结果到 PLC 寄存器（ushort 类型），最后输出文本类型的分档结果。
    /// </summary>
    public class SendBinSignalNode : AElementNode
    {
        public const string StrNodeType = "SendBinSignalNode";

        /// <summary>输入参数</summary>
        public WinSendBinSignalNodeVM Inputs { get; set; }

        public SendBinSignalNode()
        {
            DefaultName = NodeNames.SendBinSignal.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSendBinSignalNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("分档结果".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

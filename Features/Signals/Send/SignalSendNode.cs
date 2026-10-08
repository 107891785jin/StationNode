using Samsun.SGamma.StationNode.Features.Signals.Send.Presentation;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.Signals.Send
{
    /// <summary>
    /// 信号发送节点（合并发送开始/结束信号）定义。
    /// 自动识别流程类型：开始流程发送到开始信号地址，结束流程发送到结束信号地址。
    /// 发送值按流程类型与节点次序自动确定：开始流程 3/4/5/6/2，结束流程 3/4/2
    /// </summary>
    public class SignalSendNode : AElementNode
    {
        public const string StrNodeType = "SignalSendNode";

        /// <summary>输入参数</summary>
        public WinSignalSendNodeVM Inputs { get; set; }

        public SignalSendNode()
        {
            DefaultName = NodeNames.SignalSend.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSignalSendNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("消息".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}
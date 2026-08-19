using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.ViewModels;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 发送完成信号节点（普通节点）：
    /// 自动识别对应工位的完成信号地址，向 PLC 寄存器写入固定值 1（ushort 类型）。
    /// </summary>
    public class SendCompleteSignalNode : AElementNode
    {
        public const string StrNodeType = "SendCompleteSignalNode";

        /// <summary>输入参数</summary>
        public WinSendCompleteSignalNodeVM Inputs { get; set; }

        public SendCompleteSignalNode()
        {
            DefaultName = "发送完成信号节点".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSendCompleteSignalNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态".ToLanguage(), EnumVariableType.Boolean)
            };
        }
    }
}

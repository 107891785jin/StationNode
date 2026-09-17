using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.SendBinRequest.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.SendBinRequest
{
    /// <summary>
    /// 分档请求节点（普通节点）：
    /// 1) 轮询"标志位"地址，读取值 &gt; 0 表示有分档请求，否则按"间隔"延时后重读（参考信号判断节点）；
    /// 2) 有请求后按指定类型从"虚拟码"首地址连续读取 n 个产品的虚拟码；
    /// 3) 向"分档"首地址连续写入 n 个产品的分档信号（当前暂全写 1，分档信号读取逻辑后续补充）。
    /// </summary>
    public class SendBinRequestNode : AElementNode
    {
        public const string StrNodeType = "SendBinRequestNode";

        /// <summary>输入参数</summary>
        public WinSendBinRequestNodeVM Inputs { get; set; }

        public SendBinRequestNode()
        {
            DefaultName = NodeNames.SendBinRequest.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSendBinRequestNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("虚拟码".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("分档结果".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}
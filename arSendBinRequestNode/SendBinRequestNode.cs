using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.ViewModels;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 分档请求节点（普通节点）：
    /// 1) 运控写入虚拟码并置标志位1；节点轮询"标志位"地址，读取值 == 1 表示有分档请求，否则按"间隔"延时后重读；
    /// 2) 有请求后在"读取超时"窗口内按指定类型和地址间隔读取 n 个产品的虚拟码（间隔=0 连续，间隔&gt;0 按预留地址逐条读取），并以虚拟码为 key 获取分档结果；
    /// 3) 取全后向"分档"首地址连续写入 n 个产品的分档值并写标志位2；
    ///    超时未取全则缺失项按可配置的 NG 分档值写入并写标志位3，标志位重置及停机报警由运控处理。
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
                new VariableDefine("执行状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("虚拟码".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("分档结果".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}
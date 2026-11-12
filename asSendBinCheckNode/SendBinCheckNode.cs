using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.ViewModels;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 分档校验节点（普通节点）：
    /// 1) 运控写入虚拟码与排料结果并置标志位1；节点轮询"标志位"地址，读取值 == 1 表示有校验请求，否则按"间隔"延时后重读；
    /// 2) 有请求后在"校验超时"窗口内读取 n 个虚拟码与 n 个排料结果，并以虚拟码为 key 获取分档结果；
    /// 3) 规定时间内访问正常时逐产品比对排料结果与分档结果：全部相等写标志位2，存在不一致写标志位3；
    ///    规定时间内访问异常写标志位3；标志位重置与停机报警由运控处理。
    /// </summary>
    public class SendBinCheckNode : AElementNode
    {
        public const string StrNodeType = "SendBinCheckNode";

        /// <summary>输入参数</summary>
        public WinSendBinCheckNodeVM Inputs { get; set; }

        public SendBinCheckNode()
        {
            DefaultName = NodeNames.SendBinCheck.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSendBinCheckNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("校验结果".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("消息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("虚拟码".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("排料结果".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("分档结果".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

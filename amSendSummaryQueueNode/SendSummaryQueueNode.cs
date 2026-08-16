using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.ViewModels;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 发送汇总队列节点定义
    /// 在检测流程中发送检测完成信号到对应工位的汇总队列
    /// </summary>
    public class SendSummaryQueueNode : AElementNode
    {
        public const string StrNodeType = "SendSummaryQueueNode";
        public WinSendSummaryQueueNodeVM Inputs { get; set; }

        public SendSummaryQueueNode()
        {
            DefaultName = "发送汇总队列".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSendSummaryQueueNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean),
                new VariableDefine("输出文本", EnumVariableType.Text)
            };

            InputDefines = new VariableDefine[]
            {
                new VariableDefine("发送值", EnumVariableType.Text)
            };
        }

        public override List<string> GetRelateElementIds()
        {
            return new List<string>();
        }
    }
}

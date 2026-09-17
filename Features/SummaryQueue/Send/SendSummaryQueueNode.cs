using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.SummaryQueue.Send.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.SummaryQueue.Send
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
            DefaultName = NodeNames.SendSummaryQueue.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinSendSummaryQueueNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("输出文本".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

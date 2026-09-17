using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.SummaryQueue.Receive.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.SummaryQueue.Receive
{
    /// <summary>
    /// 接收汇总队列节点定义
    /// 在结束流程中等待所有检测流程完成（阻塞接收所有检测队列的完成信号）
    /// </summary>
    public class ReceiveSummaryQueueNode : AElementNode
    {
        public const string StrNodeType = "ReceiveSummaryQueueNode";
        public WinReceiveSummaryQueueNodeVM Inputs { get; set; }

        public ReceiveSummaryQueueNode()
        {
            DefaultName = NodeNames.ReceiveSummaryQueue.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinReceiveSummaryQueueNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("输出文本".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

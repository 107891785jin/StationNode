using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.ViewModels;

namespace Samsun.SGamma.StationNode.Models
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
            DefaultName = "接收汇总队列".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinReceiveSummaryQueueNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean),
                new VariableDefine("输出文本", EnumVariableType.Text)
            };
        }

        public override List<string> GetRelateElementIds()
        {
            return new List<string>();
        }
    }
}

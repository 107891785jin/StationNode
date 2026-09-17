using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.SummaryQueue.Clear.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.SummaryQueue.Clear
{
    /// <summary>
    /// 清空汇总队列节点定义
    /// 在复位/开始流程中直接清空对应工位的汇总队列（仅清空该工位汇总队列，不涉及图像队列，图像队列下版本启用）
    /// </summary>
    public class ClearSummaryQueueNode : AElementNode
    {
        public const string StrNodeType = "ClearSummaryQueueNode";
        public WinClearSummaryQueueNodeVM Inputs { get; set; }

        public ClearSummaryQueueNode()
        {
            DefaultName = NodeNames.ClearSummaryQueue.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinClearSummaryQueueNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("输出文本".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}
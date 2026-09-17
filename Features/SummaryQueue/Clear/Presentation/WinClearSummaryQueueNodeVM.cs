using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.SummaryQueue.Clear.Presentation
{
    /// <summary>
    /// 清空汇总队列节点属性面板数据
    /// 仅需名称信息，清空逻辑从工位上下文自动解析该工位的汇总队列组
    /// </summary>
    public class WinClearSummaryQueueNodeVM : DataModelParaBase
    {
        private string _ToolName;
        public string ToolName
        {
            get => _ToolName;
            set => Set(ref _ToolName, value);
        }

        private string _Label;
        public string Label
        {
            get => _Label;
            set => Set(ref _Label, value);
        }

        public WinClearSummaryQueueNodeVM()
        {
        }

        public WinClearSummaryQueueNodeVM(WinClearSummaryQueueNodeVM vm)
        {
            if (vm == null)
                return;
            ToolName = vm.ToolName;
            Label = vm.Label;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }
    }
}
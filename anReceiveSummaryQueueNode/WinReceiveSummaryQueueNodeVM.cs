using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.ViewModels
{
    /// <summary>
    /// 接收汇总队列节点属性面板数据
    /// </summary>
    public class WinReceiveSummaryQueueNodeVM : DataModelParaBase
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

        /// <summary>等待超时时间（毫秒），-1表示无限等待</summary>
        private int _TimeoutMs = -1;
        public int TimeoutMs
        {
            get => _TimeoutMs;
            set => Set(ref _TimeoutMs, value);
        }

        /// <summary>轮询间隔（毫秒），检查队列是否有数据的间隔</summary>
        private int _PollIntervalMs = 100;
        public int PollIntervalMs
        {
            get => _PollIntervalMs;
            set => Set(ref _PollIntervalMs, value);
        }

        public WinReceiveSummaryQueueNodeVM()
        {
        }

        public WinReceiveSummaryQueueNodeVM(WinReceiveSummaryQueueNodeVM vm)
        {
            if (vm == null)
                return;
            ToolName = vm.ToolName;
            Label = vm.Label;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            TimeoutMs = vm.TimeoutMs;
            PollIntervalMs = vm.PollIntervalMs;
        }
    }
}

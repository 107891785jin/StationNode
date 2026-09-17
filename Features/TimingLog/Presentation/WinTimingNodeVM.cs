using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.TimingLog.Presentation
{
    /// <summary>
    /// 耗时日志节点属性面板数据
    /// </summary>
    public class WinTimingNodeVM : DataModelParaBase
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

        /// <summary>流程共享：耗时打印阈值（毫秒），-1代表全打印（同一流程节点共用一套）</summary>
        private int _TimingThresholdMs = -1;
        public int TimingThresholdMs
        {
            get => _TimingThresholdMs;
            set => Set(ref _TimingThresholdMs, value);
        }

        /// <summary>流程共享：耗时统计打印间隔（次）（同一流程节点共用一套）</summary>
        private int _TimingStatisticsInterval = 100;
        public int TimingStatisticsInterval
        {
            get => _TimingStatisticsInterval;
            set => Set(ref _TimingStatisticsInterval, value);
        }

        public WinTimingNodeVM()
        {
            Label = string.Empty;
        }

        /// <summary>
        /// 拷贝构造，用于确认时生成新的输入参数
        /// </summary>
        public WinTimingNodeVM(WinTimingNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }

            ToolName = vm.ToolName;
            Label = vm.Label;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            TimingThresholdMs = vm.TimingThresholdMs;
            TimingStatisticsInterval = vm.TimingStatisticsInterval;
        }
    }
}

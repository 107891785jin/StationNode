using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.ViewModels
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

        #region 打印参数

        private bool _EnablePrint = true;
        public bool EnablePrint
        {
            get => _EnablePrint;
            set => Set(ref _EnablePrint, value);
        }

        private int _ThresholdMs = -1;
        /// <summary>大于多少ms则打印（-1代表全打印）</summary>
        public int ThresholdMs
        {
            get => _ThresholdMs;
            set => Set(ref _ThresholdMs, value);
        }

        private int _StatisticsInterval = 100;
        /// <summary>每当执行多少次，打印最小值、最大值、平均值</summary>
        public int StatisticsInterval
        {
            get => _StatisticsInterval;
            set => Set(ref _StatisticsInterval, value);
        }

        #endregion

        public WinTimingNodeVM()
        {
            Label = string.Empty;
            ThresholdMs = -1;
            StatisticsInterval = 100;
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
            EnablePrint = vm.EnablePrint;
            ThresholdMs = vm.ThresholdMs;
            StatisticsInterval = vm.StatisticsInterval;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }
    }
}

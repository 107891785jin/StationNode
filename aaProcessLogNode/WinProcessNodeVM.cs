using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    /// <summary>
    /// 流程日志节点属性面板数据
    /// </summary>
    public class WinProcessNodeVM : DataModelParaBase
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

        #region 阶段超时参数（毫秒，0=不检测）

        private int _SummaryTimeout;
        public int SummaryTimeout
        {
            get => _SummaryTimeout;
            set => Set(ref _SummaryTimeout, value);
        }

        private int _MesTimeout;
        public int MesTimeout
        {
            get => _MesTimeout;
            set => Set(ref _MesTimeout, value);
        }

        private int _GradeTimeout;
        public int GradeTimeout
        {
            get => _GradeTimeout;
            set => Set(ref _GradeTimeout, value);
        }

        private int _OutputTimeout;
        public int OutputTimeout
        {
            get => _OutputTimeout;
            set => Set(ref _OutputTimeout, value);
        }

        #endregion

        #region 触发异常监控参数

        private bool _TriggerMonitorEnabled = true;
        public bool TriggerMonitorEnabled
        {
            get => _TriggerMonitorEnabled;
            set => Set(ref _TriggerMonitorEnabled, value);
        }

        private int _TriggerMonitorTotalRounds = 5;
        public int TriggerMonitorTotalRounds
        {
            get => _TriggerMonitorTotalRounds;
            set => Set(ref _TriggerMonitorTotalRounds, value);
        }

        private int _TriggerMonitorExceptionThreshold = 3;
        public int TriggerMonitorExceptionThreshold
        {
            get => _TriggerMonitorExceptionThreshold;
            set => Set(ref _TriggerMonitorExceptionThreshold, value);
        }

        #endregion

        #region 打印参数

        private bool _EnablePrint = true;
        public bool EnablePrint
        {
            get => _EnablePrint;
            set => Set(ref _EnablePrint, value);
        }

        #endregion

        public WinProcessNodeVM()
        {

        }
        /// <summary>
        /// 拷贝构造，用于确认时生成新的输入参数
        /// </summary>
        public WinProcessNodeVM(WinProcessNodeVM vm)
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
            SummaryTimeout = vm.SummaryTimeout;
            MesTimeout = vm.MesTimeout;
            GradeTimeout = vm.GradeTimeout;
            OutputTimeout = vm.OutputTimeout;
            TriggerMonitorEnabled = vm.TriggerMonitorEnabled;
            TriggerMonitorTotalRounds = vm.TriggerMonitorTotalRounds;
            TriggerMonitorExceptionThreshold = vm.TriggerMonitorExceptionThreshold;
            EnablePrint = vm.EnablePrint;
        }
    }
}

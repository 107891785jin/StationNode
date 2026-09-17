using System.Collections.ObjectModel;
using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.Signals.SendBin.Presentation
{
    /// <summary>
    /// 发送分档信号节点视图模型
    /// </summary>
    public class WinSendBinSignalNodeVM : DataModelParaBase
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

        private string _WindowTitle;
        public string WindowTitle
        {
            get => _WindowTitle;
            set => Set(ref _WindowTitle, value);
        }

        private string _DeviceName;
        public string DeviceName
        {
            get => _DeviceName;
            set => Set(ref _DeviceName, value);
        }

        /// <summary>可选设备名称列表</summary>
        public ObservableCollection<string> DeviceList { get; set; } = new ObservableCollection<string>();

        public WinSendBinSignalNodeVM()
        {
        }

        public WinSendBinSignalNodeVM(WinSendBinSignalNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            Label = vm.Label;
            WindowTitle = vm.WindowTitle;
            DeviceName = vm.DeviceName;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }
    }
}

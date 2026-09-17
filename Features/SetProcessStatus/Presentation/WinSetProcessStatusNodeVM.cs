using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.SetProcessStatus.Presentation
{
    /// <summary>
    /// 设置流程状态节点视图模型
    /// </summary>
    public class WinSetProcessStatusNodeVM : DataModelParaBase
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

        private string _StatusDescription;
        public string StatusDescription
        {
            get => _StatusDescription;
            set => Set(ref _StatusDescription, value);
        }

        public WinSetProcessStatusNodeVM()
        {
        }

        public WinSetProcessStatusNodeVM(WinSetProcessStatusNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            Label = vm.Label;
            WindowTitle = vm.WindowTitle;
            StatusDescription = vm.StatusDescription;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }
    }
}

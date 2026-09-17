using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.ResetVirtualCode.Presentation
{
    /// <summary>
    /// 重置虚拟码节点视图模型
    /// </summary>
    public class WinResetVirtualCodeNodeVM : DataModelParaBase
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

        public WinResetVirtualCodeNodeVM()
        {
        }

        public WinResetVirtualCodeNodeVM(WinResetVirtualCodeNodeVM vm)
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
        }
    }
}

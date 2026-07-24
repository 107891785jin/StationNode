using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    public class WinWarningNodeVM : DataModelParaBase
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

        private string _Textstr;
        public string Textstr
        {
            get => _Textstr;
            set => Set(ref _Textstr, value);
        }

        private string _Textkey;
        public string Textkey
        {
            get => _Textkey;
            set => Set(ref _Textkey, value);
        }

        public IRelayCommand ClearTextContentCommand { get; }

        public WinWarningNodeVM()
        {
            ClearTextContentCommand = new RelayCommand(ClearTextContent);
        }

        public WinWarningNodeVM(WinWarningNodeVM vm)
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
            Textkey = vm.Textkey;
            Textstr = vm.Textstr;
            ClearTextContentCommand = new RelayCommand(ClearTextContent);
        }

        private void ClearTextContent()
        {
            Textkey = null;
            Textstr = null;
        }
    }
}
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

        private VariableDefine _TextContentVariable;
        public VariableDefine TextContentVariable
        {
            get => _TextContentVariable;
            set => Set(ref _TextContentVariable, value);
        }

        private string _TextContentDisplayName;
        public string TextContentDisplayName
        {
            get => _TextContentDisplayName;
            set => Set(ref _TextContentDisplayName, value);
        }

        public IRelayCommand ClearTextContentCommand { get; }

        public WinWarningNodeVM()
        {
            TextContentVariable = new VariableDefine("文本内容", EnumVariableType.Text);
            ClearTextContentCommand = new RelayCommand(ClearTextContent);
        }

        public WinWarningNodeVM(WinWarningNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            TextContentDisplayName = vm.TextContentDisplayName;
            TextContentVariable = new VariableDefine("文本内容", EnumVariableType.Text);
            if (vm.TextContentVariable != null)
            {
                TextContentVariable.RefId = vm.TextContentVariable.RefId;
            }
            ClearTextContentCommand = new RelayCommand(ClearTextContent);
        }

        private void ClearTextContent()
        {
            if (TextContentVariable != null)
            {
                TextContentVariable.RefId = null;
            }
            TextContentDisplayName = string.Empty;
        }
    }
}
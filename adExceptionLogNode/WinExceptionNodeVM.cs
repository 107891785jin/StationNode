using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    public class WinExceptionNodeVM : DataModelParaBase
    {
        private string _ToolName;
        public string ToolName
        {
            get => _ToolName;
            set => Set(ref _ToolName, value);
        }

        private VariableDefine _ExceptionInfoVariable;
        public VariableDefine ExceptionInfoVariable
        {
            get => _ExceptionInfoVariable;
            set => Set(ref _ExceptionInfoVariable, value);
        }

        private string _ExceptionInfoDisplayName;
        public string ExceptionInfoDisplayName
        {
            get => _ExceptionInfoDisplayName;
            set => Set(ref _ExceptionInfoDisplayName, value);
        }

        public IRelayCommand ClearExceptionInfoCommand { get; }

        public WinExceptionNodeVM()
        {
            ExceptionInfoVariable = new VariableDefine("异常信息", EnumVariableType.Text);
            ClearExceptionInfoCommand = new RelayCommand(ClearExceptionInfo);
        }

        public WinExceptionNodeVM(WinExceptionNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            ExceptionInfoDisplayName = vm.ExceptionInfoDisplayName;
            ExceptionInfoVariable = new VariableDefine("异常信息", EnumVariableType.Text);
            if (vm.ExceptionInfoVariable != null)
            {
                ExceptionInfoVariable.RefId = vm.ExceptionInfoVariable.RefId;
            }
            ClearExceptionInfoCommand = new RelayCommand(ClearExceptionInfo);
        }

        private void ClearExceptionInfo()
        {
            if (ExceptionInfoVariable != null)
            {
                ExceptionInfoVariable.RefId = null;
            }
            ExceptionInfoDisplayName = string.Empty;
        }
    }
}
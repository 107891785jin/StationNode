using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.ViewModels
{
    public class WinExceptionNodeVM : DataModelParaBase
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

        private string _ExceptionInfoKey;
        public string ExceptionInfoKey
        {
            get => _ExceptionInfoKey;
            set => Set(ref _ExceptionInfoKey, value);
        }

        private string _ExceptionInfoDisplayName;
        public string ExceptionInfoDisplayName
        {
            get => _ExceptionInfoDisplayName;
            set
            {
                Set(ref _ExceptionInfoDisplayName, value);
                if (string.IsNullOrEmpty(value))
                    ExceptionInfoKey = null;
            }
        }

        public WinExceptionNodeVM()
        {
        }

        public WinExceptionNodeVM(WinExceptionNodeVM vm)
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
            ExceptionInfoKey = vm.ExceptionInfoKey;
            ExceptionInfoDisplayName = vm.ExceptionInfoDisplayName;
        }
    }
}

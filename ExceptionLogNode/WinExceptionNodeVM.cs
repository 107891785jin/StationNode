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

        public IRelayCommand SelectExceptionInfoCommand { get; }
        public IRelayCommand ClearExceptionInfoCommand { get; }

        public WinExceptionNodeVM()
        {
            ExceptionInfoVariable = new VariableDefine("异常信息", EnumVariableType.Text);
            SelectExceptionInfoCommand = new RelayCommand(SelectExceptionInfo);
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
            SelectExceptionInfoCommand = new RelayCommand(SelectExceptionInfo);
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

        private void SelectExceptionInfo()
        {
            if (ExceptionInfoVariable == null)
                return;

            try
            {
                IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                designer.VariableSelector(ExceptionInfoVariable, null);

                if (ExceptionInfoVariable.RefId != null)
                {
                    ExceptionInfoDisplayName = ResolveVariableDisplayName(ExceptionInfoVariable.RefId);
                }
                else
                {
                    ExceptionInfoVariable.RefId = null;
                    ExceptionInfoDisplayName = string.Empty;
                }
            }
            catch
            {
                ExceptionInfoVariable.RefId = null;
                ExceptionInfoDisplayName = string.Empty;
            }
        }

        private string ResolveVariableDisplayName(string refId)
        {
            try
            {
                IGlobalVariableManager globalVbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var globalVb = globalVbManager.Get(refId);
                if (globalVb != null)
                    return $"全局变量.{globalVb.Name}";

                ISystemVariableManager systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
                var systemVb = systemVbManager.GetVariableDefineById(refId);
                if (systemVb != null)
                    return $"系统变量.{systemVb.Name}";

                IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var elementNode = designer.GetVariableElementNode(refId);
                if (elementNode != null)
                {
                    var vd = elementNode.OutputDefines?.FirstOrDefault(r => r.Id == refId);
                    if (vd != null)
                        return $"{elementNode.Name}.{vd.Name}";
                }
            }
            catch
            {
            }
            return "未知变量";
        }
    }
}
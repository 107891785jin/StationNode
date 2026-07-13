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

        public IRelayCommand SelectTextContentCommand { get; }
        public IRelayCommand ClearTextContentCommand { get; }

        public WinWarningNodeVM()
        {
            TextContentVariable = new VariableDefine("文本内容", EnumVariableType.Text);
            SelectTextContentCommand = new RelayCommand(SelectTextContent);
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
            SelectTextContentCommand = new RelayCommand(SelectTextContent);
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

        private void SelectTextContent()
        {
            if (TextContentVariable == null)
                return;

            try
            {
                IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                designer.VariableSelector(TextContentVariable, null);

                if (TextContentVariable.RefId != null)
                {
                    TextContentDisplayName = ResolveVariableDisplayName(TextContentVariable.RefId);
                }
                else
                {
                    TextContentVariable.RefId = null;
                    TextContentDisplayName = string.Empty;
                }
            }
            catch
            {
                TextContentVariable.RefId = null;
                TextContentDisplayName = string.Empty;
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
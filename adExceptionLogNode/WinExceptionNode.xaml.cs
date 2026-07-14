using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
{
    public partial class WinExceptionNode : Window, IElementPropertyPanel
    {
        private WinExceptionNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinExceptionNode()
        {
            InitializeComponent();
            VM = DataContext as WinExceptionNodeVM;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                VM.ToolName = node.Name;
                node.Inputs ??= VM;
                if (node.Inputs != null)
                {
                    VM.ExceptionInfoDisplayName = node.Inputs.ExceptionInfoDisplayName;
                    if (node.Inputs.ExceptionInfoVariable != null)
                    {
                        VM.ExceptionInfoVariable.RefId = node.Inputs.ExceptionInfoVariable.RefId;
                    }
                }
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnOpenLogDir_Click(object sender, RoutedEventArgs e)
        {
            LogElementNodeHelper.OpenLogDirectory();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                node.Inputs = new WinExceptionNodeVM(VM);
                node.Name = node.Inputs.ToolName;
            }
            Close();
        }

        private void BtnSelectExceptionInfo_Click(object sender, RoutedEventArgs e)
        {
            if (VM.ExceptionInfoVariable == null)
                return;

            try
            {
                IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                designer.VariableSelector(VM.ExceptionInfoVariable, ElementNode);

                if (VM.ExceptionInfoVariable.RefId != null)
                {
                    VM.ExceptionInfoDisplayName = LogElementNodeHelper.ResolveVariableDisplayName(VM.ExceptionInfoVariable.RefId);
                }
                else
                {
                    VM.ExceptionInfoVariable.RefId = null;
                    VM.ExceptionInfoDisplayName = string.Empty;
                }
            }
            catch
            {
                VM.ExceptionInfoVariable.RefId = null;
                VM.ExceptionInfoDisplayName = string.Empty;
            }
        }


    }
}
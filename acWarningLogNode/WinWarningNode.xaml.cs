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
    public partial class WinWarningNode : Window, IElementPropertyPanel
    {
        private WinWarningNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinWarningNode()
        {
            InitializeComponent();
            VM = DataContext as WinWarningNodeVM;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is WarningLogNode node)
            {
                VM.ToolName = node.Name;
                node.Inputs ??= VM;
                if (node.Inputs != null)
                {
                    VM.TextContentDisplayName = node.Inputs.TextContentDisplayName;
                    if (node.Inputs.TextContentVariable != null)
                    {
                        VM.TextContentVariable.RefId = node.Inputs.TextContentVariable.RefId;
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
            if (ElementNode is WarningLogNode node)
            {
                node.Inputs = new WinWarningNodeVM(VM);
                node.Name = node.Inputs.ToolName;
            }
            Close();
        }

        private void BtnSelectTextContent_Click(object sender, RoutedEventArgs e)
        {
            if (VM.TextContentVariable == null)
                return;

            try
            {
                IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                designer.VariableSelector(VM.TextContentVariable, ElementNode);

                if (VM.TextContentVariable.RefId != null)
                {
                    VM.TextContentDisplayName = LogElementNodeHelper.ResolveVariableDisplayName(VM.TextContentVariable.RefId);
                }
                else
                {
                    VM.TextContentVariable.RefId = null;
                    VM.TextContentDisplayName = string.Empty;
                }
            }
            catch
            {
                VM.TextContentVariable.RefId = null;
                VM.TextContentDisplayName = string.Empty;
            }
        }

    }
}
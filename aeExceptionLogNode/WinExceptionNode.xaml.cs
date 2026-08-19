using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Extensions;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.Utils;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.StationNode.Views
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
            Title = $"[工位] 异常节点 {NodeVersionInfo.NodeVersion}";
            WindowTitleText.Text = Title;
            VM = DataContext as WinExceptionNodeVM;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
            DataContext = null;
            VM = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
                try
                {
                    node.CheckInput();
                    if (node.Inputs != null)
                    {
                        VM.ExceptionInfoKey = node.InputDefines[0].RefId;
                        VM.ExceptionInfoDisplayName = !string.IsNullOrEmpty(VM.ExceptionInfoKey) ? LogElementNodeHelper.ResolveVariableDisplayName(VM.ExceptionInfoKey) : string.Empty;
                    }
                }
                catch (Exception ex)
                {
                    VM.ExceptionInfoKey = string.Empty;
                    VM.ExceptionInfoDisplayName = string.Empty;
                    TipExtension.Warning(ex.Message);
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
                node.Label = VM.Label;
            }
            Close();
        }

        private void BtnSelectExceptionInfo_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string name = string.Empty;
                string key = string.Empty;
                if (LogElementNodeHelper.GetInputValues(ElementNode.InputDefines[0], ElementNode, ref name, ref key))
                {
                    VM.ExceptionInfoDisplayName = name;
                    VM.ExceptionInfoKey = key;
                }
                else
                {
                    VM.ExceptionInfoDisplayName = string.Empty;
                    VM.ExceptionInfoKey = string.Empty;
                }
            }
            catch
            {
                VM.ExceptionInfoDisplayName = string.Empty;
                VM.ExceptionInfoKey = string.Empty;
            }
        }

    }
}

using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Extensions;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.Utils;

namespace Samsun.SGamma.StationNode.Views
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
            Title = $"[工位] 警告节点 {NodeVersionInfo.NodeVersion}";
            WindowTitleText.Text = Title;
            VM = DataContext as WinWarningNodeVM;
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
            if (ElementNode is WarningLogNode node)
            {
                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
                try
                {
                    node.CheckInput();
                    if (node.Inputs != null)
                    {
                        VM.Textkey = node.InputDefines[0].RefId;
                        VM.Textstr = !string.IsNullOrEmpty(VM.Textkey) ? LogElementNodeHelper.ResolveVariableDisplayName(VM.Textkey) : string.Empty;
                    }
                }
                catch (Exception ex)
                {
                    VM.Textkey = string.Empty;
                    VM.Textstr = string.Empty;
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
            if (ElementNode is WarningLogNode node)
            {
                node.Inputs = new WinWarningNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }
            Close();
        }

        private void BtnSelectTextContent_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string name = string.Empty;
                string key = string.Empty;
                if (LogElementNodeHelper.GetInputValues(ElementNode.InputDefines[0], ElementNode, ref name, ref key))
                {
                    VM.Textstr = name;
                    VM.Textkey = key;
                }
                else
                {
                    VM.Textstr = string.Empty;
                    VM.Textkey = string.Empty;
                }
            }
            catch
            {
                VM.Textstr = string.Empty;
                VM.Textkey = string.Empty;
            }
        }

    }
}
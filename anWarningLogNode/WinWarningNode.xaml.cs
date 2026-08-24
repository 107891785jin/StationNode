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
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Views
{
    public partial class WinWarningNode : Window, IElementPropertyPanel
    {
        private WinWarningNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }

        private string OriginalInputRefId { get; set; }

        private WinWarningNodeVM OriginalSnapshot { get; set; }

        private bool IsInitializing { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinWarningNode()
        {
            InitializeComponent();
            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.Warning} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;
            VM = DataContext as WinWarningNodeVM;
            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            RestoreNodeStateIfCancelled();

            Owner = null;
            DataContext = null;
            VM = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is WarningLogNode node)
            {
                IsConfirmed = false;
                IsInitializing = true;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinWarningNodeVM(node.Inputs) : null;
                OriginalInputRefId = node.InputDefines?.Length > 0 ? node.InputDefines[0].RefId : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                try
                {
                    node.CheckInput();
                    VM.Textkey = node.InputDefines?.Length > 0 ? node.InputDefines[0].RefId : null;
                    VM.Textstr = !string.IsNullOrEmpty(VM.Textkey) ? LogElementNodeHelper.ResolveVariableDisplayName(VM.Textkey) : string.Empty;
                }
                catch (Exception ex)
                {
                    VM.Textkey = string.Empty;
                    VM.Textstr = string.Empty;
                    TipExtension.Warning(ex.Message);
                }
                finally
                {
                    IsInitializing = false;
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
                IsConfirmed = true;
                node.Inputs = new WinWarningNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
                if (node.InputDefines?.Length > 0)
                    node.InputDefines[0].RefId = VM.Textkey;
            }
            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not WarningLogNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinWarningNodeVM(OriginalSnapshot) : null;
            if (node.InputDefines?.Length > 0)
                node.InputDefines[0].RefId = OriginalInputRefId;
        }

        private void BtnSelectTextContent_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string name = string.Empty;
                string key = string.Empty;
                var originalRefId = ElementNode.InputDefines[0].RefId;
                try
                {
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
                finally
                {
                    ElementNode.InputDefines[0].RefId = originalRefId;
                }
            }
            catch(Exception ex)
            {
                VM.Textstr = string.Empty;
                VM.Textkey = string.Empty;
                LogHelper.Error($"警告节点选择变量失败：{ex.Message}");
            }
        }

    }
}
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
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Views
{
    public partial class WinExceptionNode : Window, IElementPropertyPanel
    {
        private WinExceptionNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }

        private string OriginalInputRefId { get; set; }

        private WinExceptionNodeVM OriginalSnapshot { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinExceptionNode()
        {
            InitializeComponent();
            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.Exception} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;
            VM = DataContext as WinExceptionNodeVM;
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
            if (ElementNode is ExceptionLogNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinExceptionNodeVM(node.Inputs) : null;
                OriginalInputRefId = node.InputDefines?.Length > 0 ? node.InputDefines[0].RefId : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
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

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinExceptionNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
                if (node.InputDefines?.Length > 0)
                    node.InputDefines[0].RefId = VM.ExceptionInfoKey;
            }
            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not ExceptionLogNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinExceptionNodeVM(OriginalSnapshot) : null;
            if (node.InputDefines?.Length > 0)
                node.InputDefines[0].RefId = OriginalInputRefId;
        }

        private void BtnSelectExceptionInfo_Click(object sender, RoutedEventArgs e)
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
                        VM.ExceptionInfoDisplayName = name;
                        VM.ExceptionInfoKey = key;
                    }
                    else
                    {
                        VM.ExceptionInfoDisplayName = string.Empty;
                        VM.ExceptionInfoKey = string.Empty;
                    }
                }
                finally
                {
                    ElementNode.InputDefines[0].RefId = originalRefId;
                }
            }
            catch (Exception ex)
            {
                VM.ExceptionInfoDisplayName = string.Empty;
                VM.ExceptionInfoKey = string.Empty;
                LogHelper.Error($"异常节点选择变量失败：{ex.Message}");
            }
        }

    }
}

using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Views
{
    public partial class WinSendSummaryQueueNode : Window, IElementPropertyPanel
    {
        private WinSendSummaryQueueNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }

        private string OriginalInputRefId { get; set; }

        private WinSendSummaryQueueNodeVM OriginalSnapshot { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinSendSummaryQueueNode()
        {
            InitializeComponent();
            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.SendSummaryQueue} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;
            VM = DataContext as WinSendSummaryQueueNodeVM;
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
            if (ElementNode is SendSummaryQueueNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinSendSummaryQueueNodeVM(node.Inputs) : null;
                OriginalInputRefId = node.InputDefines?.Length > 0 ? node.InputDefines[0].RefId : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
                VM.SendValue = node.Inputs?.SendValue ?? "1";
                VM.SendValueKey = node.Inputs?.SendValueKey;

                // 回显引用变量的显示名（会自动触发 DisplayValue 更新）
                if (!string.IsNullOrEmpty(VM.SendValueKey))
                    VM.SendValueStr = LogElementNodeHelper.ResolveVariableDisplayName(VM.SendValueKey);
                else
                    VM.SendValueStr = string.Empty;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is SendSummaryQueueNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinSendSummaryQueueNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }

            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not SendSummaryQueueNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinSendSummaryQueueNodeVM(OriginalSnapshot) : null;
            if (node.InputDefines?.Length > 0)
                node.InputDefines[0].RefId = OriginalInputRefId;
        }

        /// <summary>
        /// 选择文本变量作为发送值
        /// </summary>
        private void BtnSelectSendValue_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (ElementNode.InputDefines == null || ElementNode.InputDefines.Length == 0)
                    return;

                string name = string.Empty;
                string key = string.Empty;
                if (LogElementNodeHelper.GetInputValues(ElementNode.InputDefines[0], ElementNode, ref name, ref key))
                {
                    VM.SendValueStr = name;
                    VM.SendValueKey = key;
                }
                else
                {
                    VM.SendValueStr = string.Empty;
                    VM.SendValueKey = string.Empty;
                }
            }
            catch
            {
                VM.SendValueStr = string.Empty;
                VM.SendValueKey = string.Empty;
            }
        }
    }
}

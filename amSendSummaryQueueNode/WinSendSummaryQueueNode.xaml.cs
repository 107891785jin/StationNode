using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.StationNode.Views
{
    public partial class WinSendSummaryQueueNode : Window, IElementPropertyPanel
    {
        private WinSendSummaryQueueNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinSendSummaryQueueNode()
        {
            InitializeComponent();
            Title = $"[工位] 发送汇总队列 {NodeVersionInfo.NodeVersion}";
            WindowTitleText.Text = Title;
            VM = DataContext as WinSendSummaryQueueNodeVM;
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
            if (ElementNode is SendSummaryQueueNode node)
            {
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
                node.Inputs = new WinSendSummaryQueueNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }

            Close();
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

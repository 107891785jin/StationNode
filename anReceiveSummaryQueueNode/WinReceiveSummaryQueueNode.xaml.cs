using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.StationNode.Views
{
    public partial class WinReceiveSummaryQueueNode : Window, IElementPropertyPanel
    {
        private WinReceiveSummaryQueueNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinReceiveSummaryQueueNode()
        {
            InitializeComponent();
            Title = $"[工位] 接收汇总队列 {NodeVersionInfo.NodeVersion}";
            WindowTitleText.Text = Title;
            VM = DataContext as WinReceiveSummaryQueueNodeVM;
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
            if (ElementNode is ReceiveSummaryQueueNode node)
            {
                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
                VM.TimeoutMs = node.Inputs?.TimeoutMs ?? -1;
                VM.PollIntervalMs = node.Inputs?.PollIntervalMs ?? 100;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ReceiveSummaryQueueNode node)
            {
                node.Inputs = new WinReceiveSummaryQueueNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }

            Close();
        }
    }
}

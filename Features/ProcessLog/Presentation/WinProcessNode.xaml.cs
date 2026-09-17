using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog;
using Samsun.SGamma.SDK;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Presentation
{
    /// <summary>
    /// WinProcessNode.xaml 的交互逻辑
    /// </summary>
    public partial class WinProcessNode : Window, IElementPropertyPanel
    {
        private WinProcessNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }


        private WinProcessNodeVM OriginalSnapshot { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinProcessNode()
        {
            InitializeComponent();

            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.ProcessLog} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;

            VM = DataContext as WinProcessNodeVM;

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
            if (ElementNode is ProcessLogNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinProcessNodeVM(node.Inputs) : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ProcessLogNode node2)
            {
                IsConfirmed = true;
                node2.Inputs = new WinProcessNodeVM(VM);
                node2.Name = node2.Inputs.ToolName;
                node2.Label = VM.Label;
            }

            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not ProcessLogNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinProcessNodeVM(OriginalSnapshot) : null;
        }

    }
}

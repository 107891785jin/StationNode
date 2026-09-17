using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Features.DetectionLog;

namespace Samsun.SGamma.StationNode.Features.DetectionLog.Presentation
{
    /// <summary>
    /// WinDetectionNode.xaml 的交互逻辑
    /// </summary>
    public partial class WinDetectionNode : Window, IElementPropertyPanel
    {
        private WinDetectionNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }


        private WinDetectionNodeVM OriginalSnapshot { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinDetectionNode()
        {
            InitializeComponent();

            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.DetectionStage} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;

            VM = DataContext as WinDetectionNodeVM;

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
            if (ElementNode is DetectionLogNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinDetectionNodeVM(node.Inputs) : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                VM.LoopCount = node.Inputs.LoopCount;

                node.Inputs ??= VM;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is DetectionLogNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinDetectionNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }

            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not DetectionLogNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinDetectionNodeVM(OriginalSnapshot) : null;
        }
    }
}

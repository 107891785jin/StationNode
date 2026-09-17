using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Features.TimingLog;

namespace Samsun.SGamma.StationNode.Features.TimingLog.Presentation
{
    /// <summary>
    /// WinTimingNode.xaml 的交互逻辑
    /// </summary>
    public partial class WinTimingNode : Window, IElementPropertyPanel
    {
        private WinTimingNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }


        private WinTimingNodeVM OriginalSnapshot { get; set; }

        /// <summary>当前节点所属流程的存取 key（基于稳定 TaskId，进程名改变不变）</summary>
        private string _flowKey;

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinTimingNode()
        {
            InitializeComponent();

            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.Timing} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;

            VM = DataContext as WinTimingNodeVM;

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
            if (ElementNode is TimingLogNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinTimingNodeVM(node.Inputs) : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label ?? string.Empty;

                // 读取该流程共享的耗时参数（同流程节点共用一套，按稳定TaskId区分）
                _flowKey = TimingParamStore.ResolveKey(node);
                var shared = TimingParamStore.Get(_flowKey);
                VM.TimingThresholdMs = shared.ThresholdMs;
                VM.TimingStatisticsInterval = shared.StatisticsInterval;

                node.Inputs ??= VM;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is TimingLogNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinTimingNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;

                // 将耗时参数写回该流程共享存储（同流程节点共用，按稳定TaskId区分）
                if (!string.IsNullOrWhiteSpace(_flowKey))
                {
                    TimingParamStore.Set(_flowKey, VM.TimingThresholdMs, VM.TimingStatisticsInterval);
                }
            }

            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not TimingLogNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinTimingNodeVM(OriginalSnapshot) : null;
        }
    }
}

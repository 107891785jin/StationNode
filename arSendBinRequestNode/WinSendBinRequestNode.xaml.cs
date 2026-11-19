using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Language;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 分档请求节点属性面板交互逻辑
    /// </summary>
    public partial class WinSendBinRequestNode : Window, IElementPropertyPanel
    {
        private WinSendBinRequestNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }

        private WinSendBinRequestNodeVM OriginalSnapshot { get; set; }

        /// <summary>
        /// 当前关联的节点对象
        /// </summary>
        public AElementNode ElementNode { get; set; }

        /// <summary>
        /// 显示属性面板
        /// </summary>
        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        /// <summary>
        /// 构造函数
        /// </summary>
        public WinSendBinRequestNode()
        {
            InitializeComponent();

            VM = DataContext as WinSendBinRequestNodeVM;
            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Unloaded += OnUnloaded;
        }

        /// <summary>
        /// 窗口卸载时释放资源
        /// </summary>
        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            RestoreNodeStateIfCancelled();

            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            DataContext = null;
            Owner = null;
        }

        /// <summary>
        /// 窗口加载时初始化节点数据
        /// </summary>
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is SendBinRequestNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinSendBinRequestNodeVM(node.Inputs) : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
                VM.WindowTitle = $"{NodeNames.DisplayStationPrefix}{NodeNames.SendBinRequest} ".ToLanguage() + NodeVersionInfo.NodeVersion;

                VM.FlagAddress = node.Inputs?.FlagAddress ?? "100";
                VM.FlagIntervalMs = node.Inputs?.FlagIntervalMs ?? 100;
                VM.VirtualCodeAddress = node.Inputs?.VirtualCodeAddress ?? "200";
                VM.VirtualCodeCount = node.Inputs?.VirtualCodeCount ?? 12;
                VM.VirtualCodeAddressInterval = node.Inputs?.VirtualCodeAddressInterval ?? 0;
                VM.VirtualCodeType = node.Inputs?.VirtualCodeType ?? "short";
                VM.VirtualCodeLength = node.Inputs?.VirtualCodeLength ?? 4;
                VM.SyncSelectedType();
                VM.BinAddress = node.Inputs?.BinAddress ?? "300";
                VM.BinResolveTimeoutMs = node.Inputs?.BinResolveTimeoutMs ?? 5000;
                VM.BinNgValue = node.Inputs?.BinNgValue ?? 2;
                VM.FlagReadValue = node.Inputs?.FlagReadValue ?? 1;
                VM.FlagNormalValue = node.Inputs?.FlagNormalValue ?? 2;
                VM.FlagAbnormalValue = node.Inputs?.FlagAbnormalValue ?? 3;
            }
        }

        /// <summary>
        /// 拖动窗口
        /// </summary>
        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        /// <summary>
        /// 确认保存
        /// </summary>
        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is SendBinRequestNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinSendBinRequestNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }
            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not SendBinRequestNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinSendBinRequestNodeVM(OriginalSnapshot) : null;
        }
    }
}
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Language;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.StationNode.Features.SendBinRequest;

namespace Samsun.SGamma.StationNode.Features.SendBinRequest.Presentation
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

                VM.FlagAddress = node.Inputs?.FlagAddress ?? "DM100";
                VM.FlagIntervalMs = node.Inputs?.FlagIntervalMs ?? 50;
                VM.VirtualCodeAddress = node.Inputs?.VirtualCodeAddress ?? "DM200";
                VM.VirtualCodeCount = node.Inputs?.VirtualCodeCount ?? 1;
                VM.VirtualCodeType = node.Inputs?.VirtualCodeType ?? "ushort";
                VM.VirtualCodeLength = node.Inputs?.VirtualCodeLength ?? 4;
                VM.SyncSelectedType();
                VM.BinAddress = node.Inputs?.BinAddress ?? "DM300";
                VM.BinType = node.Inputs?.BinType ?? "ushort";
                VM.SyncSelectedBinType();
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
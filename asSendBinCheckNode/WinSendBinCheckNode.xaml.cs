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
    /// 分档校验节点属性面板交互逻辑
    /// </summary>
    public partial class WinSendBinCheckNode : Window, IElementPropertyPanel
    {
        private WinSendBinCheckNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }

        private WinSendBinCheckNodeVM OriginalSnapshot { get; set; }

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
        public WinSendBinCheckNode()
        {
            InitializeComponent();

            VM = DataContext as WinSendBinCheckNodeVM;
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
            if (ElementNode is SendBinCheckNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinSendBinCheckNodeVM(node.Inputs) : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
                VM.WindowTitle = $"{NodeNames.DisplayStationPrefix}{NodeNames.SendBinCheck} ".ToLanguage() + NodeVersionInfo.NodeVersion;

                VM.FlagAddress = node.Inputs?.FlagAddress ?? "100";
                VM.FlagIntervalMs = node.Inputs?.FlagIntervalMs ?? 100;
                VM.VirtualCodeAddress = node.Inputs?.VirtualCodeAddress ?? "200";
                VM.VirtualCodeCount = node.Inputs?.VirtualCodeCount ?? 12;
                VM.VirtualCodeAddressInterval = node.Inputs?.VirtualCodeAddressInterval ?? 0;
                VM.VirtualCodeType = node.Inputs?.VirtualCodeType ?? "short";
                VM.VirtualCodeLength = node.Inputs?.VirtualCodeLength ?? 4;
                VM.SyncSelectedType();
                VM.DischargeAddress = node.Inputs?.DischargeAddress ?? "300";
                VM.BinResolveTimeoutMs = node.Inputs?.BinResolveTimeoutMs ?? 5000;
                VM.FlagReadValue = node.Inputs?.FlagReadValue ?? 1;
                VM.FlagOkValue = node.Inputs?.FlagOkValue ?? 2;
                VM.FlagNgValue = node.Inputs?.FlagNgValue ?? 3;
                VM.FlagAbnormalValue = node.Inputs?.FlagAbnormalValue ?? 4;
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
            if (ElementNode is SendBinCheckNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinSendBinCheckNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }
            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not SendBinCheckNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinSendBinCheckNodeVM(OriginalSnapshot) : null;
        }
    }
}

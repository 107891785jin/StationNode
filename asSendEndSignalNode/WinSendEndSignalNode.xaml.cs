using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 发送结束信号节点属性面板交互逻辑
    /// </summary>
    public partial class WinSendEndSignalNode : Window, IElementPropertyPanel
    {
        private WinSendEndSignalNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private WinSendEndSignalNodeVM OriginalSnapshot { get; set; }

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
        public WinSendEndSignalNode()
        {
            InitializeComponent();

            VM = DataContext as WinSendEndSignalNodeVM;
            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Unloaded += OnUnloaded;
        }

        /// <summary>
        /// 窗口卸载时恢复未确认的数据并释放事件
        /// </summary>
        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            RestoreNodeStateIfCancelled();

            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;

            if (VM != null)
            {
                VM.CloseAction = null;
            }

            DataContext = null;
            Owner = null;
        }

        /// <summary>
        /// 窗口加载时初始化节点数据
        /// </summary>
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (VM == null)
            {
                return;
            }

            IsConfirmed = false;
            VM.CloseAction = Close;

            if (ElementNode is SendEndSignalNode node)
            {
                node.Inputs ??= VM;

                OriginalNodeName = node.Name;
                OriginalSnapshot = new WinSendEndSignalNodeVM
                {
                    ToolName = node.Name,
                    Label = node.Label ?? string.Empty,
                    DeviceName = node.Inputs?.DeviceName ?? string.Empty,
                };

                VM.ToolName = node.Name;
                VM.Label = node.Label ?? string.Empty;
                VM.DeviceName = node.Inputs?.DeviceName ?? string.Empty;
                VM.WindowTitle = $"[工位] 发送结束信号节点 ".ToLanguage() + NodeVersionInfo.NodeVersion;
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
        /// 未确认关闭时恢复节点原始状态
        /// </summary>
        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not SendEndSignalNode node)
            {
                return;
            }

            node.Name = OriginalNodeName;
            node.Label = OriginalSnapshot?.Label;
        }

        /// <summary>
        /// 保存界面快照到节点（被 VM 的 Confirm 调用）
        /// </summary>
        public void SaveSnapshot(WinSendEndSignalNodeVM snapshot)
        {
            if (ElementNode is SendEndSignalNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinSendEndSignalNodeVM(snapshot)
                {
                    DeviceList = VM?.DeviceList
                };
                node.Name = snapshot.ToolName;
                node.Label = snapshot.Label;
            }
        }

        /// <summary>
        /// 确认保存
        /// </summary>
        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is SendEndSignalNode node)
            {
                node.Inputs = new WinSendEndSignalNodeVM(VM)
                {
                    DeviceList = VM?.DeviceList
                };
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }
            Close();
        }
    }
}

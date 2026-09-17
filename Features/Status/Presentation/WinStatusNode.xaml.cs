using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Features.Status;

namespace Samsun.SGamma.StationNode.Features.Status.Presentation
{
    /// <summary>
    /// 状态节点属性面板交互逻辑
    /// </summary>
    public partial class WinStatusNode : Window, IElementPropertyPanel
    {
        private WinStatusNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private WinStatusNodeVM OriginalSnapshot { get; set; }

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
        public WinStatusNode()
        {
            InitializeComponent();

            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.StatusJudge} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;

            VM = DataContext as WinStatusNodeVM;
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
        /// 窗口加载时初始化节点快照和宿主绑定
        /// </summary>
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (VM == null)
            {
                return;
            }

            IsConfirmed = false;
            VM.CloseAction = Close;

            if (ElementNode is StatusNode node)
            {
                OriginalNodeName = node.Name;
                OriginalSnapshot = new WinStatusNodeVM
                {
                    ToolName = node.Name,
                    Label = node.Label ?? string.Empty,
                };

                VM.ToolName = node.Name;
                VM.Label = node.Label ?? string.Empty;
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
            if (IsConfirmed || ElementNode is not StatusNode node)
            {
                return;
            }

            node.Name = OriginalNodeName;
            node.Label = OriginalSnapshot?.Label;
        }

        /// <summary>
        /// 保存界面快照到节点
        /// </summary>
        public void SaveSnapshot(WinStatusNodeVM snapshot)
        {
            if (ElementNode is StatusNode node)
            {
                IsConfirmed = true;
                node.Name = snapshot.ToolName;
                node.Label = snapshot.Label;
            }
        }
    }
}

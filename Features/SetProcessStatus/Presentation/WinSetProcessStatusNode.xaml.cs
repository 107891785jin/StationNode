using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;
using HandyControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Features.SetProcessStatus;

namespace Samsun.SGamma.StationNode.Features.SetProcessStatus.Presentation
{
    /// <summary>
    /// 设置流程状态节点属性面板交互逻辑
    /// </summary>
    public partial class WinSetProcessStatusNode : Window, IElementPropertyPanel
    {
        private WinSetProcessStatusNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }


        private WinSetProcessStatusNodeVM OriginalSnapshot { get; set; }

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
        public WinSetProcessStatusNode()
        {
            InitializeComponent();

            VM = DataContext as WinSetProcessStatusNodeVM;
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
            if (ElementNode is SetProcessStatusNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinSetProcessStatusNodeVM(node.Inputs) : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
                VM.WindowTitle = $"{NodeNames.DisplayStationPrefix}{NodeNames.StatusSet} ".ToLanguage() + NodeVersionInfo.NodeVersion;
                VM.StatusDescription = "根据流程类型自动设置状态：开始流程=1，结束流程依次=2/0，其他流程=0";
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
            if (ElementNode is SetProcessStatusNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinSetProcessStatusNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }
            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not SetProcessStatusNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinSetProcessStatusNodeVM(OriginalSnapshot) : null;
        }
    }
}

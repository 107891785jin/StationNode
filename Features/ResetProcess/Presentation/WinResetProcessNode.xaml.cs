using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Language;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.StationNode.Features.ResetProcess;

namespace Samsun.SGamma.StationNode.Features.ResetProcess.Presentation
{
    /// <summary>
    /// 复位流程节点属性面板交互逻辑
    /// </summary>
    public partial class WinResetProcessNode : Window, IElementPropertyPanel
    {
        private WinResetProcessNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }


        private WinResetProcessNodeVM OriginalSnapshot { get; set; }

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

        public WinResetProcessNode()
        {
            InitializeComponent();

            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.ResetProcess} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;

            VM = DataContext as WinResetProcessNodeVM;

            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            RestoreNodeStateIfCancelled();

            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            DataContext = null;
            VM = null;
            Owner = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ResetProcessNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinResetProcessNodeVM(node.Inputs) : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                if (node.Inputs != null)
                {
                    VM.ProcessName = node.Inputs.ProcessName;
                }

                // 首次为空时赋值
                node.Inputs ??= VM;

                // 加载流程任务列表并设置默认勾选（在 ProcessName 赋值后调用）
                VM.LoadProcessItems(VariableHelper.GetCurrentStationName(ElementNode));
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ResetProcessNode node)
            {
                IsConfirmed = true;
                // 将勾选列表序列化保存
                VM.SyncProcessNameFromItems();

                node.Inputs = new WinResetProcessNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }

            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not ResetProcessNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinResetProcessNodeVM(OriginalSnapshot) : null;
        }
    }
}

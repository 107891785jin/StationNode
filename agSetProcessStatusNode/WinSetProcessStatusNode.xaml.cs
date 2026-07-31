using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
{
    /// <summary>
    /// 设置流程状态节点属性面板交互逻辑
    /// </summary>
    public partial class WinSetProcessStatusNode : Window, IElementPropertyPanel
    {
        private WinSetProcessStatusNodeVM VM { get; set; }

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
            Unloaded += OnUnloaded;
        }

        /// <summary>
        /// 窗口卸载时释放资源
        /// </summary>
        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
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
            if (ElementNode is SetProcessStatus0Node node0)
            {
                VM.ToolName = node0.Name;
                VM.Label = node0.Label;
                node0.Inputs ??= VM;
                VM.WindowTitle = "[工位] 流程状态设置为0节点 V1.2";
                VM.StatusDescription = "4. 将状态设置为 0";
            }
            else if (ElementNode is SetProcessStatus1Node node1)
            {
                VM.ToolName = node1.Name;
                VM.Label = node1.Label;
                node1.Inputs ??= VM;
                VM.WindowTitle = "[工位] 流程状态设置为1节点 V1.2";
                VM.StatusDescription = "4. 将状态设置为 1";
            }
            else if (ElementNode is SetProcessStatus2Node node2)
            {
                VM.ToolName = node2.Name;
                VM.Label = node2.Label;
                node2.Inputs ??= VM;
                VM.WindowTitle = "[工位] 流程状态设置为2节点 V1.2";
                VM.StatusDescription = "4. 将状态设置为 2";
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
            if (ElementNode is SetProcessStatus0Node node0)
            {
                node0.Inputs = new WinSetProcessStatusNodeVM(VM);
                node0.Name = node0.Inputs.ToolName;
                node0.Label = VM.Label;
            }
            else if (ElementNode is SetProcessStatus1Node node1)
            {
                node1.Inputs = new WinSetProcessStatusNodeVM(VM);
                node1.Name = node1.Inputs.ToolName;
                node1.Label = VM.Label;
            }
            else if (ElementNode is SetProcessStatus2Node node2)
            {
                node2.Inputs = new WinSetProcessStatusNodeVM(VM);
                node2.Name = node2.Inputs.ToolName;
                node2.Label = VM.Label;
            }
            Close();
        }
    }
}

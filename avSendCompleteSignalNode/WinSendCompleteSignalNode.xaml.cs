using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 发送完成信号节点属性面板交互逻辑
    /// </summary>
    public partial class WinSendCompleteSignalNode : Window, IElementPropertyPanel
    {
        private WinSendCompleteSignalNodeVM VM { get; set; }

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
        public WinSendCompleteSignalNode()
        {
            InitializeComponent();

            VM = DataContext as WinSendCompleteSignalNodeVM;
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
            if (ElementNode is SendCompleteSignalNode node)
            {
                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
                VM.DeviceName = node.Inputs?.DeviceName;
                VM.WindowTitle = $"[工位] 发送完成信号节点 {NodeVersionInfo.NodeVersion}";

                // 加载设备列表
                VM.DeviceList.Clear();
                foreach (var name in DeviceDriverHelper.GetDeviceNames())
                    VM.DeviceList.Add(name);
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
            if (ElementNode is SendCompleteSignalNode node)
            {
                node.Inputs = new WinSendCompleteSignalNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }
            Close();
        }
    }
}

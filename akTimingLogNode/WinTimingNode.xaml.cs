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
    /// WinTimingNode.xaml 的交互逻辑
    /// </summary>
    public partial class WinTimingNode : Window, IElementPropertyPanel
    {
        private WinTimingNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinTimingNode()
        {
            InitializeComponent();

            Title = $"[工位] 耗时节点 {NodeVersionInfo.NodeVersion}";
            WindowTitleText.Text = Title;

            VM = DataContext as WinTimingNodeVM;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
            DataContext = null;
            VM = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is TimingLogNode node)
            {
                VM.ToolName = node.Name;
                VM.Label = node.Label ?? string.Empty;
                node.Inputs ??= VM;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnOpenLogDir_Click(object sender, RoutedEventArgs e)
        {
            LogElementNodeHelper.OpenLogDirectory();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is TimingLogNode node)
            {
                node.Inputs = new WinTimingNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }

            Close();
        }
    }
}

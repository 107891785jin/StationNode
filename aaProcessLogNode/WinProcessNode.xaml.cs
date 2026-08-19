using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// WinProcessNode.xaml 的交互逻辑
    /// </summary>
    public partial class WinProcessNode : Window, IElementPropertyPanel
    {
        private WinProcessNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinProcessNode()
        {
            InitializeComponent();

            Title = $"[工位] 流程节点 {NodeVersionInfo.NodeVersion}";
            WindowTitleText.Text = Title;

            VM = DataContext as WinProcessNodeVM;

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
            if (ElementNode is ProcessLogNode node)
            {
                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void BtnOpenLogDir_Click(object sender, RoutedEventArgs e)
        {
            LogElementNodeHelper.OpenLogDirectory();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ProcessLogNode node2)
            {
                node2.Inputs = new WinProcessNodeVM(VM);
                node2.Name = node2.Inputs.ToolName;
                node2.Label = VM.Label;
            }

            Close();
        }

    }
}

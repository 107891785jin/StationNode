using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
{
    /// <summary>
    /// WinDetectionNode.xaml 的交互逻辑
    /// </summary>
    public partial class WinDetectionNode : Window, IElementPropertyPanel
    {
        private WinDetectionNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinDetectionNode()
        {
            InitializeComponent();

            VM = DataContext as WinDetectionNodeVM;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is DetectionLogNode node)
            {
                VM.ToolName = node.Name;
                node.Inputs ??= VM;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnOpenLogDir_Click(object sender, RoutedEventArgs e)
        {
            OpenLogDirectory();
        }

        private static void OpenLogDirectory()
        {
            var logRoot = @"D:\SAMSUN-Log\SGamma标准日志";
            try
            {
                if (!Directory.Exists(logRoot))
                    Directory.CreateDirectory(logRoot);
                Process.Start("explorer.exe", logRoot);
            }
            catch
            {
                // 打开日志目录失败，静默处理
            }
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is DetectionLogNode node)
            {
                node.Inputs = new WinDetectionNodeVM(VM);
                node.Name = node.Inputs.ToolName;
            }

            Close();
        }
    }
}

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
    public partial class WinExceptionNode : Window, IElementPropertyPanel
    {
        private WinExceptionNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinExceptionNode()
        {
            InitializeComponent();
            VM = DataContext as WinExceptionNodeVM;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                VM.ToolName = node.Name;
                node.Inputs ??= VM;
                if (node.Inputs != null)
                {
                    VM.ExceptionInfoDisplayName = node.Inputs.ExceptionInfoDisplayName;
                    if (node.Inputs.ExceptionInfoVariable != null)
                    {
                        VM.ExceptionInfoVariable.RefId = node.Inputs.ExceptionInfoVariable.RefId;
                    }
                }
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
            string todayDir = Path.Combine(logRoot, DateTime.Now.ToString("yyyy年MM月dd日"));

            try
            {
                // 自动创建：目录已存在则跳过，不存在则递归创建
                Directory.CreateDirectory(todayDir);

                Process.Start(new ProcessStartInfo("explorer.exe", todayDir)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                TipExtension.Error($"打开日志目录失败: {todayDir}\n{ex.Message}");
            }
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                node.Inputs = new WinExceptionNodeVM(VM);
                node.Name = node.Inputs.ToolName;
            }
            Close();
        }
    }
}
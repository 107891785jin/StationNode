using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Core;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
{
    public partial class WinStationParameter : Window, IElementPropertyPanel
    {
        private WinStationParameterVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinStationParameter()
        {
            InitializeComponent();
            VM = DataContext as WinStationParameterVM;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            Dispatcher.UnhandledException += Dispatcher_UnhandledException;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
            Dispatcher.UnhandledException -= Dispatcher_UnhandledException;
        }

        private void Dispatcher_UnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                LogHelper.Error("工位参数设置窗口未处理异常", e.Exception);
            }
            catch
            {
                // 静默处理日志记录失败
            }
            e.Handled = true;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is StationParameterNode node)
            {
                if (node.Inputs != null)
                {
                    VM.CopyFrom(node.Inputs);
                }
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

        private void BtnUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is not StationParameterNode node)
                return;

            try
            {
                VM.IsUpdated = true;
                node.Name = VM.ToolName;
                node.Inputs = new WinStationParameterVM(VM);

                var factory = new StationParameterNodeFactory();
                var statement = factory.CreateStatement(node, new Dictionary<string, ElementOutputInfo>()) as StationParameterNodeStatement;
                var result = statement?.Run() ?? ExecutionResult.Error;

                if (result.IsSuccess())
                {
                    TipExtension.Info("更新成功！");
                }
                else
                {
                    TipExtension.Error("更新失败！");
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error("工位参数节点更新异常", ex);
                TipExtension.Error("更新异常：" + ex.Message);
            }
        }
    }
}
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
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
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

            VM = DataContext as WinProcessNodeVM;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is PorcessLogNode node)
            {
                VM.ToolName = node.Name;
                node.Inputs ??= VM;

                var config = ContainerBuilderHelper.Resolve<IConfig>();
                if (config != null)
                {
                    VM.SummaryTimeout = config.ReadConfig("日志参数", "汇总超时(毫秒)", 0);
                    VM.MesTimeout = config.ReadConfig("日志参数", "Mes超时(毫秒)", 0);
                    VM.GradeTimeout = config.ReadConfig("日志参数", "分档超时(毫秒)", 0);
                    VM.TriggerMonitorEnabled = config.ReadConfig("日志参数", "触发监控启用", true);
                    VM.TriggerMonitorTotalRounds = config.ReadConfig("日志参数", "触发监控轮次", 5);
                    VM.TriggerMonitorExceptionThreshold = config.ReadConfig("日志参数", "触发监控阈值", 3);
                }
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
            if (ElementNode is PorcessLogNode node2)
            {
                node2.Inputs = new WinProcessNodeVM(VM);
                node2.Name = node2.Inputs.ToolName;
            }

            var config = ContainerBuilderHelper.Resolve<IConfig>();
            if (config != null)
            {
                config.WriteConfig("日志参数", "汇总超时(毫秒)", VM.SummaryTimeout);
                config.WriteConfig("日志参数", "Mes超时(毫秒)", VM.MesTimeout);
                config.WriteConfig("日志参数", "分档超时(毫秒)", VM.GradeTimeout);
                config.WriteConfig("日志参数", "触发监控启用", VM.TriggerMonitorEnabled);
                config.WriteConfig("日志参数", "触发监控轮次", VM.TriggerMonitorTotalRounds);
                config.WriteConfig("日志参数", "触发监控阈值", VM.TriggerMonitorExceptionThreshold);
            }

            // 同步更新全局参数模型，避免项目保存时覆盖用户修改的参数
            BackgroundThread.StartUp.ParamModel.SummaryTimeout = VM.SummaryTimeout;
            BackgroundThread.StartUp.ParamModel.MesTimeout = VM.MesTimeout;
            BackgroundThread.StartUp.ParamModel.GradeTimeout = VM.GradeTimeout;
            BackgroundThread.StartUp.ParamModel.TriggerMonitorEnabled = VM.TriggerMonitorEnabled;
            BackgroundThread.StartUp.ParamModel.TriggerMonitorTotalRounds = VM.TriggerMonitorTotalRounds;
            BackgroundThread.StartUp.ParamModel.TriggerMonitorExceptionThreshold = VM.TriggerMonitorExceptionThreshold;

            Close();
        }

        private bool GetInputValues(VariableDefine vb, ref string vbname, ref string vbkey)
        {
            IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            designer.VariableSelector(vb, ElementNode);
            if (vb.RefId != null)
            {
                IGlobalVariableManager globalvbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var globalvb = globalvbManager.Get(vb.RefId);
                if (globalvb != null)
                {
                    vbname = $"全局变量.{globalvb.Name}";
                    vbkey = vb.RefId;
                    return true;
                }
                else
                {
                    ISystemVariableManager systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
                    var systemvb = systemVbManager.GetVariableDefineById(vb.RefId);
                    if (systemvb != null)
                    {
                        vbname = $"系统变量.{systemvb.Name}";
                        vbkey = vb.RefId;
                        return true;
                    }
                    else
                    {
                        var elementNode = designer.GetVariableElementNode(vb.RefId);
                        if (elementNode != null)
                        {
                            var vd = elementNode.OutputDefines.Where(r => r.Id == vb.RefId).FirstOrDefault();
                            vbname = $"{elementNode.Name}.{vd.Name}";
                            vbkey = vb.RefId;
                            return true;
                        }
                        else
                        {
                            return false;
                        }
                    }
                }
            }
            else
            {
                return false;
            }
        }

    }
}

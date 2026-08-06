using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System;
using System.Windows;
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

                var config = ContainerBuilderHelper.Resolve<IConfig>();
                if (config != null)
                {
                    VM.SummaryTimeout = config.ReadConfig("日志参数", "汇总超时(毫秒)", 0);
                    VM.MesTimeout = config.ReadConfig("日志参数", "Mes超时(毫秒)", 0);
                    VM.GradeTimeout = config.ReadConfig("日志参数", "分档超时(毫秒)", 0);
                    VM.OutputTimeout = config.ReadConfig("日志参数", "输出超时(毫秒)", 0);
                    VM.TriggerMonitorEnabled = config.ReadConfig("日志参数", "触发监控启用", true);
                    VM.TriggerMonitorTotalRounds = config.ReadConfig("日志参数", "触发监控轮次", 5);
                    VM.TriggerMonitorExceptionThreshold = config.ReadConfig("日志参数", "触发监控阈值", 3);
                    VM.EnablePrint = config.ReadConfig("日志参数", "流程日志启用打印", true);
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

            var config = ContainerBuilderHelper.Resolve<IConfig>();
            if (config != null)
            {
                config.WriteConfig("日志参数", "汇总超时(毫秒)", VM.SummaryTimeout);
                config.WriteConfig("日志参数", "Mes超时(毫秒)", VM.MesTimeout);
                config.WriteConfig("日志参数", "分档超时(毫秒)", VM.GradeTimeout);
                config.WriteConfig("日志参数", "输出超时(毫秒)", VM.OutputTimeout);
                config.WriteConfig("日志参数", "触发监控启用", VM.TriggerMonitorEnabled);
                config.WriteConfig("日志参数", "触发监控轮次", VM.TriggerMonitorTotalRounds);
                config.WriteConfig("日志参数", "触发监控阈值", VM.TriggerMonitorExceptionThreshold);
                config.WriteConfig("日志参数", "流程日志启用打印", VM.EnablePrint);
            }

            // 同步更新全局参数模型，避免项目保存时覆盖用户修改的参数
            BackgroundThread.StartUp.ParamModel.SummaryTimeout = VM.SummaryTimeout;
            BackgroundThread.StartUp.ParamModel.MesTimeout = VM.MesTimeout;
            BackgroundThread.StartUp.ParamModel.GradeTimeout = VM.GradeTimeout;
            BackgroundThread.StartUp.ParamModel.OutputTimeout = VM.OutputTimeout;
            BackgroundThread.StartUp.ParamModel.TriggerMonitorEnabled = VM.TriggerMonitorEnabled;
            BackgroundThread.StartUp.ParamModel.TriggerMonitorTotalRounds = VM.TriggerMonitorTotalRounds;
            BackgroundThread.StartUp.ParamModel.TriggerMonitorExceptionThreshold = VM.TriggerMonitorExceptionThreshold;
            BackgroundThread.StartUp.ParamModel.ProcessLogEnabled = VM.EnablePrint;

            Close();
        }

    }
}

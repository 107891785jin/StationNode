using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Views;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.StationNode.BackgroundThread
{
    /// <summary>
    /// 日志后台线程启动入口，实现 IStartup 接口
    /// 软件启动时启动后台线程并加载日志参数，注册工位设置按钮，关闭时写入 -----关闭 并停止线程
    /// </summary>
    public class StartUp : IStartup
    {
        public string Name => "LogBackgroundThread";

        /// <summary>全局静态日志参数模型，供节点执行时读取超时配置</summary>
        public static LogParamModel ParamModel { get; set; }

        public StartUp()
        {
            if (ParamModel == null)
                ParamModel = new LogParamModel();

            IConfig config = ContainerBuilderHelper.Resolve<IConfig>();
            if (config != null)
            {
                ParamModel.SummaryTimeout = config.ReadConfig("日志参数", "汇总超时(毫秒)", 1000);
                ParamModel.MesTimeout = config.ReadConfig("日志参数", "Mes超时(毫秒)", 1000);
                ParamModel.GradeTimeout = config.ReadConfig("日志参数", "分档超时(毫秒)", 1000);
                ParamModel.OutputTimeout = config.ReadConfig("日志参数", "输出超时(毫秒)", 1000);
                ParamModel.TriggerMonitorEnabled = config.ReadConfig("日志参数", "触发监控启用", true);
                ParamModel.TriggerMonitorTotalRounds = config.ReadConfig("日志参数", "触发监控轮次", 5);
                ParamModel.TriggerMonitorExceptionThreshold = config.ReadConfig("日志参数", "触发监控阈值", 3);
                ParamModel.ProcessLogEnabled = config.ReadConfig("日志参数", "流程日志启用", true);
                ParamModel.DetectionLogEnabled = config.ReadConfig("日志参数", "检测日志启用", true);
                ParamModel.TimingLogEnabled = config.ReadConfig("日志参数", "耗时日志启用", true);
                ParamModel.TimingThresholdMs = config.ReadConfig("日志参数", "耗时打印阈值(ms)", -1);
                ParamModel.TimingStatisticsInterval = config.ReadConfig("日志参数", "耗时统计间隔(次)", 100);
                ParamModel.DebugLogEnabled = config.ReadConfig("日志参数", "调试日志启用", true);
                ParamModel.DebugAsyncWrite = config.ReadConfig("日志参数", "调试异步写入", true);
            }

            IWorkflowDesigner workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            if (workflowDesigner != null)
            {
                workflowDesigner.ProjectSaving += WorkflowDesigner_ProjectSaving;
                workflowDesigner.ResetEvent += WorkflowDesigner_Reset;
            }

            // 注册工位设置按钮到主窗口状态栏
            ISGammaMainWin mainWin = ContainerBuilderHelper.Resolve<ISGammaMainWin>();
            if (mainWin != null && mainWin.StateBar != null)
            {
                mainWin.StateBar.AddButton(new ButtonMenu() { Index = 0, Button = new StationSettingButton() });
            }
        }

        private void WorkflowDesigner_Reset()
        {
            LogWriteManager.Instance.ClearLogCache();
        }

        private void WorkflowDesigner_ProjectSaving()
        {
            if (ParamModel == null)
                return;

            IConfig config = ContainerBuilderHelper.Resolve<IConfig>();
            if (config == null)
                return;

            config.WriteConfig("日志参数", "汇总超时(毫秒)", ParamModel.SummaryTimeout);
            config.WriteConfig("日志参数", "Mes超时(毫秒)", ParamModel.MesTimeout);
            config.WriteConfig("日志参数", "分档超时(毫秒)", ParamModel.GradeTimeout);
            config.WriteConfig("日志参数", "输出超时(毫秒)", ParamModel.OutputTimeout);
            config.WriteConfig("日志参数", "触发监控启用", ParamModel.TriggerMonitorEnabled);
            config.WriteConfig("日志参数", "触发监控轮次", ParamModel.TriggerMonitorTotalRounds);
            config.WriteConfig("日志参数", "触发监控阈值", ParamModel.TriggerMonitorExceptionThreshold);
            config.WriteConfig("日志参数", "流程日志启用", ParamModel.ProcessLogEnabled);
            config.WriteConfig("日志参数", "检测日志启用", ParamModel.DetectionLogEnabled);
            config.WriteConfig("日志参数", "耗时日志启用", ParamModel.TimingLogEnabled);
            config.WriteConfig("日志参数", "耗时打印阈值(ms)", ParamModel.TimingThresholdMs);
            config.WriteConfig("日志参数", "耗时统计间隔(次)", ParamModel.TimingStatisticsInterval);
            config.WriteConfig("日志参数", "调试日志启用", ParamModel.DebugLogEnabled);
            config.WriteConfig("日志参数", "调试异步写入", ParamModel.DebugAsyncWrite);
        }

        public void Start()
        {
            LogWriteManager.Instance.Start();
        }

        public void Stop()
        {
            BackgroundThreadLog.IsShuttingDown = true;
            LogWriteManager.Instance.WriteLifecycleLogToAllStations("-----关闭");
            LogWriteManager.Instance.Stop();
        }
    }
}

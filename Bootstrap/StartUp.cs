using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Views;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Bootstrap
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

            IConfig config = SdkServices.Config;
            if (config != null)
            {
                ParamModel.ReadFrom(config);
            }

            IWorkflowDesigner workflowDesigner = SdkServices.WorkflowDesigner;
            if (workflowDesigner != null)
            {
                workflowDesigner.ProjectSaving += WorkflowDesigner_ProjectSaving;
                workflowDesigner.ResetEvent += WorkflowDesigner_Reset;
                workflowDesigner.LoadProjectFinished += WorkflowDesigner_LoadProjectFinished;
            }

            // 注册工位设置按钮到主窗口状态栏
            ISGammaMainWin mainWin = SdkServices.SGammaMainWin;
            if (mainWin != null && mainWin.StateBar != null)
            {
                mainWin.StateBar.AddButton(new ButtonMenu() { Index = 0, Button = new StationSettingButton() });
            }

            // Infrastructure 不直接弹 UI：由 Bootstrap 订阅日志积压阈值告警事件并负责 UI 提示
            LogWriteManager.Instance.BufferEntryCountExceeded += count =>
            {
                Common.UI.Extensions.TipExtension.Info($"等待写入的日志条目总数超过{count},请考虑减少日志写入");
            };
        }

        private void WorkflowDesigner_LoadProjectFinished(LoadProjectFinishedEventArgs arg)
        {
            LogWriteManager.Instance.WriteLifecycleLogToAllStations($"-----打开工程 {arg.FileName}");
        }

        private void WorkflowDesigner_Reset()
        {
            // 重置编排统一由 RuntimeResetCoordinator 负责：日志缓存清理 + 流程静态状态清理
            CompositionRoot.RuntimeResetCoordinator.Reset();
        }

        private void WorkflowDesigner_ProjectSaving()
        {
            if (ParamModel == null)
                return;

            IConfig config = SdkServices.Config;
            if (config == null)
                return;

            ParamModel.WriteTo(config);
        }

        public void Start()
        {
            LogWriteManager.Instance.Start();
        }

        public void Stop()
        {
            // 同步写入生命周期日志：即使日志管线已进入停止状态（如 ProcessExit/重复 Stop），
            // -----关闭 也必须可靠落盘，不受 CanAcceptNormalLog 拦截
            LogWriteManager.Instance.WriteLifecycleLogToAllStationsSync("-----关闭");
            BackgroundThreadLog.IsShuttingDown = true;
            LogWriteManager.Instance.Stop();
        }
    }
}

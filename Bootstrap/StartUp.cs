using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Views;
using Samsun.SGamma.SDK;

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
        }

        private void WorkflowDesigner_LoadProjectFinished(LoadProjectFinishedEventArgs arg)
        {
            LogWriteManager.Instance.WriteLifecycleLogToAllStations($"-----打开工程 {arg.FileName}");
        }

        private void WorkflowDesigner_Reset()
        {
            LogWriteManager.Instance.ClearLogCache();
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
            LogWriteManager.Instance.WriteLifecycleLogToAllStations("-----关闭");
            BackgroundThreadLog.IsShuttingDown = true;
            LogWriteManager.Instance.Stop();
        }
    }
}

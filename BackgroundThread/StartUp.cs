using Samsun.SGamma.SDK;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread
{
    /// <summary>
    /// 日志后台线程启动入口，实现 IStartup 接口
    /// 软件启动时启动后台线程并写入 -----打开，关闭时写入 -----关闭 并停止线程
    /// </summary>
    public class StartUp : IStartup
    {
        public string Name => "LogBackgroundThread";

        public StartUp()
        {
            IWorkflowDesigner workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
        }

        public void Start()
        {
            LogWriteManager.Instance.Start();
            // 软件启动：向所有工位的流程日志写入 -----打开
            //LogWriteManager.Instance.WriteLifecycleLogToAllStations("-----打开");
        }

        public void Stop()
        {
            // 软件关闭：向所有工位的流程日志写入 -----关闭
            LogWriteManager.Instance.WriteLifecycleLogToAllStations("-----关闭");
            LogWriteManager.Instance.Stop();
        }
    }
}

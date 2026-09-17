namespace Samsun.SGamma.StationNode.Application.Workflow
{
    /// <summary>
    /// 流程设计器 UI 刷新接口：新增/复制流程后刷新主界面流程列表。
    /// 主程序只有在从其他界面切换回流程设计面板时才重新加载流程树，
    /// 通过“切到运行面板再切回流程设计面板”间接触发刷新。
    /// </summary>
    public interface IWorkflowUiRefresher
    {
        /// <summary>刷新流程设计器列表（模拟切面板动作触发重新加载）。</summary>
        void Refresh();
    }
}
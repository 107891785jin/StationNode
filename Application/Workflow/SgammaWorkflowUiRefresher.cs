using Samsun.SGamma.SDK;

namespace Samsun.SGamma.StationNode.Application.Workflow
{
    /// <summary>
    /// SGamma 流程设计器 UI 刷新默认实现：
    /// 通过主窗口“切到运行面板再切回流程设计面板”的方式强制触发流程列表重新加载。
    /// </summary>
    internal sealed class SgammaWorkflowUiRefresher : IWorkflowUiRefresher
    {
        private readonly ISGammaMainWin _mainWin;

        public SgammaWorkflowUiRefresher(ISGammaMainWin mainWin)
        {
            _mainWin = mainWin;
        }

        /// <inheritdoc/>
        public void Refresh()
        {
            if (_mainWin == null)
                return;

            _mainWin.ShowRunPanel();
            _mainWin.ShowWorkflowDesignPanel();
        }
    }
}
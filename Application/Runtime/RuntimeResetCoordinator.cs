using Samsun.SGamma.StationNode.Features.ProcessLog;
using Samsun.SGamma.StationNode.Features.ProcessLog.State;
using Samsun.SGamma.StationNode.Infrastructure.Logging;

namespace Samsun.SGamma.StationNode.Application.Runtime
{
    /// <summary>
    /// 运行时重置编排默认实现：集中清理日志缓存（LogWriteManager）与流程静态缓存（ProcessLogNodeStatement）。
    /// 依赖方向：Bootstrap → RuntimeResetCoordinator → { Infrastructure/Logging , Features/ProcessLog }。
    /// </summary>
    internal sealed class RuntimeResetCoordinator : IRuntimeResetCoordinator
    {
        /// <inheritdoc/>
        public void Reset()
        {
            LogWriteManager.Instance.ClearLogCache();
            ProcessLogNodeStatement.ClearStaticCache();
        }
    }
}
namespace Samsun.SGamma.StationNode.Application.Runtime
{
    /// <summary>
    /// 运行时重置编排接口：流程 Reset / 复位时统一清理日志缓存与流程静态状态。
    /// 用于解除 Infrastructure（LogWriteManager）对 Feature（ProcessLogNodeStatement）的反向依赖，
    /// 由 Bootstrap 在 Reset 事件中调用。
    /// </summary>
    public interface IRuntimeResetCoordinator
    {
        /// <summary>执行完整重置：清理日志缓存、流程日志静态缓存等跨执行状态。</summary>
        void Reset();
    }
}
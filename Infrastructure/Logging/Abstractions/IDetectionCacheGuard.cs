namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions
{
    /// <summary>
    /// 检测事件缓存清理下行接口。用于解耦 <see cref="TriggerLogTracker"/> 与 <see cref="DetectionEventStore"/>：
    /// 触发日志在"重新Start / 首次触发"时需清除上一轮检测事件缓存以避免 CT 累加，依赖本接口，而非依赖具体存储类型。
    /// 实现方为 <see cref="DetectionEventStore"/>。
    /// </summary>
    internal interface IDetectionCacheGuard
    {
        /// <summary>
        /// 清空指定工位、指定检测名的上一轮检测事件缓存（原子替换为空数组）。
        /// 返回被清空事件的旧数量；若无事件可清（缓存为空或不存在）则返回 0。
        /// </summary>
        int ClearCachedEventsFor(string station, string detection);
    }
}
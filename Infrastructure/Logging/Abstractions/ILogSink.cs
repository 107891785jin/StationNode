using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Writers;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions
{
    /// <summary>
    /// 日志下发下行接口。所有组件需要写日志时依赖本接口，而非具体的 <see cref="LogWriteManager"/>。
    /// 依赖方向：组件 → ILogSink（向下）；实现方为 LogWriteManager（Facade）→ 各组件（向下）。无环。
    /// </summary>
    internal interface ILogSink
    {
        /// <summary>
        /// 完整入队路径：nil 校验 + 流程日志缓冲拦截 + 计入待写入计数 + 阈值告警。
        /// 等价于原 <see cref="LogWriteManager.EnqueueTextLogWrite(LogWriteRequest)"/> 的语义。
        /// </summary>
        void Enqueue(LogWriteRequest request);

        /// <summary>
        /// 直接路由入队到分片队列，不做缓冲拦截、不再累加待写入计数、不触发阈值告警。
        /// 用于：流程日志缓冲刷盘（条目已在缓冲入队时计数）、时间日志生成（保持原不入队计数的行为）。
        /// </summary>
        void EnqueueDirect(LogWriteTask task);

        /// <summary>
        /// 累加待写入条目计数，并自动触发阈值告警检查。
        /// </summary>
        void AddPendingEntryCount(int delta);

        /// <summary>
        /// 待写入文本日志条目总数。
        /// </summary>
        long PendingTextLogEntryCount { get; }
    }
}
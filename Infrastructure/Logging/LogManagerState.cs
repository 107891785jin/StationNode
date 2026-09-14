namespace Samsun.SGamma.StationNode.Infrastructure.Logging
{
    /// <summary>
    /// 日志管理器生命周期状态。
    /// 用于在 Stop 期间禁止普通日志继续入队，避免最后一条日志进入已无消费者的队列。
    /// </summary>
    internal enum LogManagerState
    {
        Stopped = 0,
        Running = 1,
        Stopping = 2
    }
}
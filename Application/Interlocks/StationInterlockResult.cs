namespace Samsun.SGamma.StationNode.Application.Interlocks
{
    /// <summary>
    /// 工位互斥（卡控）结果状态。
    /// </summary>
    public enum StationInterlockStatus
    {
        /// <summary>非 MQ 工位或无需卡控</summary>
        NotRequired,

        /// <summary>被卡阶段已完成（!=1），允许进入</summary>
        Passed,

        /// <summary>被卡阶段一直为 1 直到超时</summary>
        Timeout,

        /// <summary>卡控被取消</summary>
        Cancelled,

        /// <summary>卡控过程异常</summary>
        Error
    }

    /// <summary>
    /// 工位互斥（卡控）结果：携带结果状态、被卡阶段工位与等待时长等上下文。
    /// </summary>
    /// <param name="Status">结果状态</param>
    /// <param name="BlockedStation">被卡阶段工位名；无卡控时为 null</param>
    /// <param name="WaitMilliseconds">卡控等待时长（毫秒），未发生轮询时返回 0</param>
    /// <param name="Message">面向用户的结果描述；成功且无异常时通常为 null</param>
    public sealed record StationInterlockResult(
        StationInterlockStatus Status,
        string BlockedStation,
        long WaitMilliseconds,
        string Message = null);
}
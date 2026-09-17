using System;

namespace Samsun.SGamma.StationNode.Runtime.Abstractions
{
    /// <summary>
    /// 时钟抽象：为日志/卡控等组件提供可注入的时间来源，便于测试与统一替换。
    /// 默认实现 <see cref="Samsun.SGamma.StationNode.Runtime.SGamma.SystemClock"/>。
    /// </summary>
    public interface IClock
    {
        /// <summary>当前本地时间</summary>
        DateTime Now { get; }

        /// <summary>当前 UTC 时间</summary>
        DateTime UtcNow { get; }

        /// <summary>自系统启动以来的毫秒数（单调时钟，适合计时/超时）</summary>
        long TickCount64 { get; }
    }
}
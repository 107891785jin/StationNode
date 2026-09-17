using Samsun.SGamma.StationNode.Runtime.Abstractions;
using System;

namespace Samsun.SGamma.StationNode.Runtime.SGamma
{
    /// <summary>
    /// 系统时钟默认实现：直接读取系统时间（文档 §34 推荐实现）。
    /// </summary>
    public sealed class SystemClock : IClock
    {
        public DateTime Now => DateTime.Now;

        public DateTime UtcNow => DateTime.UtcNow;

        public long TickCount64 => Environment.TickCount64;
    }
}
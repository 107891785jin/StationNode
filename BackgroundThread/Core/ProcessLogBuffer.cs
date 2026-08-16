using Samsun.SGamma.StationNode.BackgroundThread.Models;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.BackgroundThread
{
    /// <summary>
    /// 流程日志缓冲区条目
    /// </summary>
    internal sealed class ProcessLogBuffer
    {
        public readonly List<LogEntryWithTime> Entries = new();
        public string OutputRootDirectory = string.Empty;
        public DateTime LastAddTimeUtc = DateTime.MinValue;
    }
}

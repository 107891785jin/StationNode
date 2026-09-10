using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Buffering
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

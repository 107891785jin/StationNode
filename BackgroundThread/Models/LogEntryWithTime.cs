using System;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models
{
    /// <summary>
    /// 带时间戳的日志条目（内部使用，经过规范化后的条目）
    /// </summary>
    internal class LogEntryWithTime
    {
        public DateTime Time { get; }
        public string Content { get; }
        public bool SkipTimeStamp { get; }
        public int SortOrder { get; set; }

        public LogEntryWithTime(DateTime time, string content, bool skipTimeStamp = false)
        {
            Time = time;
            Content = content;
            SkipTimeStamp = skipTimeStamp;

        }
    }
}

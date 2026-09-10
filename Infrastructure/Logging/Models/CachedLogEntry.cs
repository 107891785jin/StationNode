using System;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// 缓存的流程日志条目（时间 + 内容）
    /// </summary>
    public class CachedLogEntry
    {
        public DateTime Time { get; set; }
        public string Content { get; set; } = string.Empty;
    }
}

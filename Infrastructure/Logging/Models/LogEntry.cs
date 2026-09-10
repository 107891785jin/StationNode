namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// 文本日志行
    /// </summary>
    public class LogEntry
    {
        /// <summary>
        /// 时间点
        /// </summary>
        public DateTime TimeValue { get; set; }

        /// <summary>
        /// 日志内容
        /// </summary>
        public string Content { get; set; } = string.Empty;

        /// <summary>
        /// 是否跳过时间戳前缀（用于缩进的附属行，如保存配置信息）
        /// </summary>
        public bool SkipTimeStamp { get; set; }
    }
}

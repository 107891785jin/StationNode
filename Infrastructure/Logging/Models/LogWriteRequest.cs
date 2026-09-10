using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// 文本日志写入请求
    /// </summary>
    public class LogWriteRequest
    {
        /// <summary>
        /// 日志根目录
        /// </summary>
        public string OutputRootDirectory { get; set; } = LogElementNodeHelper.LogRootDirectory;

        /// <summary>
        /// 工位名称
        /// </summary>
        public string StationName { get; set; } = "默认工位";

        /// <summary>
        /// 日志类型
        /// </summary>
        public string LogType { get; set; } = LogTypeNames.ProcessLog;

        /// <summary>
        /// 检测名称（仅检测类日志有值，用于构建子目录 [工位]《检测名》）
        /// </summary>
        public string DetectionName { get; set; } = string.Empty;

        /// <summary>
        /// 日志行集合
        /// </summary>
        public IList<LogEntry> Entries { get; set; } = new List<LogEntry>();
    }
}

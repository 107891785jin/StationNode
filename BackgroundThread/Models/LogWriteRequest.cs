using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using System.Collections.Generic;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models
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
        public string LogType { get; set; } = "流程日志";

        /// <summary>
        /// 检测名称（仅检测类日志有值，用于构建子目录 [工位]《检测名》）
        /// </summary>
        public string DetectionName { get; set; } = string.Empty;

        /// <summary>
        /// 日志行集合
        /// </summary>
        public IList<LogEntry> Entries { get; set; } = new List<LogEntry>();

    }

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

using System;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// Excel 写入请求
    /// </summary>
    public class TimeIntervalExcelWriteRequest
    {
        /// <summary>
        /// 输出目录
        /// </summary>
        public string OutputDirectory { get; set; } = string.Empty;

        /// <summary>
        /// 文件名前缀
        /// </summary>
        public string FileNamePrefix { get; set; } = "TimeInterval";

        /// <summary>
        /// 请求创建时间
        /// </summary>
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        /// <summary>
        /// 写入区间数据
        /// </summary>
        public IList<TimeIntervalExcelWriteInterval> Rows { get; set; } = new List<TimeIntervalExcelWriteInterval>();  
    }
}

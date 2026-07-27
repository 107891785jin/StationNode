using System;
using System.Collections.Generic;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models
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

    /// <summary>
    /// Excel 写入区间数据
    /// </summary>
    public class TimeIntervalExcelWriteInterval
    {

        /// <summary>
        /// 执行顺序
        /// </summary>
        public int Sequence { get; set; }

        /// <summary>
        /// 起始时间标签
        /// </summary>
        public string StartTimeLabel { get; set; } = string.Empty;


        /// <summary>
        /// 起始时间显示内容
        /// </summary>
        public string StartTimeContent { get; set; } = string.Empty;

        /// <summary>
        /// 起始时间值
        /// </summary>
        public DateTime StartTimeValue { get; set; }

        /// <summary>
        /// 结束时间标签
        /// </summary>
        public string EndTimeLabel { get; set; } = string.Empty;

        /// <summary>
        /// 结束时间显示内容
        /// </summary>
        public string EndTimeContent { get; set; } = string.Empty;

        /// <summary>
        /// 结束时间值
        /// </summary>
        public DateTime EndTimeValue { get; set; }

        /// <summary>
        /// 时间间隔毫秒数
        /// </summary>
        public double IntervalMilliseconds { get; set; }

        /// <summary>
        /// 间隔显示文本
        /// </summary>
        public string IntervalText { get; set; } = string.Empty;
    }
}

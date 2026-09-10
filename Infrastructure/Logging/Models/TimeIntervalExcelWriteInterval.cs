using System;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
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

using System;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// 检测事件类型
    /// </summary>
    public enum DetectionEventType
    {
        /// <summary>图像接收触发事件</summary>
        Trigger,

        /// <summary>阶段开始事件</summary>
        StageStart,

        /// <summary>阶段结束事件</summary>
        StageEnd
    }

    /// <summary>
    /// 检测事件：统一记录触发时间与阶段开始/结束时间，用于检测日志生成
    /// </summary>
    public class DetectionEvent
    {
        /// <summary>事件发生时间</summary>
        public DateTime Time { get; set; }

        /// <summary>事件类型</summary>
        public DetectionEventType Type { get; set; }

        /// <summary>阶段配对索引（同一检测流程内按执行顺序递增，0/1为第1对，2/3为第2对...）</summary>
        public int PairIndex { get; set; }

        /// <summary>阶段名称（如"阶段1"），仅阶段事件有值</summary>
        public string StageName { get; set; } = string.Empty;
    }
}

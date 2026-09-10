namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// 阶段配对：开始事件与结束事件的组合，用于计算阶段耗时
    /// </summary>
    public class StagePair
    {
        /// <summary>阶段开始事件</summary>
        public DetectionEvent Start { get; set; }

        /// <summary>阶段结束事件</summary>
        public DetectionEvent End { get; set; }

        /// <summary>阶段名称</summary>
        public string StageName => Start?.StageName ?? string.Empty;

        /// <summary>阶段耗时（结束 - 开始），结束缺失时返回 null</summary>
        public TimeSpan? Duration => End != null && Start != null ? End.Time - Start.Time : null;

        /// <summary>是否为结果节点配对（最后两次配对，不参与耗时统计）</summary>
        public bool IsLastPair { get; set; }
    }
}

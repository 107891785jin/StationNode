namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// 耗时段统计
    /// </summary>
    public class TimingSegmentStats
    {
        /// <summary>起始节点名</summary>
        public string FromNode { get; set; }
        /// <summary>结束节点名</summary>
        public string ToNode { get; set; }
        /// <summary>最小值（毫秒）</summary>
        public double Min { get; set; } = double.MaxValue;
        /// <summary>最大值（毫秒）</summary>
        public double Max { get; set; } = double.MinValue;
        /// <summary>总和（毫秒）</summary>
        public double Sum { get; set; }
        /// <summary>记录次数</summary>
        public int Count { get; set; }
    }
}

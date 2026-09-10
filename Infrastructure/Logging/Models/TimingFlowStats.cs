using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// 耗时流程统计
    /// </summary>
    public class TimingFlowStats
    {
        /// <summary>执行次数</summary>
        public int ExecutionCount { get; set; }
        /// <summary>各段统计（按段索引）</summary>
        public Dictionary<int, TimingSegmentStats> Segments { get; } = new();
    }
}

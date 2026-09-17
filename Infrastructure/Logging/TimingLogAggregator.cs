using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using System;
using System.Collections.Generic;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging
{
    /// <summary>
    /// 耗时节点缓存 + 耗时统计聚合组件。无日志下发，不依赖 ILogSink。
    /// </summary>
    internal sealed class TimingLogAggregator
    {
        /// <summary>耗时节点缓存：缓存键 → (节点名, 执行时间) 列表。</summary>
        private readonly Dictionary<string, List<(string NodeName, DateTime Time)>> _timingNodeCache = new();

        /// <summary>耗时统计缓存：流程名 → (执行次数, 各段统计)。</summary>
        private readonly Dictionary<string, TimingFlowStats> _timingStats = new();

        /// <summary>耗时节点缓存锁：保护 _timingNodeCache。</summary>
        private readonly object _timingNodeCacheLock = new();

        /// <summary>耗时统计锁：保护 _timingStats。</summary>
        private readonly object _timingStatsLock = new();

        /// <summary>
        /// 缓存耗时节点执行记录。
        /// </summary>
        public void CacheTimingNode(string cacheKey, string nodeName, DateTime time)
        {
            lock (_timingNodeCacheLock)
            {
                if (!_timingNodeCache.ContainsKey(cacheKey))
                    _timingNodeCache[cacheKey] = new List<(string, DateTime)>();

                _timingNodeCache[cacheKey].Add((nodeName, time));
            }
        }

        /// <summary>
        /// 获取上一个耗时节点的执行记录。
        /// </summary>
        public (string NodeName, DateTime Time)? GetPreviousTimingNode(string cacheKey)
        {
            lock (_timingNodeCacheLock)
            {
                if (!_timingNodeCache.TryGetValue(cacheKey, out var list) || list.Count < 2)
                    return null;

                return list[list.Count - 2];
            }
        }

        /// <summary>
        /// 清理指定缓存键的耗时节点记录。
        /// </summary>
        public void ClearTimingNodes(string cacheKey)
        {
            lock (_timingNodeCacheLock)
            {
                _timingNodeCache.Remove(cacheKey);
            }
        }

        /// <summary>
        /// 记录耗时段统计。
        /// </summary>
        public void RecordTimingSegment(string flowKey, int segmentIndex, string fromNode, string toNode, double ms)
        {
            lock (_timingStatsLock)
            {
                if (!_timingStats.TryGetValue(flowKey, out var stats))
                {
                    stats = new TimingFlowStats();
                    _timingStats[flowKey] = stats;
                }

                if (!stats.Segments.TryGetValue(segmentIndex, out var seg))
                {
                    seg = new TimingSegmentStats { FromNode = fromNode, ToNode = toNode };
                    stats.Segments[segmentIndex] = seg;
                }

                seg.Min = Math.Min(seg.Min, ms);
                seg.Max = Math.Max(seg.Max, ms);
                seg.Sum += ms;
                seg.Count++;
            }
        }

        /// <summary>
        /// 递增执行计数并返回新值。
        /// </summary>
        public int IncrementTimingExecutionCount(string flowKey)
        {
            lock (_timingStatsLock)
            {
                if (!_timingStats.TryGetValue(flowKey, out var stats))
                {
                    stats = new TimingFlowStats();
                    _timingStats[flowKey] = stats;
                }
                stats.ExecutionCount++;
                return stats.ExecutionCount;
            }
        }

        /// <summary>
        /// 获取耗时统计数据。
        /// </summary>
        public TimingFlowStats GetTimingStats(string flowKey)
        {
            lock (_timingStatsLock)
            {
                if (!_timingStats.TryGetValue(flowKey, out var stats))
                    return null;
                return stats;
            }
        }

        /// <summary>
        /// 重置耗时统计。
        /// </summary>
        public void ResetTimingStats(string flowKey)
        {
            lock (_timingStatsLock)
            {
                _timingStats.Remove(flowKey);
            }
        }

        /// <summary>
        /// 清空耗时节点缓存与耗时统计（ClearLogCache 使用）。
        /// </summary>
        public void ClearCache()
        {
            lock (_timingNodeCacheLock)
            {
                _timingNodeCache.Clear();
            }
            lock (_timingStatsLock)
            {
                _timingStats.Clear();
            }
        }
    }
}
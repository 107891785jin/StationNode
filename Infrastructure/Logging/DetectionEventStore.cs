using Samsun.SGamma.StationNode.Application.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Generation;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Runtime.Abstractions;
using Samsun.SGamma.StationNode.Runtime.SGamma;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging
{
    /// <summary>
    /// 检测事件存储 + 检测日志/相机 CT 生成组件。
    /// 三层结构（工位 → 检测名 → 事件不可变数组），读写完全无锁（并发字典 + 不可变数组原子替换）。
    /// 实现 <see cref="ITriggerLogSupport"/> 与 <see cref="ICameraCTProvider"/>，供触发日志追踪与时间日志生成解耦调用。
    /// </summary>
    internal sealed class DetectionEventStore : ITriggerLogSupport, ICameraCTProvider
    {
        /// <summary>单检测名事件缓存容量上限。</summary>
        private const int MaxDetectionEventsPerDetection = 1000;

        /// <summary>检测事件缓存：工位 → 检测名 → 事件不可变数组。</summary>
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, ImmutableArray<DetectionEvent>>> _detectionLogCache = new();

        /// <summary>各工位当前轮次的各检测相机CT值：工位 →（检测名 → 算法阶段CT, 结果阶段CT）。</summary>
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, (double AlgoCT, double ResultCT)>> _perCameraCTCache = new();

        private readonly ILogSink _sink;
        private readonly IClock _clock;
        private readonly ILogPathProvider _logPathProvider;

        internal DetectionEventStore(ILogSink sink, IClock clock = null, ILogPathProvider logPathProvider = null)
        {
            _sink = sink;
            _clock = clock ?? new SystemClock();
            _logPathProvider = logPathProvider ?? new LogPathProvider();
        }

        /// <summary>
        /// 缓存检测事件，按工位 → 检测名 → 事件不可变数组三层结构存储。
        /// 使用并发字典+不可变数组，写入通过 AddOrUpdate 原子替换，无需加锁。
        /// </summary>
        public void CacheDetectionEvent(DetectionContext ctx, List<DetectionEvent> events)
        {
            if (ctx == null || events == null || events.Count == 0)
                return;

            var byDetection = _detectionLogCache.GetOrAdd(ctx.StationName, _ => new ConcurrentDictionary<string, ImmutableArray<DetectionEvent>>());

            byDetection.AddOrUpdate(
                ctx.DetectionName,
                _ => ImmutableArray.Create(events.ToArray()),
                (_, existing) =>
                {
                    var newList = existing.AddRange(events);
                    if (newList.Length > MaxDetectionEventsPerDetection)
                    {
                        var removeCount = newList.Length - MaxDetectionEventsPerDetection;
                        newList = newList.RemoveRange(0, removeCount);
                        BackgroundThreadLog.Warning($"[DetectionLogGenerator] 检测事件缓存超过上限，已丢弃最旧事件: 工位={ctx.StationName}, 检测={ctx.DetectionName}, 丢弃={removeCount}, 保留={newList.Length}");
                    }
                    return newList;
                });
        }

        /// <summary>
        /// 生成并入队完整的检测日志（结果节点执行后调用）。
        /// 基于缓存事件统一排序生成，确保触发条目与算法阶段/结果阶段按时间正确交错，避免实时写入导致的乱序。
        /// </summary>
        public void GenerateAndEnqueueDetectionLog(string station, string detection, DateTime startTime, DateTime endTime)
        {
            if (!_detectionLogCache.TryGetValue(station, out var byDetection) ||
                !byDetection.TryGetValue(detection, out var events))
                return;

            // 在清除缓存前计算并保存该检测相机的CT值（使用结果阶段结束时间）
            ComputeAndCacheCameraCT(station, detection, endTime);

            try
            {
                var content = DetectionLogGenerator.GenerateDetectionLog(events, station, detection, startTime, endTime);
                if (!string.IsNullOrWhiteSpace(content))
                {
                    var request = new LogWriteRequest
                    {
                        OutputRootDirectory = _logPathProvider.RootDirectory,
                        StationName = station,
                        LogType = LogTypeNames.DetectionLog,
                        DetectionName = detection,
                        Entries = new List<LogEntry>
                        {
                            new LogEntry { TimeValue = _clock.Now, Content = content, SkipTimeStamp = true }
                        }
                    };
                    _sink.Enqueue(request);
                }
            }
            catch (Exception ex)
            {
                BackgroundThreadLog.Error($"[DetectionLogGenerator] 生成检测日志异常: 工位={station}, 检测={detection}", ex);
            }

            // 清除该检测的事件缓存（原子移除）
            byDetection.TryRemove(detection, out _);

            // 加固：外层工位键为空时移除，避免该工位被删除后残留空外层键造成缓存累积
            if (byDetection.IsEmpty)
                _detectionLogCache.TryRemove(station, out _);
        }

        /// <summary>
        /// 计算并保存指定检测相机的CT值（在该检测结果阶段结束时调用）。
        /// 算法阶段CT = 各算法阶段耗时之和（不含结果阶段）；结果阶段CT = 结果阶段开始到结果阶段结束的耗时。
        /// 并发字典+不可变数组，读取和写入均无锁。
        /// </summary>
        public void ComputeAndCacheCameraCT(string station, string detection, DateTime resultEndTime)
        {
            if (!_detectionLogCache.TryGetValue(station, out var byDetection) ||
                !byDetection.TryGetValue(detection, out var events))
                return;

            var stationCTs = _perCameraCTCache.GetOrAdd(station, _ => new ConcurrentDictionary<string, (double AlgoCT, double ResultCT)>());

            var starts = events.Where(e => e.Type == DetectionEventType.StageStart).OrderBy(e => e.PairIndex).ToList();
            double algoCT = 0;
            double resultCT = 0;

            for (int i = 0; i < starts.Count; i++)
            {
                var start = starts[i];
                var end = events.FirstOrDefault(ev => ev.Type == DetectionEventType.StageEnd && ev.PairIndex == start.PairIndex + 1);

                // 最后一个 StageStart 为结果阶段开始
                if (i == starts.Count - 1)
                {
                    // 结果阶段CT = 结果阶段结束时间 - 结果阶段开始时间（优先用缓存 StageEnd，缺失时用传入的 resultEndTime）
                    var actualEnd = end?.Time ?? resultEndTime;
                    resultCT = (actualEnd - start.Time).TotalMilliseconds;
                }
                else
                {
                    // 算法阶段CT = 各算法阶段耗时之和
                    if (end != null)
                        algoCT += (end.Time - start.Time).TotalMilliseconds;
                }
            }

            stationCTs[detection] = (algoCT, resultCT);
        }

        /// <summary>
        /// 获取缓存中的阶段开始事件（用于配对计算阶段耗时）。读取完全无锁。
        /// </summary>
        public DetectionEvent GetStageStartEvent(string station, string detection, int pairIndex)
        {
            if (_detectionLogCache.TryGetValue(station, out var byDetection) &&
                byDetection.TryGetValue(detection, out var events))
            {
                return events.FirstOrDefault(e =>
                    e.Type == DetectionEventType.StageStart && e.PairIndex == pairIndex);
            }
            return null;
        }

        /// <summary>
        /// 获取缓存中该检测的所有阶段配对（开始+结束），按 PairIndex 排序。读取完全无锁。
        /// </summary>
        public List<(DetectionEvent Start, DetectionEvent End)> GetAllStagePairs(string station, string detection)
        {
            if (!_detectionLogCache.TryGetValue(station, out var byDetection) ||
                !byDetection.TryGetValue(detection, out var events))
                return new List<(DetectionEvent, DetectionEvent)>();

            var starts = events.Where(e => e.Type == DetectionEventType.StageStart).OrderBy(e => e.PairIndex).ToList();
            var pairs = new List<(DetectionEvent, DetectionEvent)>();
            foreach (var s in starts)
            {
                var e = events.FirstOrDefault(ev => ev.Type == DetectionEventType.StageEnd && ev.PairIndex == s.PairIndex + 1);
                pairs.Add((s, e));
            }
            return pairs;
        }

        /// <summary>
        /// 获取缓存中该工位该检测名的所有触发时间。读取完全无锁。
        /// </summary>
        public List<DateTime> GetAllTriggerTimes(string station, string detection)
        {
            if (_detectionLogCache.TryGetValue(station, out var byDetection) &&
                byDetection.TryGetValue(detection, out var events))
            {
                return events
                    .Where(e => e.Type == DetectionEventType.Trigger)
                    .Select(e => e.Time)
                    .OrderBy(t => t)
                    .ToList();
            }
            return new List<DateTime>();
        }

        /// <summary>
        /// 获取指定工位当前轮次的各检测相机CT值（拷贝返回，读取无锁）。
        /// </summary>
        public Dictionary<string, (double AlgoCT, double ResultCT)> GetCameraCTCache(string station)
        {
            if (_perCameraCTCache.TryGetValue(station, out var cts))
                return new Dictionary<string, (double, double)>(cts);
            return new Dictionary<string, (double, double)>();
        }

        /// <summary>
        /// 清除指定工位的相机CT缓存（原子移除，无需加锁）。
        /// </summary>
        public void ClearCameraCTCache(string station)
        {
            _perCameraCTCache.TryRemove(station, out _);
        }

        /// <summary>
        /// 清空指定工位、指定检测名的检测事件缓存（原子替换为空数组）。供触发日志重置旧轮次数据使用。
        /// 返回被清空事件的旧数量；无数据可清时返回 0。
        /// </summary>
        public int ClearCachedEventsFor(string station, string detection)
        {
            if (_detectionLogCache.TryGetValue(station, out var byDetection) &&
                byDetection.TryGetValue(detection, out var existing) && !existing.IsDefaultOrEmpty)
            {
                int oldCount = existing.Length;
                byDetection[detection] = ImmutableArray<DetectionEvent>.Empty;
                return oldCount;
            }
            return 0;
        }

        /// <summary>
        /// 清空检测事件缓存与相机CT缓存（ClearLogCache 使用）。
        /// </summary>
        public void ClearCache()
        {
            _detectionLogCache.Clear();
            _perCameraCTCache.Clear();
        }
    }
}
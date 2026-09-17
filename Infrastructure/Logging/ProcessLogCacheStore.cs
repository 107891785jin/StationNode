using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Generation;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Writers;
using System;
using System.Collections.Generic;
using System.Linq;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging
{
    /// <summary>
    /// 流程日志缓存 + 时间日志生成组件。
    /// 按工位缓存流程日志条目，检测到"-----End"时生成时间日志并直接入队写入，同时维护各工位上一轮 End 时间用于计算间隔 CT。
    /// </summary>
    internal sealed class ProcessLogCacheStore
    {
        /// <summary>单工位流程日志缓存容量上限，避免缺失 End 时缓存无限增长。</summary>
        private const int MaxProcessLogCacheEntriesPerStation = 2000;

        /// <summary>流程日志缓存：按工位名缓存条目，检测到 -----End 时生成时间日志。</summary>
        private readonly Dictionary<string, List<CachedLogEntry>> _processLogCache = new();

        /// <summary>各工位上一轮的 End 时间，用于计算间隔CT（上次End → 当前Start）。</summary>
        private readonly Dictionary<string, DateTime> _lastEndTimePerStation = new();

        /// <summary>流程日志缓存锁：保护 _processLogCache 与 _lastEndTimePerStation。</summary>
        private readonly object _processLogCacheLock = new();

        private readonly ILogSink _sink;
        private readonly ICameraCTProvider _cameraCTProvider;

        public ProcessLogCacheStore(ILogSink sink, ICameraCTProvider cameraCTProvider)
        {
            _sink = sink;
            _cameraCTProvider = cameraCTProvider;
        }

        /// <summary>
        /// 缓存流程日志条目，检测到 -----End 时生成时间日志并入队写入。
        /// 按轮次分割批次：当一次刷盘批次中同时包含上一轮的 -----End 和下一轮的 -----Start 时，
        /// 先处理上一轮（生成时间日志并清缓存），再处理下一轮，避免数据混淆。
        /// </summary>
        internal void CacheProcessLogAndGenerateTimeLog(string stationName, string outputRootDirectory, List<LogEntryWithTime> entries)
        {
            lock (_processLogCacheLock)
            {
                // 按轮次分割批次：以 -----Start 为分界点，将一次批次拆分为多个独立轮次的条目组
                var segments = SplitEntriesByRound(entries);

                foreach (var segment in segments)
                {
                    ProcessSingleRoundEntries(stationName, outputRootDirectory, segment);
                }
            }
        }

        /// <summary>
        /// 将一次刷盘批次的条目按轮次分割：每个 -----Start 开启一个新轮次。
        /// 如果条目中没有 -----Start，则视为同一轮次。
        /// </summary>
        private static List<List<LogEntryWithTime>> SplitEntriesByRound(List<LogEntryWithTime> entries)
        {
            var segments = new List<List<LogEntryWithTime>>();
            var currentSegment = new List<LogEntryWithTime>();

            foreach (var entry in entries)
            {
                var content = entry.Content ?? string.Empty;
                var isStart = content.Contains("-----Start");

                // 遇到新的 -----Start：结束当前段（非空时），开启新段
                if (isStart && currentSegment.Count > 0)
                {
                    segments.Add(currentSegment);
                    currentSegment = new List<LogEntryWithTime>();
                }

                currentSegment.Add(entry);
            }

            if (currentSegment.Count > 0)
                segments.Add(currentSegment);

            return segments;
        }

        /// <summary>
        /// 处理单轮流程日志条目：追加到缓存，检测 -----End 时生成时间日志。
        /// </summary>
        private void ProcessSingleRoundEntries(string stationName, string outputRootDirectory, List<LogEntryWithTime> entries)
        {
            if (!_processLogCache.TryGetValue(stationName, out var cache))
            {
                cache = new List<CachedLogEntry>();
                _processLogCache[stationName] = cache;
            }

            var hasStart = entries.Any(e => e.Content?.Contains("-----Start") == true);
            if (hasStart)
            {
                if (cache.Count > 0)
                {
                    BackgroundThreadLog.Warning($"[TimeLogGenerator] 检测到新Start但上一轮未End，清理旧流程缓存: 工位={stationName}, 旧条目数={cache.Count}");
                    cache.Clear();
                }
            }

            // 追加到缓存
            foreach (var entry in entries)
            {
                cache.Add(new CachedLogEntry
                {
                    Time = entry.Time,
                    Content = entry.Content ?? string.Empty
                });
            }

            TrimProcessLogCacheIfNeeded(stationName, cache);

            // 检测 -----End，触发时间日志生成
            var hasEnd = entries.Any(e => e.Content?.Contains("-----End") == true);
            if (hasEnd)
            {
                // 流程日志或检测日志禁用时不生成时间日志
                var paramModel = StartUp.ParamModel;
                if (paramModel != null && (!paramModel.ProcessLogEnabled || !paramModel.DetectionLogEnabled))
                {
                    BackgroundThreadLog.Info($"[TimeLogGenerator] 流程日志或检测日志已禁用，跳过时间日志生成: 工位={stationName}");
                    _processLogCache.Remove(stationName);
                }
                // 触发异常时不生成时间日志
                else if (cache.Any(e => e.Content?.Contains("触发状态：异常") == true))
                {
                    BackgroundThreadLog.Info($"[TimeLogGenerator] 触发异常，跳过时间日志生成: 工位={stationName}");
                    _processLogCache.Remove(stationName);
                }
                else
                {
                    try
                    {
                        // 获取上一轮 End 时间（用于计算间隔CT）
                        DateTime? previousEndTime = _lastEndTimePerStation.TryGetValue(stationName, out var prevEnd)
                            ? prevEnd : null;

                        // 获取各检测相机CT值（在检测缓存清除前已保存）
                        var cameraCTs = _cameraCTProvider.GetCameraCTCache(stationName);

                        var timeLogEntries = TimeLogGenerator.Generate(cache, stationName, previousEndTime, cameraCTs);

                        // 更新上一轮 End 时间（使用当前轮次的 End 时间）
                        var endEntry = cache.FirstOrDefault(e => e.Content?.Contains("-----End") == true);
                        if (endEntry != null)
                            _lastEndTimePerStation[stationName] = endEntry.Time;

                        // 清除相机CT缓存
                        _cameraCTProvider.ClearCameraCTCache(stationName);

                        // 清除本轮的 MQ 卡控等待时长缓存
                        LogWriteManager.Instance.ClearMqWaitTime(stationName);

                        var timeLogRequest = new LogWriteRequest
                        {
                            OutputRootDirectory = outputRootDirectory,
                            StationName = stationName,
                            LogType = "时间日志",
                            Entries = timeLogEntries
                        };
                        var task = new TextLogWriteTask(timeLogRequest);
                        _sink.EnqueueDirect(task);
                        BackgroundThreadLog.Info($"[TimeLogGenerator] 时间日志已生成并入队: 工位={stationName}, 缓存条目数={cache.Count}");
                    }
                    catch (Exception ex)
                    {
                        BackgroundThreadLog.Error($"[TimeLogGenerator] 生成时间日志异常: 工位={stationName}", ex);
                    }
                    finally
                    {
                        _processLogCache.Remove(stationName);
                    }
                }
            }
        }

        /// <summary>
        /// 限制单工位流程日志缓存容量，避免缺失End时缓存无限增长。
        /// </summary>
        private static void TrimProcessLogCacheIfNeeded(string stationName, List<CachedLogEntry> cache)
        {
            if (cache.Count <= MaxProcessLogCacheEntriesPerStation)
                return;

            var removeCount = cache.Count - MaxProcessLogCacheEntriesPerStation;
            cache.RemoveRange(0, removeCount);
            BackgroundThreadLog.Warning($"[TimeLogGenerator] 流程日志缓存超过上限，已丢弃最旧条目: 工位={stationName}, 丢弃={removeCount}, 保留={cache.Count}");
        }

        /// <summary>
        /// 清空流程日志缓存与上一轮 End 时间（ClearLogCache 使用）。
        /// </summary>
        public void ClearCache()
        {
            lock (_processLogCacheLock)
            {
                _processLogCache.Clear();
                _lastEndTimePerStation.Clear();
            }
        }
    }
}
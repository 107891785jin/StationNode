using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Writers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Bootstrap;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Buffering
{
    /// <summary>
    /// 流程日志缓冲排序组件：按工位分组缓冲检测相关流程日志条目，写入前按时间戳排序，解决多相机并发导致的时序错乱。
    /// 滑动窗口策略：count &gt;= MaxSize 立即刷盘；50ms 内有新条目则重置定时器，超时自动刷盘。
    /// </summary>
    internal sealed class ProcessLogBufferCoordinator
    {
        private const int ProcessLogBufferMaxSize = 50;
        private const int ProcessLogBufferFlushIntervalMs = 100;

        private readonly Dictionary<string, ProcessLogBuffer> _processLogBuffers = new();
        private readonly object _processLogBufferLock = new();
        private System.Threading.Timer? _processLogBufferTimer;
        private int _bufferSortOrderCounter;

        private readonly ILogSink _sink;
        private readonly Func<DateTime> _utcNow;

        internal ProcessLogBufferCoordinator(ILogSink sink, Func<DateTime>? utcNow = null)
        {
            _sink = sink;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        /// <summary>
        /// 将流程日志条目加入缓冲区（按工位分组，滑动窗口排序后批量写入）。
        /// 已计入待写入条目计数（在缓冲入队时），刷盘时经 ILogSink.EnqueueDirect 不再重复计数。
        /// </summary>
        public void BufferProcessLogEntries(LogWriteRequest request)
        {
            if (request.Entries == null || request.Entries.Count == 0)
                return;

            // 流程日志总开关已关闭：丢弃新条目，避免入队后仍被刷盘落盘（关闭开关后的首次执行不再产生任何流程日志）
            if (StartUp.ParamModel != null && !StartUp.ParamModel.ProcessLogEnabled)
            {
                BackgroundThreadLog.Info($"[ProcessLogBuffer] 流程日志已关闭，丢弃缓冲条目: 工位={request.StationName}, 条目数={request.Entries.Count}");
                return;
            }

            var stationName = request.StationName;
            var outputRoot = request.OutputRootDirectory;
            var utcNow = _utcNow();
            int addedCount = 0;
            string? flushStation = null;

            lock (_processLogBufferLock)
            {
                if (!_processLogBuffers.TryGetValue(stationName, out var buffer))
                {
                    buffer = new ProcessLogBuffer { OutputRootDirectory = outputRoot };
                    _processLogBuffers[stationName] = buffer;
                }

                foreach (var entry in request.Entries)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.Content))
                        continue;

                    var normalized = LogFileHelper.NormalizeTextContent(entry.Content);
                    buffer.Entries.Add(new LogEntryWithTime(entry.TimeValue, normalized, entry.SkipTimeStamp)
                    {
                        SortOrder = Interlocked.Increment(ref _bufferSortOrderCounter)
                    });
                    addedCount++;
                }

                buffer.LastAddTimeUtc = utcNow;

                if (buffer.Entries.Count >= ProcessLogBufferMaxSize)
                {
                    flushStation = stationName;
                }
            }

            // 更新待写入计数（用于阈值告警）：仅统计实际入缓冲的有效条目，
            // 与刷盘时 TextLogWriteTask.EntryCount（仅含有效条目）口径一致，避免空白/空条目导致计数漂移。
            _sink.AddPendingEntryCount(addedCount);

            if (flushStation != null)
                FlushProcessLogBuffer(flushStation);

            EnsureBufferTimerStarted();
        }

        /// <summary>
        /// 确保缓冲区定时器已启动（幂等）。
        /// </summary>
        private void EnsureBufferTimerStarted()
        {
            if (_processLogBufferTimer == null)
            {
                lock (_processLogBufferLock)
                {
                    if (_processLogBufferTimer == null)
                    {
                        _processLogBufferTimer = new System.Threading.Timer(
                            OnProcessLogBufferTimer, null,
                            ProcessLogBufferFlushIntervalMs,
                            ProcessLogBufferFlushIntervalMs);
                    }
                }
            }
        }

        /// <summary>
        /// 定时器回调：以当前时钟时间触发超时刷盘判定。
        /// </summary>
        private void OnProcessLogBufferTimer(object? state) => FlushTimedOutStations(_utcNow());

        /// <summary>
        /// 超时刷盘判定：遍历所有缓冲区，将超过刷盘间隔未刷新的缓冲区刷盘。
        /// 独立为 internal 方法以便注入时钟确定性测试（P2：定时器精度不便在单测精确断言）。
        /// </summary>
        internal void FlushTimedOutStations(DateTime utcNow)
        {
            var stationsToFlush = new List<string>();

            lock (_processLogBufferLock)
            {
                foreach (var kvp in _processLogBuffers)
                {
                    if (kvp.Value.Entries.Count > 0 &&
                        (utcNow - kvp.Value.LastAddTimeUtc).TotalMilliseconds >= ProcessLogBufferFlushIntervalMs)
                    {
                        stationsToFlush.Add(kvp.Key);
                    }
                }
            }

            foreach (var station in stationsToFlush)
            {
                FlushProcessLogBuffer(station);
            }
        }

        /// <summary>
        /// 刷盘指定工位的缓冲区：排序 → 封装为单次写入任务 → 直接入队（不重复计数、不做缓冲拦截）。
        /// </summary>
        public void FlushProcessLogBuffer(string stationName)
        {
            List<LogEntryWithTime> entries;
            string outputRootDirectory;

            lock (_processLogBufferLock)
            {
                if (!_processLogBuffers.TryGetValue(stationName, out var buffer) || buffer.Entries.Count == 0)
                    return;

                // 按时间戳排序（同时间戳按入队顺序稳定排序）
                entries = buffer.Entries
                    .OrderBy(e => e.Time)
                    .ThenBy(e => e.SortOrder)
                    .ToList();
                outputRootDirectory = buffer.OutputRootDirectory;
                buffer.Entries.Clear();
                _processLogBuffers.Remove(stationName);
            }

            if (entries.Count == 0)
                return;

            var request = new LogWriteRequest
            {
                OutputRootDirectory = outputRootDirectory,
                StationName = stationName,
                LogType = LogTypeNames.ProcessLog,
                Entries = entries.Select(e => new LogEntry
                {
                    TimeValue = e.Time,
                    Content = e.Content,
                    SkipTimeStamp = e.SkipTimeStamp
                }).ToList()
            };

            // 直接入队 TextLogWriteTask，绕过 Enqueue 的缓冲拦截
            // 注意：条目已在 BufferProcessLogEntries 中计入待写入条目计数，此处不重复计数
            var task = new TextLogWriteTask(request);
            _sink.EnqueueDirect(task);

            BackgroundThreadLog.Info($"[ProcessLogBuffer] 缓冲区刷盘: 工位={stationName}, 条目数={entries.Count}");
        }

        /// <summary>
        /// 刷新所有工位的缓冲区（停止/结束时调用）。
        /// 流程日志开关关闭时丢弃缓冲中的残留条目（不清盘），避免停止/复位时仍落盘一次。
        /// </summary>
        public void FlushAll()
        {
            // 流程日志关闭：丢弃缓冲残留，不再落盘
            if (StartUp.ParamModel != null && !StartUp.ParamModel.ProcessLogEnabled)
            {
                BackgroundThreadLog.Info($"[ProcessLogBuffer] 流程日志已关闭，FlushAll 丢弃缓冲残留: 工位数={_processLogBuffers.Count}");
                ClearBuffers();
                return;
            }

            List<string> stations;

            lock (_processLogBufferLock)
            {
                stations = _processLogBuffers.Keys.ToList();
            }

            foreach (var station in stations)
            {
                FlushProcessLogBuffer(station);
            }
        }

        /// <summary>
        /// 停止缓冲区定时器。
        /// </summary>
        public void StopTimer()
        {
            var timer = Interlocked.Exchange(ref _processLogBufferTimer, null);
            if (timer != null)
            {
                timer.Change(Timeout.Infinite, Timeout.Infinite);
                timer.Dispose();
            }
        }

        /// <summary>
        /// 清空所有缓冲区与排序计数（ClearLogCache 使用）。
        /// 缓冲区中的条目从未被刷盘写入队列，需将其已计入的待写入计数一并回减，避免 pending 计数漂移。
        /// </summary>
        public void ClearBuffers()
        {
            int discardedCount;

            lock (_processLogBufferLock)
            {
                discardedCount = _processLogBuffers
                    .Values
                    .Sum(x => x.Entries.Count);

                _processLogBuffers.Clear();
                _bufferSortOrderCounter = 0;
            }

            if (discardedCount > 0)
            {
                _sink.AddPendingEntryCount(-discardedCount);
            }
        }
    }
}
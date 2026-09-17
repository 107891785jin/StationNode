using Samsun.SGamma.StationNode.Application.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Generation;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Runtime.Abstractions;
using Samsun.SGamma.StationNode.Runtime.SGamma;
using System;
using System.Collections.Generic;
using System.Text;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging
{
    /// <summary>
    /// 触发日志实时追踪组件：维护触发计数与上一次触发时间（(工位, 检测名) → (触发计数, 上一次触发时间)），
    /// 实时入队触发日志 Start/条目/End/CT、阶段日志、阶段 End 行。
    /// 需要在"重新Start / 首次触发"时清除上一轮检测事件缓存，依赖 <see cref="ITriggerLogSupport"/> 解耦。
    /// </summary>
    internal sealed class TriggerLogTracker
    {
        /// <summary>触发日志实时写入状态：(工位, 检测名) → (触发计数, 上一次触发时间)。</summary>
        private readonly Dictionary<(string, string), (int Count, DateTime? LastTime)> _triggerLogState = new();

        /// <summary>触发日志状态锁：保护 _triggerLogState。</summary>
        private readonly object _triggerLogStateLock = new();

        private readonly ILogSink _sink;
        private readonly ITriggerLogSupport _support;
        private readonly IClock _clock;
        private readonly ILogPathProvider _logPathProvider;

        internal TriggerLogTracker(ILogSink sink, ITriggerLogSupport support, IClock clock = null, ILogPathProvider logPathProvider = null)
        {
            _sink = sink;
            _support = support;
            _clock = clock ?? new SystemClock();
            _logPathProvider = logPathProvider ?? new LogPathProvider();
        }

        /// <summary>
        /// 入队触发日志 Start 行（第一阶段开始时调用）。
        /// 重新Start时清除上一轮的触发状态、检测事件缓存，避免触发计数/间隔/CT计算错乱。
        /// </summary>
        public void EnqueueTriggerLogStart(string station, string detection, DateTime startTime)
        {
            // 1. 清除触发日志状态（触发计数、上一次触发时间）—— 需要锁保护
            lock (_triggerLogStateLock)
            {
                var triggerKey = (station, detection);
                if (_triggerLogState.ContainsKey(triggerKey))
                {
                    BackgroundThreadLog.Info($"[TriggerLog] 重新Start，清除上一轮触发状态: 工位={station}, 检测={detection}, 旧状态={_triggerLogState[triggerKey]}");
                    _triggerLogState.Remove(triggerKey);
                }
            }

            // 2. 清除检测事件缓存（并发字典，无锁原子替换）
            // 当一轮还没走到结果阶段（没触发 GenerateAndEnqueueDetectionLog 清缓存）就重新Start时，
            // 上一轮的检测事件会残留，导致算法阶段CT累加两轮数据
            int removed = _support.ClearCachedEventsFor(station, detection);
            if (removed > 0)
            {
                BackgroundThreadLog.Info($"[DetectionLog] 重新Start，清除上一轮检测事件缓存: 工位={station}, 检测={detection}, 旧事件数={removed}");
            }

            var content = DetectionLogGenerator.GenerateStartLine(station, startTime);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = _logPathProvider.RootDirectory,
                StationName = station,
                LogType = LogTypeNames.TriggerLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = startTime, Content = content, SkipTimeStamp = true }
                }
            };
            _sink.Enqueue(request);
        }

        /// <summary>
        /// 实时入队触发日志条目（每次采集到触发时间时调用，维护触发计数与间隔）。
        /// 首次触发（count==0）时自动写入Start行 + 清除上一轮检测事件缓存。
        /// 检测日志不再实时写触发条目，统一在结果阶段结束后由缓存事件批量生成。
        /// 锁范围最小化：锁内仅读取 trigger state、修改 Count、修改 LastTime；
        /// ClearCachedEvents、内容生成与入队均在锁外执行，避免锁持有时间过长。
        /// </summary>
        /// <returns>首次触发时返回首个触发时间，供节点层按开关决定是否写"触发开始"流程日志；否则返回 null。</returns>
        public DateTime? EnqueueTriggerLogEntries(string station, string detection, List<DateTime> triggerTimes)
        {
            if (triggerTimes == null || triggerTimes.Count == 0)
                return null;

            // —— 锁内：仅读取状态快照并推进 Count / LastTime ——
            int snapshotCount;
            DateTime? snapshotLastTime;
            DateTime? firstTriggerTime;
            lock (_triggerLogStateLock)
            {
                var key = (station, detection);
                var (count, lastTime) = _triggerLogState.TryGetValue(key, out var state)
                    ? state
                    : (0, (DateTime?)null);

                snapshotCount = count;
                snapshotLastTime = lastTime;
                firstTriggerTime = count == 0 ? triggerTimes[0] : (DateTime?)null;

                var (newCount, newLastTime) = DetectionLogGenerator.AdvanceTriggerState(triggerTimes, count, lastTime);
                _triggerLogState[key] = (newCount, newLastTime);
            }

            // —— 锁外：清除缓存、生成内容、入队 ——

            // 首次触发：自动写入Start行 + 清除上一轮检测事件缓存
            if (firstTriggerTime.HasValue)
            {
                // 清除上一轮检测事件缓存，避免算法阶段CT累加两轮数据
                int removed = _support.ClearCachedEventsFor(station, detection);
                if (removed > 0)
                {
                    BackgroundThreadLog.Info($"[DetectionLog] 首次触发，清除上一轮检测事件缓存: 工位={station}, 检测={detection}, 旧事件数={removed}");
                }

                // 写入触发日志Start行
                var startContent = DetectionLogGenerator.GenerateStartLine(station, firstTriggerTime.Value);
                var startRequest = new LogWriteRequest
                {
                    OutputRootDirectory = _logPathProvider.RootDirectory,
                    StationName = station,
                    LogType = LogTypeNames.TriggerLog,
                    DetectionName = detection,
                    Entries = new List<LogEntry>
                    {
                        new LogEntry { TimeValue = firstTriggerTime.Value, Content = startContent, SkipTimeStamp = true }
                    }
                };
                _sink.Enqueue(startRequest);
            }

            var content = DetectionLogGenerator.GenerateTriggerLogEntries(
                triggerTimes, snapshotCount, snapshotLastTime, out _, out _);

            if (!string.IsNullOrWhiteSpace(content))
            {
                var request = new LogWriteRequest
                {
                    OutputRootDirectory = _logPathProvider.RootDirectory,
                    StationName = station,
                    LogType = LogTypeNames.TriggerLog,
                    DetectionName = detection,
                    Entries = new List<LogEntry>
                    {
                        new LogEntry { TimeValue = _clock.Now, Content = content, SkipTimeStamp = true }
                    }
                };
                _sink.Enqueue(request);
            }

            return firstTriggerTime;
        }

        /// <summary>
        /// 重置指定工位所有检测的触发计数状态（收到开始信号时调用）。
        /// 使下次检测节点执行时视为首次触发，自动写入Start行；同时重置检测日志触发条目状态。
        /// </summary>
        public void ResetTriggerState(string station)
        {
            lock (_triggerLogStateLock)
            {
                List<(string, string)> keysToRemove = null;
                foreach (var key in _triggerLogState.Keys)
                {
                    if (key.Item1 == station)
                    {
                        keysToRemove ??= new List<(string, string)>();
                        keysToRemove.Add(key);
                    }
                }

                if (keysToRemove != null)
                {
                    foreach (var key in keysToRemove)
                    {
                        _triggerLogState.Remove(key);
                    }
                    BackgroundThreadLog.Info($"[TriggerLog] 收到开始信号，重置工位触发计数: 工位={station}, 重置检测数={keysToRemove.Count}");
                }
            }
        }

        /// <summary>
        /// 实时入队阶段日志写入（阶段结束时调用）。
        /// </summary>
        public void EnqueueStageLog(string station, string detection, DetectionEvent startEvent, DetectionEvent endEvent, bool includeStart, bool isResultStage, DateTime startTime)
        {
            var sb = new StringBuilder();
            if (includeStart)
            {
                sb.AppendLine(DetectionLogGenerator.GenerateStartLine(station, startTime));
            }
            sb.Append(DetectionLogGenerator.GenerateStageLog(startEvent, endEvent, isResultStage));

            if (string.IsNullOrWhiteSpace(sb.ToString()))
                return;

            var request = new LogWriteRequest
            {
                OutputRootDirectory = _logPathProvider.RootDirectory,
                StationName = station,
                LogType = LogTypeNames.StageLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = _clock.Now, Content = sb.ToString(), SkipTimeStamp = true }
                }
            };
            _sink.Enqueue(request);
        }

        /// <summary>
        /// 入队阶段日志 End 行（结果阶段执行完后调用，仅写阶段日志）。
        /// </summary>
        public void EnqueueStageEndLine(string station, string detection, DateTime stageEndTime)
        {
            var stageContent = DetectionLogGenerator.GenerateEndLine(stageEndTime);
            var stageRequest = new LogWriteRequest
            {
                OutputRootDirectory = _logPathProvider.RootDirectory,
                StationName = station,
                LogType = LogTypeNames.StageLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = stageEndTime, Content = stageContent, SkipTimeStamp = true }
                }
            };
            _sink.Enqueue(stageRequest);
        }

        /// <summary>
        /// 入队触发日志触发CT行（最后一个算法阶段开始采集到最后一次触发时间后调用）。
        /// 触发CT = 首次触发时间到最后一次触发时间的耗时。
        /// </summary>
        public void EnqueueTriggerCT(string station, string detection)
        {
            var allTriggers = _support.GetAllTriggerTimes(station, detection);
            if (allTriggers.Count < 2)
                return;

            var ctContent = DetectionLogGenerator.GenerateTriggerCTLog(allTriggers[0], allTriggers[^1]);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = _logPathProvider.RootDirectory,
                StationName = station,
                LogType = LogTypeNames.TriggerLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = allTriggers[^1], Content = ctContent, SkipTimeStamp = true }
                }
            };
            _sink.Enqueue(request);
        }

        /// <summary>
        /// 入队触发日志End行（最后一个算法阶段开始时调用）。
        /// Start和触发条目由每个算法阶段开始时写入，触发CT由最后一个算法阶段开始时写入，End行由最后一个算法阶段补上。
        /// </summary>
        public void EnqueueTriggerLogEnd(string station, string detection, DateTime endTime)
        {
            var endContent = DetectionLogGenerator.GenerateEndLine(endTime);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = _logPathProvider.RootDirectory,
                StationName = station,
                LogType = LogTypeNames.TriggerLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = endTime, Content = endContent, SkipTimeStamp = true }
                }
            };
            _sink.Enqueue(request);
        }

        /// <summary>
        /// 入队算法阶段CT行（最后一个算法阶段结束后调用，写入阶段日志）。
        /// </summary>
        public void EnqueueStageCTLog(string station, string detection, double totalDurationMs, DateTime displayTime)
        {
            var content = DetectionLogGenerator.GenerateStageCTLog(totalDurationMs, displayTime);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = _logPathProvider.RootDirectory,
                StationName = station,
                LogType = LogTypeNames.StageLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = displayTime, Content = content, SkipTimeStamp = true }
                }
            };
            _sink.Enqueue(request);
        }

        /// <summary>
        /// 清除指定工位的触发日志状态（周期结束时调用）。
        /// </summary>
        public void ClearTriggerTracking(string station)
        {
            lock (_triggerLogStateLock)
            {
                // 收集待删除键后再移除，避免在枚举字典 Keys 时修改；使用显式循环减少锁内 LINQ 分配
                List<(string, string)> keysToRemove = null;
                foreach (var key in _triggerLogState.Keys)
                {
                    if (key.Item1 == station)
                    {
                        keysToRemove ??= new List<(string, string)>();
                        keysToRemove.Add(key);
                    }
                }

                if (keysToRemove != null)
                {
                    foreach (var key in keysToRemove)
                    {
                        _triggerLogState.Remove(key);
                    }
                }
            }
        }

        /// <summary>
        /// 清除指定工位和检测名的触发日志状态（单相机重置时调用）。
        /// </summary>
        public void ClearTriggerTracking(string station, string detection)
        {
            lock (_triggerLogStateLock)
            {
                var key = (station, detection);
                _triggerLogState.Remove(key);
            }
        }

        /// <summary>
        /// 清空触发日志状态（ClearLogCache 使用）。
        /// </summary>
        public void ClearState()
        {
            lock (_triggerLogStateLock)
            {
                _triggerLogState.Clear();
            }
        }
    }
}
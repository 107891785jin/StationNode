using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread
{
    /// <summary>
    /// 日志后台写入线程管理器，统一管理文本日志和 Excel 日志的异步写入
    /// 职责：任务队列管理、启停控制、流程日志缓存与时间日志生成
    /// </summary>
    public class LogWriteManager
    {
        #region 单例

        private static readonly Lazy<LogWriteManager> _instance = new(() => new LogWriteManager());

        public static LogWriteManager Instance => _instance.Value;

        private LogWriteManager() { }

        #endregion

        #region 字段

        private readonly ConcurrentQueue<LogWriteTask> _taskQueue = new();
        private readonly SemaphoreSlim _signal = new(0);
        private CancellationTokenSource? _cts;
        private Task? _processingTask;
        private long _completedTaskCount;
        private long _failedTaskCount;
        private readonly object _lock = new();

        private const int BufferEntryCountThreshold = 10000;
        private int _bufferEntryCountAlertState;
        private long _pendingTextLogEntryCount;

        /// <summary>
        /// 流程日志缓存：按工位名缓存条目，检测到 -----End 时生成时间日志
        /// </summary>
        private readonly Dictionary<string, List<TimeLogGenerator.CachedLogEntry>> _processLogCache = new();

        /// <summary>
        /// 检测事件缓存：工位 → 检测名 → 事件列表，检测到 -----End 时生成检测日志
        /// </summary>
        private readonly Dictionary<string, Dictionary<string, List<DetectionEvent>>> _detectionLogCache = new();

        /// <summary>
        /// 触发 first 去重：工位 → 相机名集合（已写入过触发 first 的相机）
        /// </summary>
        private readonly Dictionary<string, HashSet<string>> _triggerFirstWritten = new();

        /// <summary>
        /// 触发日志实时写入状态：(工位, 检测名) → (触发计数, 上一次触发时间)
        /// </summary>
        private readonly Dictionary<(string, string), (int Count, DateTime? LastTime)> _triggerLogState = new();

        private readonly object _cacheLock = new();

        #endregion

        #region 属性

        public bool IsRunning => _processingTask != null && !_processingTask.IsCompleted;
        public int PendingTaskCount => _taskQueue.Count;
        public long CompletedTaskCount => Interlocked.Read(ref _completedTaskCount);
        public long FailedTaskCount => Interlocked.Read(ref _failedTaskCount);
        public int PendingTextLogEntryCount => (int)Interlocked.Read(ref _pendingTextLogEntryCount);
        public int TotalPendingLogEntryCount => PendingTextLogEntryCount;

        #endregion

        #region 事件

        public event Action<string, bool, Exception?>? TaskCompleted;
        public event Action<Exception>? ProcessingError;
        public event Action<int>? BufferEntryCountExceeded;

        #endregion

        #region 公开方法

        /// <summary>
        /// 启动后台写入线程
        /// </summary>
        public void Start()
        {
            lock (_lock)
            {
                if (IsRunning)
                {
                    BackgroundThreadLog.Warning("日志后台线程已在运行中，忽略重复启动");
                    return;
                }

                _cts = new CancellationTokenSource();
                _completedTaskCount = 0;
                _failedTaskCount = 0;
                _processingTask = Task.Run(() => ProcessQueueAsync(_cts.Token));

                AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

                BackgroundThreadLog.Info("日志后台线程已启动，文本日志直接出队写入");
            }
        }

        /// <summary>
        /// 停止后台写入线程，处理完剩余任务后释放资源
        /// </summary>
        public void Stop()
        {
            lock (_lock)
            {
                if (!IsRunning)
                {
                    BackgroundThreadLog.Warning("日志后台线程未在运行，忽略停止请求");
                    return;
                }

                var stopStartTime = DateTime.Now;
                BackgroundThreadLog.Info($"========== 开始停止日志后台线程 ==========");
                BackgroundThreadLog.Info($"停止开始时间: {stopStartTime:yyyy-MM-dd HH:mm:ss.fff}");
                BackgroundThreadLog.Info($"当前状态: 任务队列大小={PendingTaskCount}, 已完成={CompletedTaskCount}, 失败={FailedTaskCount}");

                _cts?.Cancel();
                _signal.Release();

                try
                {
                    BackgroundThreadLog.Info("等待处理线程结束...");
                    _processingTask?.Wait(TimeSpan.FromSeconds(10));
                    BackgroundThreadLog.Info("处理线程已结束");
                }
                catch (AggregateException ex)
                {
                    BackgroundThreadLog.Warning($"处理线程等待异常: {ex.Message}");
                }

                BackgroundThreadLog.Info($"排空剩余任务: 当前队列大小={PendingTaskCount}");
                DrainRemainingTasks();
                BackgroundThreadLog.Info($"排空完成: 队列大小={PendingTaskCount}");

                _cts?.Dispose();
                _cts = null;
                _processingTask = null;

                AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;

                var stopDuration = (DateTime.Now - stopStartTime).TotalMilliseconds;
                BackgroundThreadLog.Info($"停止完成时间: {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}, 耗时={stopDuration:F2}ms");
                BackgroundThreadLog.Info($"最终统计: 已完成={CompletedTaskCount}, 失败={FailedTaskCount}");
                BackgroundThreadLog.Info($"========== 日志后台线程已停止 ==========");
            }
        }

        /// <summary>
        /// 提交 Excel 写入任务
        /// </summary>
        public void EnqueueExcelWrite(TimeIntervalExcelWriteRequest request)
        {
            if (request == null || request.Rows == null || !request.Rows.Any())
            {
                BackgroundThreadLog.Warning("[ExcelWriter] 请求为空或无数据，跳过");
                return;
            }

            var task = new ExcelWriteTask(request);
            _taskQueue.Enqueue(task);
            _signal.Release();
            BackgroundThreadLog.Info($"[ExcelWriter] 请求已入队，队列大小: {PendingTaskCount}");
        }

        /// <summary>
        /// 提交文本日志写入任务
        /// </summary>
        public void EnqueueTextLogWrite(LogWriteRequest request)
        {
            if (request == null
                || string.IsNullOrWhiteSpace(request.OutputRootDirectory)
                || string.IsNullOrWhiteSpace(request.StationName)
                || string.IsNullOrWhiteSpace(request.LogType)
                || request.Entries == null || request.Entries.Count == 0)
            {
                BackgroundThreadLog.Warning("[TextLogWriter] 请求参数不完整，跳过");
                return;
            }

            var task = new TextLogWriteTask(request);
            _taskQueue.Enqueue(task);
            _signal.Release();
            Interlocked.Add(ref _pendingTextLogEntryCount, task.EntryCount);
            BackgroundThreadLog.Info($"[TextLogWriter] 请求已入队，队列大小: {PendingTaskCount}, 待写入日志条目总数={TotalPendingLogEntryCount}");

            CheckBufferEntryCountThreshold();
        }

        /// <summary>
        /// 向所有工位的流程日志写入生命周期日志（如 -----打开 / -----关闭）
        /// </summary>
        public void WriteLifecycleLogToAllStations(string content)
        {
            try
            {
                var stationNames = GetAllStationNamesFromGlobalVariables();
                var now = DateTime.Now;

                foreach (var station in stationNames)
                {
                    var request = new LogWriteRequest
                    {
                        OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                        StationName = station,
                        LogType = "流程日志",
                        Entries = new List<LogEntry>
                        {
                            new LogEntry { TimeValue = now, Content = $"\n\n\n{content}" }
                        }
                    };
                    EnqueueTextLogWrite(request);
                }
            }
            catch (Exception ex)
            {
                BackgroundThreadLog.Error($"写入生命周期日志异常: {content}", ex);
            }
        }

        #endregion

        #region 私有方法 - 队列处理

        /// <summary>
        /// 后台消费队列处理循环
        /// </summary>
        private async Task ProcessQueueAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await _signal.WaitAsync(cancellationToken);

                    while (_taskQueue.TryDequeue(out var task))
                    {
                        if (cancellationToken.IsCancellationRequested) break;

                        try
                        {
                            await task.ExecuteAsync();
                            Interlocked.Increment(ref _completedTaskCount);
                            if (task is TextLogWriteTask textTask)
                            {
                                Interlocked.Add(ref _pendingTextLogEntryCount, -textTask.EntryCount);
                            }
                            TaskCompleted?.Invoke(task.Description, true, null);
                            CheckBufferEntryCountThreshold();
                        }
                        catch (Exception ex)
                        {
                            Interlocked.Increment(ref _failedTaskCount);
                            if (task is TextLogWriteTask textTask)
                            {
                                Interlocked.Add(ref _pendingTextLogEntryCount, -textTask.EntryCount);
                            }
                            BackgroundThreadLog.Error($"任务执行失败: {task.Description}", ex);
                            TaskCompleted?.Invoke(task.Description, false, ex);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                BackgroundThreadLog.Info("日志后台线程处理已取消");
            }
            catch (Exception ex)
            {
                BackgroundThreadLog.Error("日志后台线程处理循环异常", ex);
                ProcessingError?.Invoke(ex);
            }
        }

        /// <summary>
        /// 排空队列中剩余任务
        /// </summary>
        private void DrainRemainingTasks()
        {
            var remaining = 0;
            while (_taskQueue.TryDequeue(out var task))
            {
                remaining++;
                try
                {
                    task.ExecuteAsync().Wait();
                    Interlocked.Increment(ref _completedTaskCount);
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref _failedTaskCount);
                    BackgroundThreadLog.Error($"停止时处理剩余任务失败: {task.Description}", ex);
                }
            }

            if (remaining > 0)
            {
                BackgroundThreadLog.Info($"已处理剩余任务: {remaining}");
            }
        }

        /// <summary>
        /// 进程退出时的处理，尝试排空队列中的剩余任务
        /// </summary>
        private void OnProcessExit(object? sender, EventArgs e)
        {
            BackgroundThreadLog.Info($"========== 进程退出，尝试排空日志队列 ==========");
            BackgroundThreadLog.Info($"当前队列大小: {PendingTaskCount}, 待写入条目数: {TotalPendingLogEntryCount}");

            if (_processingTask != null && !_processingTask.IsCompleted)
            {
                _cts?.Cancel();
                _signal.Release();
            }

            DrainRemainingTasks();

            BackgroundThreadLog.Info($"队列排空完成，最终队列大小: {PendingTaskCount}");
            BackgroundThreadLog.Info($"========== 进程退出处理完成 ==========");
        }

        /// <summary>
        /// 检查等待写入的日志条目总数是否超过阈值
        /// </summary>
        private void CheckBufferEntryCountThreshold()
        {
            var total = TotalPendingLogEntryCount;
            if (total > BufferEntryCountThreshold)
            {
                if (Interlocked.CompareExchange(ref _bufferEntryCountAlertState, 1, 0) == 0)
                {
                    try
                    {
                        BackgroundThreadLog.Warning($"[LogWriteManager] 等待写入的日志条目总数超过阈值: {total} > {BufferEntryCountThreshold}");
                        Common.UI.Extensions.TipExtension.Info($"等待写入的日志条目总数超过{BufferEntryCountThreshold},请考虑减少日志写入");
                        BufferEntryCountExceeded?.Invoke(total);
                    }
                    catch (Exception ex)
                    {
                        BackgroundThreadLog.Error($"[LogWriteManager] 触发 BufferEntryCountExceeded 事件异常: {ex.Message}");
                    }
                }
            }
            else
            {
                Interlocked.Exchange(ref _bufferEntryCountAlertState, 0);
            }
        }

        #endregion

        #region 私有方法 - 流程日志缓存与时间日志生成

        /// <summary>
        /// 缓存流程日志条目，检测到 -----End 时生成时间日志并入队写入
        /// </summary>
        internal void CacheProcessLogAndGenerateTimeLog(string stationName, string outputRootDirectory, List<LogEntryWithTime> entries)
        {
            lock (_cacheLock)
            {
                if (!_processLogCache.TryGetValue(stationName, out var cache))
                {
                    cache = new List<TimeLogGenerator.CachedLogEntry>();
                    _processLogCache[stationName] = cache;
                }

                // 追加到缓存
                foreach (var entry in entries)
                {
                    cache.Add(new TimeLogGenerator.CachedLogEntry
                    {
                        Time = entry.Time,
                        Content = entry.Content ?? string.Empty
                    });
                }

                // 检测 -----End，触发时间日志生成
                var hasEnd = entries.Any(e => e.Content?.Contains("-----End") == true);
                if (hasEnd)
                {
                    try
                    {
                        var cameraTriggers = ExtractCameraTriggers(stationName);
                        var timeLogEntries = TimeLogGenerator.Generate(cache, stationName, cameraTriggers);
                        var timeLogRequest = new LogWriteRequest
                        {
                            OutputRootDirectory = outputRootDirectory,
                            StationName = stationName,
                            LogType = "时间日志",
                            Entries = timeLogEntries
                        };
                        var task = new TextLogWriteTask(timeLogRequest);
                        _taskQueue.Enqueue(task);
                        _signal.Release();
                        BackgroundThreadLog.Info($"[TimeLogGenerator] 时间日志已生成并入队: 工位={stationName}, 缓存条目数={cache.Count}");
                    }
                    catch (Exception ex)
                    {
                        BackgroundThreadLog.Error($"[TimeLogGenerator] 生成时间日志异常: 工位={stationName}", ex);
                    }
                    finally
                    {
                        _processLogCache.Remove(stationName);
                        ClearTriggerTracking(stationName);
                    }
                }
            }
        }

        /// <summary>
        /// 从检测日志缓存中提取该工位各相机（检测名）的触发时间列表，供时间日志计算触发间隔
        /// </summary>
        private Dictionary<string, List<DateTime>> ExtractCameraTriggers(string stationName)
        {
            var result = new Dictionary<string, List<DateTime>>();
            if (_detectionLogCache.TryGetValue(stationName, out var byDetection))
            {
                foreach (var kvp in byDetection)
                {
                    var triggers = kvp.Value
                        .Where(e => e.Type == DetectionEventType.Trigger)
                        .Select(e => e.Time)
                        .Distinct()
                        .OrderBy(t => t)
                        .ToList();
                    if (triggers.Count > 0)
                        result[kvp.Key] = triggers;
                }
            }
            return result;
        }

        /// <summary>
        /// 尝试标记相机已写入触发 first，返回 true 表示首次写入（应执行写入），false 表示已被其他阶段写入
        /// </summary>
        internal bool TryMarkTriggerFirst(string station, string camera)
        {
            lock (_cacheLock)
            {
                if (!_triggerFirstWritten.TryGetValue(station, out var set))
                {
                    set = new HashSet<string>();
                    _triggerFirstWritten[station] = set;
                }
                return set.Add(camera);
            }
        }

        /// <summary>
        /// 清除工位的触发去重记录和触发日志状态（周期结束时调用）
        /// </summary>
        private void ClearTriggerTracking(string station)
        {
            lock (_cacheLock)
            {
                _triggerFirstWritten.Remove(station);
                var keysToRemove = _triggerLogState.Keys.Where(k => k.Item1 == station).ToList();
                foreach (var key in keysToRemove)
                    _triggerLogState.Remove(key);
            }
        }

        /// <summary>
        /// 将检测相关条目写入流程日志文件（后台线程处理时由 CacheProcessLogAndGenerateTimeLog 统一缓存）
        /// </summary>
        internal void EnqueueDetectionProcessLog(string stationName, string cameraName, string content, DateTime time)
        {
            var request = new LogWriteRequest
            {
                OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                StationName = stationName,
                LogType = "流程日志",
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = time, Content = content }
                }
            };
            EnqueueTextLogWrite(request);
        }

        /// <summary>
        /// 缓存检测事件，按工位 → 检测名 → 事件列表三层结构存储
        /// </summary>
        internal void CacheDetectionEvent(DetectionContext ctx, List<DetectionEvent> events)
        {
            if (ctx == null || events == null || events.Count == 0)
                return;

            lock (_cacheLock)
            {
                if (!_detectionLogCache.TryGetValue(ctx.StationName, out var byDetection))
                {
                    byDetection = new Dictionary<string, List<DetectionEvent>>();
                    _detectionLogCache[ctx.StationName] = byDetection;
                }
                if (!byDetection.TryGetValue(ctx.DetectionName, out var list))
                {
                    list = new List<DetectionEvent>();
                    byDetection[ctx.DetectionName] = list;
                }
                list.AddRange(events);
            }
        }

        /// <summary>
        /// 入队触发日志 Start 行（第一阶段开始时调用）
        /// </summary>
        internal void EnqueueTriggerLogStart(string station, string detection, DateTime startTime)
        {
            var content = DetectionLogGenerator.GenerateStartLine(station, startTime);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                StationName = station,
                LogType = "触发日志",
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = startTime, Content = content, SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(request);
        }

        /// <summary>
        /// 入队完整触发日志（从缓存的事件中提取所有触发时间，结果阶段时调用）
        /// </summary>
        internal void EnqueueCompleteTriggerLog(string station, string detection)
        {
            lock (_cacheLock)
            {
                if (!_detectionLogCache.TryGetValue(station, out var byDetection) ||
                    !byDetection.TryGetValue(detection, out var events))
                    return;

                var triggers = events
                    .Where(e => e.Type == DetectionEventType.Trigger)
                    .Select(e => e.Time)
                    .Distinct()
                    .OrderBy(t => t)
                    .ToList();

                if (triggers.Count == 0)
                    return;

                var content = DetectionLogGenerator.GenerateTriggerLog(triggers);
                var request = new LogWriteRequest
                {
                    OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                    StationName = station,
                    LogType = "触发日志",
                    DetectionName = detection,
                    Entries = new List<LogEntry>
                    {
                        new LogEntry { TimeValue = DateTime.Now, Content = content, SkipTimeStamp = true }
                    }
                };
                EnqueueTextLogWrite(request);
            }
        }

        /// <summary>
        /// 实时入队触发日志条目（每次采集到触发时间时调用，维护触发计数与间隔）
        /// </summary>
        internal void EnqueueTriggerLogEntries(string station, string detection, List<DateTime> triggerTimes)
        {
            if (triggerTimes == null || triggerTimes.Count == 0)
                return;

            lock (_cacheLock)
            {
                var key = (station, detection);
                var (count, lastTime) = _triggerLogState.TryGetValue(key, out var state)
                    ? state
                    : (0, (DateTime?)null);

                var content = DetectionLogGenerator.GenerateTriggerLogEntries(
                    triggerTimes, count, lastTime, out int newCount, out DateTime? newLastTime);

                _triggerLogState[key] = (newCount, newLastTime);

                if (string.IsNullOrWhiteSpace(content))
                    return;

                var request = new LogWriteRequest
                {
                    OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                    StationName = station,
                    LogType = "触发日志",
                    DetectionName = detection,
                    Entries = new List<LogEntry>
                    {
                        new LogEntry { TimeValue = DateTime.Now, Content = content, SkipTimeStamp = true }
                    }
                };
                EnqueueTextLogWrite(request);
            }
        }

        /// <summary>
        /// 实时入队触发日志写入（阶段开始时调用）
        /// </summary>
        internal void EnqueueTriggerLog(string station, string detection, List<DateTime> triggerTimes, bool includeStart = false)
        {
            if (triggerTimes == null || triggerTimes.Count == 0)
                return;

            var sb = new StringBuilder();
            if (includeStart)
            {
                sb.AppendLine(DetectionLogGenerator.GenerateStartLine(station, DateTime.Now));
            }
            sb.Append(DetectionLogGenerator.GenerateTriggerLog(triggerTimes));

            var request = new LogWriteRequest
            {
                OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                StationName = station,
                LogType = "触发日志",
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = DateTime.Now, Content = sb.ToString(), SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(request);
        }

        /// <summary>
        /// 实时入队阶段日志写入（阶段结束时调用）
        /// </summary>
        internal void EnqueueStageLog(string station, string detection, DetectionEvent startEvent, DetectionEvent endEvent, bool includeStart, bool isResultStage, DateTime startTime)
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
                OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                StationName = station,
                LogType = "阶段日志",
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = DateTime.Now, Content = sb.ToString(), SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(request);
        }

        /// <summary>
        /// 入队 End 行（结果阶段执行完后调用）
        /// </summary>
        internal void EnqueueEndLine(string station, string detection, DateTime triggerEndTime, DateTime stageEndTime)
        {
            // 触发日志写入 End（使用最后一次触发时间）
            var triggerContent = DetectionLogGenerator.GenerateEndLine(triggerEndTime);
            var triggerRequest = new LogWriteRequest
            {
                OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                StationName = station,
                LogType = "触发日志",
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = triggerEndTime, Content = triggerContent, SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(triggerRequest);

            // 阶段日志写入 End（使用结果阶段完成时间）
            var stageContent = DetectionLogGenerator.GenerateEndLine(stageEndTime);
            var stageRequest = new LogWriteRequest
            {
                OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                StationName = station,
                LogType = "阶段日志",
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = stageEndTime, Content = stageContent, SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(stageRequest);
        }

        /// <summary>
        /// 获取缓存中的阶段开始事件（用于配对计算阶段耗时）
        /// </summary>
        internal DetectionEvent GetStageStartEvent(string station, string detection, int pairIndex)
        {
            lock (_cacheLock)
            {
                if (_detectionLogCache.TryGetValue(station, out var byDetection) &&
                    byDetection.TryGetValue(detection, out var events))
                {
                    return events.FirstOrDefault(e =>
                        e.Type == DetectionEventType.StageStart && e.PairIndex == pairIndex);
                }
                return null;
            }
        }

        /// <summary>
        /// 获取缓存中该工位该检测名的所有触发时间
        /// </summary>
        internal List<DateTime> GetAllTriggerTimes(string station, string detection)
        {
            lock (_cacheLock)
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
        }

        /// <summary>
        /// 生成并入队检测日志（结果节点执行后调用）
        /// </summary>
        internal void GenerateAndEnqueueDetectionLog(string station, string detection, DateTime startTime, DateTime endTime)
        {
            lock (_cacheLock)
            {
                if (!_detectionLogCache.TryGetValue(station, out var byDetection) ||
                    !byDetection.TryGetValue(detection, out var events))
                    return;

                try
                {
                    var content = DetectionLogGenerator.GenerateDetectionLog(events, station, detection, startTime, endTime);
                    if (!string.IsNullOrWhiteSpace(content))
                    {
                        var request = new LogWriteRequest
                        {
                            OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                            StationName = station,
                            LogType = "检测日志",
                            DetectionName = detection,
                            Entries = new List<LogEntry>
                            {
                                new LogEntry { TimeValue = DateTime.Now, Content = content, SkipTimeStamp = true }
                            }
                        };
                        EnqueueTextLogWrite(request);
                    }
                }
                catch (Exception ex)
                {
                    BackgroundThreadLog.Error($"[DetectionLogGenerator] 生成检测日志异常: 工位={station}, 检测={detection}", ex);
                }

                byDetection.Remove(detection);
                if (byDetection.Count == 0)
                {
                    _detectionLogCache.Remove(station);
                }
            }
        }

        #endregion

        #region 私有方法 - 全局变量提取

        /// <summary>
        /// 从所有全局变量中提取全部工位名称，自动去重
        /// </summary>
        private static List<string> GetAllStationNamesFromGlobalVariables()
        {
            var stationSet = new HashSet<string>();

            try
            {
                var globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var allGlobalVars = globalVariableManager.GlobalVariableDefines;

                foreach (var item in allGlobalVars)
                {
                    if (string.IsNullOrWhiteSpace(item.Name))
                        continue;

                    var matches = Regex.Matches(item.Name, @"\[([^\]]+)\]");
                    foreach (Match match in matches)
                    {
                        var station = match.Groups[1].Value.Trim();
                        if (!string.IsNullOrWhiteSpace(station))
                            stationSet.Add(station);
                    }
                }
            }
            catch
            {
            }

            return stationSet.ToList();
        }

        #endregion
    }
}

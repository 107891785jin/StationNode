using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using Samsun.SGamma.FlowTools.LogElementNode.Core;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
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
        private int _isStopping;

        private const int BufferEntryCountThreshold = 10000;
        private const int MaxProcessLogCacheEntriesPerStation = 2000;
        private const int MaxDetectionEventsPerDetection = 1000;
        private static readonly TimeSpan StopWaitTimeout = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan DebuggerStopWaitTimeout = TimeSpan.FromMilliseconds(200);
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
        /// 触发日志实时写入状态：(工位, 检测名) → (触发计数, 上一次触发时间)
        /// </summary>
        private readonly Dictionary<(string, string), (int Count, DateTime? LastTime)> _triggerLogState = new();

        /// <summary>
        /// 耗时节点缓存：缓存键 → (节点名, 执行时间) 列表
        /// </summary>
        private readonly Dictionary<string, List<(string NodeName, DateTime Time)>> _timingNodeCache = new();

        /// <summary>
        /// 各工位上一轮的 End 时间，用于计算间隔CT（上次End → 当前Start）
        /// </summary>
        private readonly Dictionary<string, DateTime> _lastEndTimePerStation = new();

        /// <summary>
        /// 各工位当前轮次的各检测相机CT值：工位 → (检测名 → 算法阶段CT, 结果阶段CT)
        /// 在检测缓存清除前计算并保存，供时间日志生成时使用
        /// </summary>
        private readonly Dictionary<string, Dictionary<string, (double AlgoCT, double ResultCT)>> _perCameraCTCache = new();

        private readonly object _cacheLock = new();

        /// <summary>
        /// 流程日志缓冲区（仅缓冲检测相关条目）：按工位分组，写入前排序，解决多相机并发导致的时序错乱
        /// 滑动窗口策略：count >= MaxSize 立即刷盘；50ms 内有新条目则重置定时器，超时自动刷盘
        /// </summary>
        private readonly Dictionary<string, ProcessLogBuffer> _processLogBuffers = new();
        private readonly object _processLogBufferLock = new();
        private System.Threading.Timer? _processLogBufferTimer;
        private const int ProcessLogBufferMaxSize = 50;
        private const int ProcessLogBufferFlushIntervalMs = 100;

        /// <summary>
        /// 流程日志缓冲区条目
        /// </summary>
        private sealed class ProcessLogBuffer
        {
            public readonly List<LogEntryWithTime> Entries = new();
            public string OutputRootDirectory = string.Empty;
            public DateTime LastAddTimeUtc = DateTime.MinValue;
        }

        private int _bufferSortOrderCounter;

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

                Interlocked.Exchange(ref _isStopping, 0);
                BackgroundThreadLog.IsShuttingDown = false;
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
        /// 注意：完全同步执行，不使用多线程操作，避免关闭时的线程死锁
        /// </summary>
        public void Stop()
        {
            if (Interlocked.Exchange(ref _isStopping, 1) == 1)
                return;

            Task? processingTaskToWait = null;
            CancellationTokenSource? ctsToDispose = null;

            // 先设置关闭标志，阻止后续所有日志调用，避免阻塞
            BackgroundThreadLog.IsShuttingDown = true;

            // 锁内仅做状态检查和必要的同步设置
            lock (_lock)
            {
                if (!IsRunning)
                {
                    BackgroundThreadLog.IsShuttingDown = false;
                    Interlocked.Exchange(ref _isStopping, 0);
                    return;
                }

                processingTaskToWait = _processingTask;
                ctsToDispose = _cts;

                _cts?.Cancel();
                _signal.Release();
                AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;

                _cts = null;
                _processingTask = null;
            }

            // 同步等待处理线程结束
            try
            {
                processingTaskToWait?.Wait(GetStopWaitTimeout());
            }
            catch (AggregateException) { }

            // 同步刷盘缓冲区和排空队列
            StopBufferTimer();
            FlushAllProcessLogBuffers();
            DrainRemainingTasks();

            // 清理资源
            ctsToDispose?.Dispose();
        }

        private static TimeSpan GetStopWaitTimeout()
        {
            return Debugger.IsAttached ? DebuggerStopWaitTimeout : StopWaitTimeout;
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
        /// 提交文本日志写入任务。流程日志统一走缓冲区排序后批量写入，保证多源并发的时序正确性。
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

            // 流程日志统一走缓冲区（生命周期条目除外），解决多源并发时序错乱
            if (request.LogType == "流程日志" && request.StationName != "公共")
            {
                bool isLifecycle = request.Entries.Any(e =>
                    e.Content?.Contains("-----打开") == true ||
                    e.Content?.Contains("-----关闭") == true);

                if (!isLifecycle)
                {
                    BufferProcessLogEntries(request);
                    return;
                }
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
                var stationNames = LogElementNodeHelper.GetAllStationNamesFromGlobalVariables();
                var now = DateTime.Now;

                foreach (var station in stationNames)
                {
                    var request = new LogWriteRequest
                    {
                        OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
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
            while (_taskQueue.TryDequeue(out var task))
            {
                try
                {
                    task.ExecuteAsync().GetAwaiter().GetResult();
                    Interlocked.Increment(ref _completedTaskCount);
                    if (task is TextLogWriteTask textTask)
                    {
                        Interlocked.Add(ref _pendingTextLogEntryCount, -textTask.EntryCount);
                    }
                }
                catch (Exception)
                {
                    Interlocked.Increment(ref _failedTaskCount);
                    if (task is TextLogWriteTask textTask)
                    {
                        Interlocked.Add(ref _pendingTextLogEntryCount, -textTask.EntryCount);
                    }
                }
            }
        }

        /// <summary>
        /// 进程退出时的处理，尝试排空队列中的剩余任务
        /// 注意：完全同步执行，不调用 BackgroundThreadLog，避免因 SGammaLog 阻塞导致死锁
        /// </summary>
        private void OnProcessExit(object? sender, EventArgs e)
        {
            if (Interlocked.Exchange(ref _isStopping, 1) == 1)
                return;

            BackgroundThreadLog.IsShuttingDown = true;

            if (_processingTask != null && !_processingTask.IsCompleted)
            {
                _cts?.Cancel();
                _signal.Release();
            }

            // 先刷盘缓冲区，再排空队列
            StopBufferTimer();
            FlushAllProcessLogBuffers();
            DrainRemainingTasks();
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
        /// 按轮次分割批次：当一次刷盘批次中同时包含上一轮的 -----End 和下一轮的 -----Start 时，
        /// 先处理上一轮（生成时间日志并清缓存），再处理下一轮，避免数据混淆
        /// </summary>
        internal void CacheProcessLogAndGenerateTimeLog(string stationName, string outputRootDirectory, List<LogEntryWithTime> entries)
        {
            lock (_cacheLock)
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
        /// 将一次刷盘批次的条目按轮次分割：每个 -----Start 开启一个新轮次
        /// 如果条目中没有 -----Start，则视为同一轮次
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
        /// 处理单轮流程日志条目：追加到缓存，检测 -----End 时生成时间日志
        /// </summary>
        private void ProcessSingleRoundEntries(string stationName, string outputRootDirectory, List<LogEntryWithTime> entries)
        {
            if (!_processLogCache.TryGetValue(stationName, out var cache))
            {
                cache = new List<TimeLogGenerator.CachedLogEntry>();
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
                cache.Add(new TimeLogGenerator.CachedLogEntry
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
                // 触发异常时不生成时间日志
                var hasTriggerException = cache.Any(e => e.Content?.Contains("触发状态：异常") == true);
                if (hasTriggerException)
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
                        var cameraCTs = GetCameraCTCache(stationName);

                        var timeLogEntries = TimeLogGenerator.Generate(cache, stationName, previousEndTime, cameraCTs);

                        // 更新上一轮 End 时间（使用当前轮次的 End 时间）
                        var endEntry = cache.FirstOrDefault(e => e.Content?.Contains("-----End") == true);
                        if (endEntry != null)
                            _lastEndTimePerStation[stationName] = endEntry.Time;

                        // 清除相机CT缓存
                        ClearCameraCTCache(stationName);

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
                    }
                }
            }
        }

        /// <summary>
        /// 限制单工位流程日志缓存容量，避免缺失End时缓存无限增长。
        /// </summary>
        private static void TrimProcessLogCacheIfNeeded(string stationName, List<TimeLogGenerator.CachedLogEntry> cache)
        {
            if (cache.Count <= MaxProcessLogCacheEntriesPerStation)
                return;

            var removeCount = cache.Count - MaxProcessLogCacheEntriesPerStation;
            cache.RemoveRange(0, removeCount);
            BackgroundThreadLog.Warning($"[TimeLogGenerator] 流程日志缓存超过上限，已丢弃最旧条目: 工位={stationName}, 丢弃={removeCount}, 保留={cache.Count}");
        }

        /// <summary>
        /// 清空流程日志缓存（用于测试或异常恢复），同时清除触发去重记录、触发日志状态、检测日志缓存和流程日志缓冲区
        /// </summary>
        public void ClearLogCache()
        {
            lock (_cacheLock)
            {
                _processLogCache.Clear();
                _triggerLogState.Clear();
                _detectionLogCache.Clear();
                _timingNodeCache.Clear();
                _lastEndTimePerStation.Clear();
                _perCameraCTCache.Clear();
            }

            lock (_processLogBufferLock)
            {
                _processLogBuffers.Clear();
                _bufferSortOrderCounter = 0;
            }

            // 清理 ProcessLogNodeStatement 的静态状态
            ProcessLogNodeStatement.ClearStaticCache();

            BackgroundThreadLog.Info("[LogWriteManager] 流程日志、检测日志缓存及缓冲区已清空");
        }

        /// <summary>
        /// 清除工位的触发日志状态（周期结束时调用）
        /// </summary>
        public void ClearTriggerTracking(string station)
        {
            lock (_cacheLock)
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
                        _triggerLogState.Remove(key);
                }
            }
        }

        /// <summary>
        /// 清除指定工位和检测名的触发日志状态（单相机重置时调用）
        /// </summary>
        public void ClearTriggerTracking(string station, string detection)
        {
            lock (_cacheLock)
            {
                var key = (station, detection);
                _triggerLogState.Remove(key);
            }
        }

        #region 耗时节点缓存

        /// <summary>
        /// 缓存耗时节点执行记录
        /// </summary>
        public void CacheTimingNode(string cacheKey, string nodeName, DateTime time)
        {
            lock (_cacheLock)
            {
                if (!_timingNodeCache.ContainsKey(cacheKey))
                    _timingNodeCache[cacheKey] = new List<(string, DateTime)>();

                _timingNodeCache[cacheKey].Add((nodeName, time));
            }
        }

        /// <summary>
        /// 获取上一个耗时节点的执行记录
        /// </summary>
        public (string NodeName, DateTime Time)? GetPreviousTimingNode(string cacheKey)
        {
            lock (_cacheLock)
            {
                if (!_timingNodeCache.TryGetValue(cacheKey, out var list) || list.Count < 2)
                    return null;

                return list[list.Count - 2];
            }
        }

        /// <summary>
        /// 清理指定缓存键的耗时节点记录
        /// </summary>
        public void ClearTimingNodes(string cacheKey)
        {
            lock (_cacheLock)
            {
                _timingNodeCache.Remove(cacheKey);
            }
        }

        #endregion

        /// <summary>
        /// 将检测相关条目加入流程日志缓冲区（委托 EnqueueTextLogWrite 统一走缓冲）
        /// </summary>
        internal void EnqueueDetectionProcessLog(string stationName, string cameraName, string content, DateTime time)
        {
            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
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
        /// 将流程日志条目加入缓冲区（按工位分组，滑动窗口排序后批量写入）
        /// </summary>
        private void BufferProcessLogEntries(LogWriteRequest request)
        {
            if (request.Entries == null || request.Entries.Count == 0)
                return;

            var stationName = request.StationName;
            var outputRoot = request.OutputRootDirectory;
            var utcNow = DateTime.UtcNow;
            var entryCount = request.Entries.Count;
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
                }

                buffer.LastAddTimeUtc = utcNow;

                if (buffer.Entries.Count >= ProcessLogBufferMaxSize)
                {
                    flushStation = stationName;
                }
            }

            // 更新待写入计数（用于阈值告警）
            Interlocked.Add(ref _pendingTextLogEntryCount, entryCount);
            CheckBufferEntryCountThreshold();

            if (flushStation != null)
                FlushProcessLogBuffer(flushStation);

            EnsureBufferTimerStarted();
        }

        /// <summary>
        /// 确保缓冲区定时器已启动（幂等）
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
        /// 定时器回调：遍历所有缓冲区，将超时未刷新的缓冲区刷盘
        /// </summary>
        private void OnProcessLogBufferTimer(object? state)
        {
            var utcNow = DateTime.UtcNow;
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
        /// 刷盘指定工位的缓冲区：排序 → 封装为单次写入任务 → 入队
        /// </summary>
        private void FlushProcessLogBuffer(string stationName)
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
                LogType = "流程日志",
                Entries = entries.Select(e => new LogEntry
                {
                    TimeValue = e.Time,
                    Content = e.Content,
                    SkipTimeStamp = e.SkipTimeStamp
                }).ToList()
            };

            // 直接入队 TextLogWriteTask，绕过 EnqueueTextLogWrite 的缓冲拦截
            // 注意：条目已在 BufferProcessLogEntries 中计入 _pendingTextLogEntryCount，此处不重复计数
            var task = new TextLogWriteTask(request);
            _taskQueue.Enqueue(task);
            _signal.Release();

            BackgroundThreadLog.Info($"[ProcessLogBuffer] 缓冲区刷盘: 工位={stationName}, 条目数={entries.Count}");
        }

        /// <summary>
        /// 刷新所有工位的缓冲区（停止/结束时调用）
        /// </summary>
        private void FlushAllProcessLogBuffers()
        {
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
        /// 停止缓冲区定时器
        /// </summary>
        private void StopBufferTimer()
        {
            var timer = Interlocked.Exchange(ref _processLogBufferTimer, null);
            if (timer != null)
            {
                timer.Change(Timeout.Infinite, Timeout.Infinite);
                timer.Dispose();
            }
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
                if (list.Count > MaxDetectionEventsPerDetection)
                {
                    var removeCount = list.Count - MaxDetectionEventsPerDetection;
                    list.RemoveRange(0, removeCount);
                    BackgroundThreadLog.Warning($"[DetectionLogGenerator] 检测事件缓存超过上限，已丢弃最旧事件: 工位={ctx.StationName}, 检测={ctx.DetectionName}, 丢弃={removeCount}, 保留={list.Count}");
                }
            }
        }

        /// <summary>
        /// 入队触发日志 Start 行（第一阶段开始时调用）
        /// 重新Start时清除上一轮的触发状态、检测事件缓存，避免触发计数/间隔/CT计算错乱
        /// </summary>
        internal void EnqueueTriggerLogStart(string station, string detection, DateTime startTime)
        {
            lock (_cacheLock)
            {
                // 1. 清除触发日志状态（触发计数、上一次触发时间）
                var triggerKey = (station, detection);
                if (_triggerLogState.ContainsKey(triggerKey))
                {
                    BackgroundThreadLog.Info($"[TriggerLog] 重新Start，清除上一轮触发状态: 工位={station}, 检测={detection}, 旧状态={_triggerLogState[triggerKey]}");
                    _triggerLogState.Remove(triggerKey);
                }

                // 2. 清除检测事件缓存（阶段日志+检测日志共用）
                // 当一轮还没走到结果阶段（没触发 GenerateAndEnqueueDetectionLog 清缓存）就重新Start时，
                // 上一轮的检测事件会残留，导致算法阶段CT累加两轮数据
                if (_detectionLogCache.TryGetValue(station, out var byDetection) && byDetection.ContainsKey(detection))
                {
                    int oldCount = byDetection[detection].Count;
                    if (oldCount > 0)
                    {
                        BackgroundThreadLog.Info($"[DetectionLog] 重新Start，清除上一轮检测事件缓存: 工位={station}, 检测={detection}, 旧事件数={oldCount}");
                        byDetection[detection].Clear();
                    }
                }
            }

            var content = DetectionLogGenerator.GenerateStartLine(station, startTime);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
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
                    OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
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
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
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
        /// 触发日志：在 End 前插入触发CT（触发开始到结束的总耗时）
        /// 阶段日志：仅写入 End
        /// </summary>
        internal void EnqueueEndLine(string station, string detection, DateTime firstTriggerTime, DateTime triggerEndTime, DateTime stageEndTime)
        {
            // 触发日志写入 触发CT + End（使用最后一次触发时间）
            var triggerSb = new StringBuilder();
            triggerSb.AppendLine(DetectionLogGenerator.GenerateTriggerCTLog(firstTriggerTime, triggerEndTime));
            triggerSb.Append(DetectionLogGenerator.GenerateEndLine(triggerEndTime));
            var triggerRequest = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = station,
                LogType = "触发日志",
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = triggerEndTime, Content = triggerSb.ToString(), SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(triggerRequest);

            // 阶段日志写入 End（使用结果阶段完成时间）
            var stageContent = DetectionLogGenerator.GenerateEndLine(stageEndTime);
            var stageRequest = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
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
        /// 入队算法阶段CT行（最后一个算法阶段结束后调用，写入阶段日志）
        /// </summary>
        internal void EnqueueStageCTLog(string station, string detection, double totalDurationMs, DateTime displayTime)
        {
            var content = DetectionLogGenerator.GenerateStageCTLog(totalDurationMs, displayTime);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = station,
                LogType = "阶段日志",
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = displayTime, Content = content, SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(request);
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
        /// 获取缓存中该检测的所有阶段配对（开始+结束），按 PairIndex 排序
        /// </summary>
        internal List<(DetectionEvent Start, DetectionEvent End)> GetAllStagePairs(string station, string detection)
        {
            lock (_cacheLock)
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

                // 在清除缓存前计算并保存该检测相机的CT值（使用结果阶段结束时间）
                ComputeAndCacheCameraCT(station, detection, endTime);

                try
                {
                    var content = DetectionLogGenerator.GenerateDetectionLog(events, station, detection, startTime, endTime);
                    if (!string.IsNullOrWhiteSpace(content))
                    {
                        var request = new LogWriteRequest
                        {
                            OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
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

        /// <summary>
        /// 计算并保存指定检测相机的CT值（在该检测结果阶段结束时调用）
        /// 仅计算当前检测的CT，避免其他检测结果阶段事件尚未写入时产生不完整数据
        /// 算法阶段CT = 各算法阶段耗时之和（不含结果阶段）
        /// 结果阶段CT = 结果阶段开始到结果阶段结束的耗时
        /// </summary>
        /// <param name="resultEndTime">结果阶段结束时间（由调用方传入，确保即使缓存中无结束事件也能正确计算）</param>
        internal void ComputeAndCacheCameraCT(string station, string detection, DateTime resultEndTime)
        {
            lock (_cacheLock)
            {
                if (!_detectionLogCache.TryGetValue(station, out var byDetection) ||
                    !byDetection.TryGetValue(detection, out var events))
                    return;

                if (!_perCameraCTCache.TryGetValue(station, out var stationCTs))
                {
                    stationCTs = new Dictionary<string, (double AlgoCT, double ResultCT)>();
                    _perCameraCTCache[station] = stationCTs;
                }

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
                        // 结果阶段CT = 结果阶段结束时间 - 结果阶段开始时间
                        // 优先使用缓存中的 StageEnd，缺失时使用传入的 resultEndTime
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
        }

        /// <summary>
        /// 获取指定工位当前轮次的各检测相机CT值
        /// </summary>
        internal Dictionary<string, (double AlgoCT, double ResultCT)> GetCameraCTCache(string station)
        {
            lock (_cacheLock)
            {
                return _perCameraCTCache.TryGetValue(station, out var cts)
                    ? new Dictionary<string, (double, double)>(cts)
                    : new Dictionary<string, (double, double)>();
            }
        }

        /// <summary>
        /// 清除指定工位的相机CT缓存
        /// </summary>
        internal void ClearCameraCTCache(string station)
        {
            lock (_cacheLock)
            {
                _perCameraCTCache.Remove(station);
            }
        }

        #endregion
    }
}

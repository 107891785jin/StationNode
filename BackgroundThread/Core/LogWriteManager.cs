using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.StationNode.Core;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Samsun.SGamma.StationNode.BackgroundThread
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

        /// <summary>
        /// 文件键分片数量：多个消费者并行写入不同的文件，同一文件键任务路由到同一分片保证顺序
        /// </summary>
        private const int ShardCount = 8;

        private readonly LogWriteShard[] _shards = CreateShards();
        private CancellationTokenSource? _cts;
        private Task[] _processingTasks = Array.Empty<Task>();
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
        private readonly Dictionary<string, List<CachedLogEntry>> _processLogCache = new();

        /// <summary>
        /// 检测事件缓存：工位 → 检测名 → 事件不可变数组，检测到 -----End 时生成检测日志
        /// 使用并发字典+不可变数组，读取完全无锁，写入用原子替换
        /// </summary>
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, ImmutableArray<DetectionEvent>>> _detectionLogCache = new();

        /// <summary>
        /// 触发日志实时写入状态：(工位, 检测名) → (触发计数, 上一次触发时间)
        /// </summary>
        private readonly Dictionary<(string, string), (int Count, DateTime? LastTime)> _triggerLogState = new();

        /// <summary>
        /// 耗时节点缓存：缓存键 → (节点名, 执行时间) 列表
        /// </summary>
        private readonly Dictionary<string, List<(string NodeName, DateTime Time)>> _timingNodeCache = new();

        /// <summary>
        /// 耗时统计缓存：流程名 → (执行次数, 各段统计)
        /// </summary>
        private readonly Dictionary<string, TimingFlowStats> _timingStats = new();

        /// <summary>
        /// 各工位上一轮的 End 时间，用于计算间隔CT（上次End → 当前Start）
        /// </summary>
        private readonly Dictionary<string, DateTime> _lastEndTimePerStation = new();

        /// <summary>
        /// 各工位当前轮次的各检测相机CT值：工位 → (检测名 → 算法阶段CT, 结果阶段CT)
        /// 在检测缓存清除前计算并保存，供时间日志生成时使用
        /// 使用并发字典，读取完全无锁
        /// </summary>
        private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, (double AlgoCT, double ResultCT)>> _perCameraCTCache = new();

        /// <summary>流程日志缓存锁：保护 _processLogCache 与 _lastEndTimePerStation</summary>
        private readonly object _processLogCacheLock = new();
        /// <summary>触发日志状态锁：保护 _triggerLogState</summary>
        private readonly object _triggerLogStateLock = new();
        /// <summary>耗时节点缓存锁：保护 _timingNodeCache</summary>
        private readonly object _timingNodeCacheLock = new();
        /// <summary>耗时统计锁：保护 _timingStats</summary>
        private readonly object _timingStatsLock = new();

        /// <summary>
        /// 流程日志缓冲区（仅缓冲检测相关条目）：按工位分组，写入前排序，解决多相机并发导致的时序错乱
        /// 滑动窗口策略：count >= MaxSize 立即刷盘；50ms 内有新条目则重置定时器，超时自动刷盘
        /// </summary>
        private readonly Dictionary<string, ProcessLogBuffer> _processLogBuffers = new();
        private readonly object _processLogBufferLock = new();
        private System.Threading.Timer? _processLogBufferTimer;
        private const int ProcessLogBufferMaxSize = 50;
        private const int ProcessLogBufferFlushIntervalMs = 100;

        private int _bufferSortOrderCounter;

        #endregion

        #region 属性

        public bool IsRunning => _processingTasks.Any(t => t != null && !t.IsCompleted);
        public int PendingTaskCount => _shards.Sum(s => s.Queue.Count);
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

                var token = _cts.Token;
                _processingTasks = Enumerable.Range(0, ShardCount)
                    .Select(i => Task.Run(() => ProcessShardAsync(_shards[i], token)))
                    .ToArray();

                AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

                BackgroundThreadLog.Info($"日志后台线程已启动，共 {ShardCount} 个分片消费者并行写入（同文件键保序）");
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

            Task[] processingTasksToWait = null;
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

                processingTasksToWait = _processingTasks;
                ctsToDispose = _cts;

                _cts?.Cancel();
                foreach (var shard in _shards)
                    shard.Signal.Release();
                AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;

                _cts = null;
                _processingTasks = Array.Empty<Task>();
            }

            // 同步等待处理线程结束
            bool allCompleted = false;
            try
            {
                if (processingTasksToWait != null)
                    allCompleted = Task.WaitAll(processingTasksToWait, GetStopWaitTimeout());
                else
                    allCompleted = true;
            }
            catch (AggregateException)
            {
                allCompleted = false;
            }

            // 同步刷盘缓冲区
            StopBufferTimer();
            FlushAllProcessLogBuffers();

            if (allCompleted)
            {
                // 消费者已全部退出：排空残留队列后才允许释放取消源
                DrainRemainingTasks();
                ctsToDispose?.Dispose();
            }
            else
            {
                // 消费者仍在运行：排空会与其并发写同一文件，改为跳过并保留取消源，
                // 避免 Dispose 后消费者下一次 WaitAsync 抛 ObjectDisposedException 导致分片线程死亡
                BackgroundThreadLog.ErrorAlways("日志后台线程未在超时时间内退出，已跳过队列排空并保留取消源，剩余日志可能滞留，请检查磁盘/杀毒占用");
            }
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
            EnqueueTask(task);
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
            if (request.LogType == LogTypeNames.ProcessLog && request.StationName != LogTypeNames.CommonStation)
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
            // 先计数再入队：入队可能因停机/积压降级为同步执行，同步路径完成时会扣减计数
            Interlocked.Add(ref _pendingTextLogEntryCount, task.EntryCount);
            EnqueueTask(task);
            BackgroundThreadLog.Info($"[TextLogWriter] 请求已入队，队列大小: {PendingTaskCount}, 待写入日志条目总数={TotalPendingLogEntryCount}");

            CheckBufferEntryCountThreshold();
        }

        /// <summary>
        /// 同步写入文本日志（直接执行写入任务，不经过队列），用于崩溃时防止日志丢失
        /// </summary>
        public void WriteTextLogSync(LogWriteRequest request)
        {
            if (request == null
                || string.IsNullOrWhiteSpace(request.OutputRootDirectory)
                || string.IsNullOrWhiteSpace(request.StationName)
                || string.IsNullOrWhiteSpace(request.LogType)
                || request.Entries == null || request.Entries.Count == 0)
            {
                BackgroundThreadLog.Warning("[TextLogWriter] 同步写入请求参数不完整，跳过");
                return;
            }

            try
            {
                var task = new TextLogWriteTask(request);
                task.ExecuteAsync().Wait();
                BackgroundThreadLog.Info($"[TextLogWriter] 同步写入完成: 工位={request.StationName}, 类型={request.LogType}, 条目数={task.EntryCount}");
            }
            catch (Exception ex)
            {
                BackgroundThreadLog.Error($"[TextLogWriter] 同步写入失败: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 向所有工位的流程日志写入生命周期日志（如 -----打开 / -----关闭）
        /// </summary>
        public void WriteLifecycleLogToAllStations(string content)
        {
            try
            {
                var stationNames = StationParameterService.GetStationsWithProcesses();
                var now = DateTime.Now;

                foreach (var station in stationNames)
                {
                    var request = new LogWriteRequest
                    {
                        OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                        StationName = station,
                        LogType = LogTypeNames.ProcessLog,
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
        /// 单个分片的消费循环：串行处理该分片队列中的任务，保证同文件键任务有序执行
        /// </summary>
        private async Task ProcessShardAsync(LogWriteShard shard, CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await shard.Signal.WaitAsync(cancellationToken);

                    while (shard.Queue.TryDequeue(out var task))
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
                BackgroundThreadLog.Info("日志后台分片线程处理已取消");
            }
            catch (Exception ex)
            {
                BackgroundThreadLog.Error("日志后台分片线程处理循环异常", ex);
                ProcessingError?.Invoke(ex);
            }
        }

        /// <summary>单分片队列积压上限，超过后降级为同步写入，避免内存无界增长</summary>
        private const int MaxPendingTaskCountPerShard = 2000;

        /// <summary>缓冲区定时器创建守卫，避免并发重复创建导致 Timer 泄漏</summary>
        private int _bufferTimerCreating;

        /// <summary>
        /// 按文件键路由任务到对应分片队列并唤醒消费者。
        /// 停机中或分片积压超限时降级为同步写入，保证日志不丢且队列不再增长。
        /// </summary>
        /// <returns>true=已入队；false=已同步执行（调用方无需再按异步完成处理）</returns>
        private bool EnqueueTask(LogWriteTask task)
        {
            if (task == null)
                return false;

            var shard = _shards[GetShardIndex(task.FileKey)];
            bool isStopping = Volatile.Read(ref _isStopping) == 1;

            if (isStopping || shard.Queue.Count >= MaxPendingTaskCountPerShard)
            {
                ExecuteTaskInline(task, isStopping ? "停机中" : "队列积压超限");
                return false;
            }

            shard.Queue.Enqueue(task);
            shard.Signal.Release();
            return true;
        }

        /// <summary>
        /// 同步执行任务（兜底路径）：计数与异步路径保持一致，异常不外抛
        /// </summary>
        private void ExecuteTaskInline(LogWriteTask task, string reason)
        {
            try
            {
                task.ExecuteAsync().GetAwaiter().GetResult();
                Interlocked.Increment(ref _completedTaskCount);
                ReleasePendingCount(task);
                TaskCompleted?.Invoke(task.Description, true, null);
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _failedTaskCount);
                ReleasePendingCount(task);
                BackgroundThreadLog.Error($"任务执行失败(同步兜底-{reason}): {task.Description}", ex);
                TaskCompleted?.Invoke(task.Description, false, ex);
            }
        }

        /// <summary>
        /// 扣减待写入条目计数（仅文本任务计过数）
        /// </summary>
        private void ReleasePendingCount(LogWriteTask task)
        {
            if (task is TextLogWriteTask textTask)
                Interlocked.Add(ref _pendingTextLogEntryCount, -textTask.EntryCount);
        }

        /// <summary>
        /// 计算文件键对应的分片索引
        /// </summary>
        private static int GetShardIndex(string fileKey)
        {
            var hash = fileKey?.GetHashCode() ?? 0;
            return (int)(((uint)hash) % ShardCount);
        }

        /// <summary>
        /// 排空队列中剩余任务
        /// </summary>
        private void DrainRemainingTasks()
        {
            foreach (var shard in _shards)
            {
                while (shard.Queue.TryDequeue(out var task))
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

            if (_processingTasks.Any(t => t != null && !t.IsCompleted))
            {
                _cts?.Cancel();
                foreach (var shard in _shards)
                    shard.Signal.Release();
            }

            // 先等待消费者退出，再刷盘与排空，避免两个写者并发写同一文件
            try
            {
                var pendingTasks = _processingTasks.Where(t => t != null).ToArray();
                if (pendingTasks.Length > 0)
                    Task.WaitAll(pendingTasks, GetStopWaitTimeout());
            }
            catch (AggregateException) { }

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
                        // 不再从后台线程直接弹 UI 提示（避免非 UI 线程操作界面/与 UI 线程互等），
                        // 由订阅 BufferEntryCountExceeded 的界面侧自行切线程展示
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
                var paramModel = BackgroundThread.StartUp.ParamModel;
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
                        // 时间日志任务同样占用待写入计数，否则完成时的扣减会让计数永久负漂移
                        Interlocked.Add(ref _pendingTextLogEntryCount, task.EntryCount);
                        EnqueueTask(task);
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
        /// 清空流程日志缓存（用于测试或异常恢复），同时清除触发去重记录、触发日志状态、检测日志缓存和流程日志缓冲区
        /// </summary>
        public void ClearLogCache()
        {
            lock (_processLogCacheLock)
            {
                _processLogCache.Clear();
                _lastEndTimePerStation.Clear();
            }
            lock (_triggerLogStateLock)
            {
                _triggerLogState.Clear();
            }
            lock (_timingNodeCacheLock)
            {
                _timingNodeCache.Clear();
            }
            lock (_timingStatsLock)
            {
                _timingStats.Clear();
            }

            // 并发字典无需锁，直接清除
            _detectionLogCache.Clear();
            _perCameraCTCache.Clear();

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
        /// 清除指定工位和检测名的触发日志状态（单相机重置时调用）
        /// </summary>
        public void ClearTriggerTracking(string station, string detection)
        {
            lock (_triggerLogStateLock)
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
            lock (_timingNodeCacheLock)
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
            lock (_timingNodeCacheLock)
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
            lock (_timingNodeCacheLock)
            {
                _timingNodeCache.Remove(cacheKey);
            }
        }

        #endregion

        #region 耗时统计追踪

        /// <summary>
        /// 记录耗时段统计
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
        /// 递增执行计数并返回新值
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
        /// 获取耗时统计数据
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
        /// 重置耗时统计
        /// </summary>
        public void ResetTimingStats(string flowKey)
        {
            lock (_timingStatsLock)
            {
                _timingStats.Remove(flowKey);
            }
        }

        #endregion
        /// </summary>
        internal void EnqueueDetectionProcessLog(string stationName, string cameraName, string content, DateTime time)
        {
            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = stationName,
                LogType = LogTypeNames.ProcessLog,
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

            // 工位名归一后再作为缓冲区键，保证同一工位的不同语言写法共用一份缓冲与同一份文件
            var stationName = LogFileHelper.NormalizeStationName(request.StationName);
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

                    // 正文原样入缓冲：不做转义替换，保证审计内容与生成内容完全一致
                    buffer.Entries.Add(new LogEntryWithTime(entry.TimeValue, entry.Content, entry.SkipTimeStamp)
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
            if (Volatile.Read(ref _processLogBufferTimer) != null)
                return;

            // 单线程创建：Interlocked 守卫避免并发下创建两个 Timer 并泄漏其中一个
            if (Interlocked.CompareExchange(ref _bufferTimerCreating, 1, 0) != 0)
                return;

            try
            {
                if (_processLogBufferTimer == null)
                {
                    _processLogBufferTimer = new System.Threading.Timer(
                        OnProcessLogBufferTimer, null,
                        ProcessLogBufferFlushIntervalMs,
                        ProcessLogBufferFlushIntervalMs);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _bufferTimerCreating, 0);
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
                LogType = LogTypeNames.ProcessLog,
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
            EnqueueTask(task);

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
        /// 缓存检测事件，按工位 → 检测名 → 事件不可变数组三层结构存储
        /// 使用并发字典+不可变数组，写入通过 AddOrUpdate 原子替换，无需加锁
        /// </summary>
        internal void CacheDetectionEvent(DetectionContext ctx, List<DetectionEvent> events)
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
        /// 清除指定检测上一轮的残留事件（新一轮首个检测阶段开始、缓存本轮StageStart之前调用）。
        /// 必须早于本轮首个 StageStart 入缓存，否则会把本轮第一个算法阶段的开始事件一并清掉，
        /// 导致检测日志缺失"算法阶段1"（其StageEnd变成孤儿事件）。
        /// </summary>
        internal void ResetDetectionEvents(string station, string detection)
        {
            if (!_detectionLogCache.TryGetValue(station, out var byDetection))
                return;

            if (byDetection.TryGetValue(detection, out var existing) && !existing.IsDefaultOrEmpty)
            {
                BackgroundThreadLog.Info($"[DetectionLog] 新一轮开始，清除上一轮检测事件缓存: 工位={station}, 检测={detection}, 旧事件数={existing.Length}");
                byDetection[detection] = ImmutableArray<DetectionEvent>.Empty;
            }
        }

        /// <summary>
        /// 入队触发日志 Start 行（第一阶段开始时调用）
        /// 重新Start时清除上一轮的触发状态、检测事件缓存，避免触发计数/间隔/CT计算错乱
        /// </summary>
        internal void EnqueueTriggerLogStart(string station, string detection, DateTime startTime)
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
            if (_detectionLogCache.TryGetValue(station, out var byDetection))
            {
                if (byDetection.TryGetValue(detection, out var existing) && !existing.IsDefaultOrEmpty)
                {
                    BackgroundThreadLog.Info($"[DetectionLog] 重新Start，清除上一轮检测事件缓存: 工位={station}, 检测={detection}, 旧事件数={existing.Length}");
                    byDetection[detection] = ImmutableArray<DetectionEvent>.Empty;
                }
            }

            var content = DetectionLogGenerator.GenerateStartLine(station, startTime);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = station,
                LogType = LogTypeNames.TriggerLog,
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
        /// 首次触发（count==0）时自动写入Start行 + 清除上一轮检测事件缓存 + 写"触发开始"流程日志
        /// 同时同步写入触发条目到检测日志
        /// 注意：GetCameraInfo 已将"采集"替换为"检测"，确保检测名一致
        /// </summary>
        /// <returns>首次触发时返回首个触发时间，供节点层按开关决定是否写"触发开始"流程日志；否则返回 null</returns>
        internal DateTime? EnqueueTriggerLogEntries(string station, string detection, List<DateTime> triggerTimes)
        {
            if (triggerTimes == null || triggerTimes.Count == 0)
                return null;

            lock (_triggerLogStateLock)
            {
                var key = (station, detection);
                var (count, lastTime) = _triggerLogState.TryGetValue(key, out var state)
                    ? state
                    : (0, (DateTime?)null);

                // 首次触发：自动写入Start行 + 清除上一轮检测事件缓存
                // 检测日志不再实时写触发条目，统一在结果阶段结束后由缓存事件批量生成
                DateTime? firstTriggerTime = null;
                bool isFirstTrigger = count == 0;
                if (isFirstTrigger)
                {
                    firstTriggerTime = triggerTimes[0];

                    // 注意：此处不能再清检测事件缓存——本轮第一个阶段的 StageSta缺rt 已在此之前入缓存，
                    // 清缓存会导致"算法阶段1"失。上一轮残留事件改由新一轮首个阶段开始时 ResetDetectionEvents 清理。

                    // 写入触发日志Start行
                    var startContent = DetectionLogGenerator.GenerateStartLine(station, firstTriggerTime.Value);
                    var startRequest = new LogWriteRequest
                    {
                        OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                        StationName = station,
                        LogType = LogTypeNames.TriggerLog,
                        DetectionName = detection,
                        Entries = new List<LogEntry>
                        {
                            new LogEntry { TimeValue = firstTriggerTime.Value, Content = startContent, SkipTimeStamp = true }
                        }
                    };
                    EnqueueTextLogWrite(startRequest);
                }

                var content = DetectionLogGenerator.GenerateTriggerLogEntries(
                    triggerTimes, count, lastTime, out int newCount, out DateTime? newLastTime);

                _triggerLogState[key] = (newCount, newLastTime);

                if (!string.IsNullOrWhiteSpace(content))
                {
                    var request = new LogWriteRequest
                    {
                        OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                        StationName = station,
                        LogType = LogTypeNames.TriggerLog,
                        DetectionName = detection,
                        Entries = new List<LogEntry>
                        {
                            new LogEntry { TimeValue = DateTime.Now, Content = content, SkipTimeStamp = true }
                        }
                    };
                    EnqueueTextLogWrite(request);
                }

                return firstTriggerTime;
            }
        }

        /// <summary>
        /// 重置指定工位所有检测的触发计数状态（收到开始信号时调用）
        /// 使下次检测节点执行时视为首次触发，自动写入Start行
        /// 同时重置检测日志触发条目状态
        /// </summary>
        internal void ResetTriggerState(string station)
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
                LogType = LogTypeNames.StageLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = DateTime.Now, Content = sb.ToString(), SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(request);
        }

        /// <summary>
        /// 入队阶段日志 End 行（结果阶段执行完后调用，仅写阶段日志）
        /// </summary>
        internal void EnqueueStageEndLine(string station, string detection, DateTime stageEndTime)
        {
            var stageContent = DetectionLogGenerator.GenerateEndLine(stageEndTime);
            var stageRequest = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = station,
                LogType = LogTypeNames.StageLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = stageEndTime, Content = stageContent, SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(stageRequest);
        }

        /// <summary>
        /// 入队触发日志触发CT行（最后一个算法阶段开始采集到最后一次触发时间后调用）
        /// 触发CT = 首次触发时间到最后一次触发时间的耗时
        /// </summary>
        internal void EnqueueTriggerCT(string station, string detection)
        {
            var allTriggers = GetAllTriggerTimes(station, detection);
            if (allTriggers.Count < 2)
                return;

            var ctContent = DetectionLogGenerator.GenerateTriggerCTLog(allTriggers[0], allTriggers[^1]);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = station,
                LogType = LogTypeNames.TriggerLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = allTriggers[^1], Content = ctContent, SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(request);
        }

        /// <summary>
        /// 入队触发日志End行（最后一个算法阶段开始时调用）
        /// Start和触发条目由每个算法阶段开始时写入，触发CT由最后一个算法阶段开始时写入，End行由最后一个算法阶段补上
        /// </summary>
        internal void EnqueueTriggerLogEnd(string station, string detection, DateTime endTime)
        {
            var endContent = DetectionLogGenerator.GenerateEndLine(endTime);
            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = station,
                LogType = LogTypeNames.TriggerLog,
                DetectionName = detection,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = endTime, Content = endContent, SkipTimeStamp = true }
                }
            };
            EnqueueTextLogWrite(request);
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
                LogType = LogTypeNames.StageLog,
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
        /// 并发字典+不可变数组，读取完全无锁
        /// </summary>
        internal DetectionEvent GetStageStartEvent(string station, string detection, int pairIndex)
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
        /// 获取缓存中该检测的所有阶段配对（开始+结束），按 PairIndex 排序
        /// 并发字典+不可变数组，读取完全无锁
        /// </summary>
        internal List<(DetectionEvent Start, DetectionEvent End)> GetAllStagePairs(string station, string detection)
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
        /// 获取缓存中该工位该检测名的所有触发时间
        /// 并发字典+不可变数组，读取完全无锁
        /// </summary>
        internal List<DateTime> GetAllTriggerTimes(string station, string detection)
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
        /// 生成并入队完整的检测日志（结果节点执行后调用）
        /// 基于缓存事件统一排序生成，确保触发条目与算法阶段/结果阶段按时间正确交错，避免实时写入导致的乱序
        /// </summary>
        internal void GenerateAndEnqueueDetectionLog(string station, string detection, DateTime startTime, DateTime endTime)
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
                        LogType = LogTypeNames.DetectionLog,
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

            // 清除该检测的事件缓存（原子移除）
            byDetection.TryRemove(detection, out _);

            // 加固：外层工位键为空时移除，避免该工位被删除后残留空外层键造成缓存累积
            if (byDetection.IsEmpty)
                _detectionLogCache.TryRemove(station, out _);
        }

        /// <summary>
        /// 计算并保存指定检测相机的CT值（在该检测结果阶段结束时调用）
        /// 仅计算当前检测的CT，避免其他检测结果阶段事件尚未写入时产生不完整数据
        /// 算法阶段CT = 各算法阶段耗时之和（不含结果阶段）
        /// 结果阶段CT = 结果阶段开始到结果阶段结束的耗时
        /// 并发字典+不可变数组，读取和写入均无锁
        /// </summary>
        /// <param name="resultEndTime">结果阶段结束时间（由调用方传入，确保即使缓存中无结束事件也能正确计算）</param>
        internal void ComputeAndCacheCameraCT(string station, string detection, DateTime resultEndTime)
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

        /// <summary>
        /// 获取指定工位当前轮次的各检测相机CT值
        /// 并发字典，读取完全无锁
        /// </summary>
        internal Dictionary<string, (double AlgoCT, double ResultCT)> GetCameraCTCache(string station)
        {
            if (_perCameraCTCache.TryGetValue(station, out var cts))
                return new Dictionary<string, (double, double)>(cts);
            return new Dictionary<string, (double, double)>();
        }

        /// <summary>
        /// 清除指定工位的相机CT缓存
        /// 并发字典，原子移除，无需加锁
        /// </summary>
        internal void ClearCameraCTCache(string station)
        {
            _perCameraCTCache.TryRemove(station, out _);
        }

        #endregion

        /// <summary>
        /// 创建分片队列数组
        /// </summary>
        private static LogWriteShard[] CreateShards()
        {
            var shards = new LogWriteShard[ShardCount];
            for (int i = 0; i < shards.Length; i++)
                shards[i] = new LogWriteShard();
            return shards;
        }

        /// <summary>
        /// 文件键分片：独立队列与信号量，供单个消费者串行消费，保证同文件键写入顺序
        /// </summary>
        private sealed class LogWriteShard
        {
            public readonly ConcurrentQueue<LogWriteTask> Queue = new();
            public readonly SemaphoreSlim Signal = new(0);
        }
    }
}

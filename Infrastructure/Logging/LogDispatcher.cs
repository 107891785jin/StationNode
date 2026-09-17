using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Writers;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging
{
    /// <summary>
    /// 日志分发核心组件：分片队列 + 并发消费者 + 完成/失败计数 + 待写入条目计数 + 阈值告警 + 事件。
    /// 由 <see cref="LogWriteManager"/>（Facade）持有并委托调用。不直接依赖任何业务日志组件。
    /// 停止编排（含缓冲刷盘顺序）由 Facade 负责，本组件仅提供 Start/PrepareStop/Drain 等分发原语。
    /// </summary>
    internal sealed class LogDispatcher
    {
        /// <summary>
        /// 文件键分片数量：多个消费者并行写入不同的文件，同一文件键任务路由到同一分片保证顺序。
        /// </summary>
        private const int ShardCount = 8;

        private readonly LogWriteShard[] _shards = CreateShards();
        private CancellationTokenSource? _cts;
        private Task[] _processingTasks = Array.Empty<Task>();
        private long _completedTaskCount;
        private long _failedTaskCount;
        private readonly object _lock = new();
        private const int BufferEntryCountThreshold = 10000;
        private static readonly TimeSpan StopWaitTimeout = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan DebuggerStopWaitTimeout = TimeSpan.FromMilliseconds(200);
        private int _bufferEntryCountAlertState;
        private long _pendingTextLogEntryCount;

        /// <summary>
        /// 待写入文本日志条目总数（供阈值告警判断；由 Facade 的 ILogSink 转发到本组件的 Add 方法更新）。
        /// </summary>
        public long PendingTextLogEntryCount => Interlocked.Read(ref _pendingTextLogEntryCount);

        /// <summary>待写入文本日志条目总数（int 形式，保留原 LogWriteManager 属性语义）。</summary>
        public int PendingTextLogEntryCountInt => (int)PendingTextLogEntryCount;

        public bool IsRunning => _processingTasks.Any(t => t != null && !t.IsCompleted);
        public int PendingTaskCount => _shards.Sum(s => s.Queue.Count);
        public long CompletedTaskCount => Interlocked.Read(ref _completedTaskCount);
        public long FailedTaskCount => Interlocked.Read(ref _failedTaskCount);

        /// <summary>是否存在仍在运行的消费者任务（进程退出快速判断用）。</summary>
        public bool HasActiveTasks => _processingTasks.Any(t => t != null && !t.IsCompleted);

        /// <summary>任务完成事件（完成成功与否经 bool 区分）。</summary>
        public event Action<string, bool, Exception?>? TaskCompleted;
        /// <summary>处理循环异常事件。</summary>
        public event Action<Exception>? ProcessingError;
        /// <summary>待写入条目总数超过阈值事件。</summary>
        public event Action<int>? BufferEntryCountExceeded;

        /// <summary>
        /// 启动后台写入线程。返回是否本次实际启动（已运行时返回 false 并仅告警，供调用方判定是否需要订阅进程退出）。
        /// </summary>
        public bool Start()
        {
            lock (_lock)
            {
                if (IsRunning)
                {
                    BackgroundThreadLog.Warning("日志后台线程已在运行中，忽略重复启动");
                    return false;
                }

                _cts = new CancellationTokenSource();
                _completedTaskCount = 0;
                _failedTaskCount = 0;

                var token = _cts.Token;
                _processingTasks = Enumerable.Range(0, ShardCount)
                    .Select(i => Task.Run(() => ProcessShardAsync(_shards[i], token)))
                    .ToArray();

                BackgroundThreadLog.Info($"日志后台线程已启动，共 {ShardCount} 个分片消费者并行写入（同文件键保序）");
                return true;
            }
        }

        /// <summary>
        /// 准备同步停止：在锁内取消令牌、唤醒所有消费者并取回待等待任务与待释放的令牌源。
        /// 返回 false 表示当前未在运行（调用方应复位停止标志后直接返回）。
        /// </summary>
        public bool PrepareStop(out Task[] tasksToWait, out CancellationTokenSource? ctsToDispose)
        {
            lock (_lock)
            {
                if (!IsRunning)
                {
                    tasksToWait = null;
                    ctsToDispose = null;
                    return false;
                }

                tasksToWait = _processingTasks;
                ctsToDispose = _cts;

                _cts?.Cancel();
                foreach (var shard in _shards)
                    shard.Signal.Release();

                _cts = null;
                _processingTasks = Array.Empty<Task>();
                return true;
            }
        }

        /// <summary>
        /// 进程退出时的强制停止：若存在活动消费者则取消并唤醒（随后由 Facade 刷盘 + 排空）。
        /// 完全同步执行，不调用 BackgroundThreadLog，避免因 SGammaLog 阻塞导致死锁。
        /// </summary>
        public void ForceStopShutdown()
        {
            if (HasActiveTasks)
            {
                _cts?.Cancel();
                foreach (var shard in _shards)
                    shard.Signal.Release();
            }
        }

        /// <summary>
        /// 排空队列中剩余任务（同步执行，关闭/进程退出时调用）。
        /// </summary>
        public void Drain()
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
                            AddPendingEntryCount(-textTask.EntryCount);
                        }
                    }
                    catch (Exception)
                    {
                        Interlocked.Increment(ref _failedTaskCount);
                        if (task is TextLogWriteTask textTask)
                        {
                            AddPendingEntryCount(-textTask.EntryCount);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 按文件键路由任务到对应分片队列并唤醒消费者。
        /// </summary>
        public void Enqueue(LogWriteTask task)
        {
            var shard = _shards[GetShardIndex(task.FileKey)];
            shard.Queue.Enqueue(task);
            shard.Signal.Release();
        }

        /// <summary>
        /// 累加待写入条目计数，并自动触发阈值告警检查。
        /// </summary>
        public void AddPendingEntryCount(int delta)
        {
            Interlocked.Add(ref _pendingTextLogEntryCount, delta);
            CheckBufferEntryCountThreshold();
        }

        /// <summary>
        /// 单个分片的消费循环：串行处理该分片队列中的任务，保证同文件键任务有序执行。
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
                                AddPendingEntryCount(-textTask.EntryCount);
                            }
                            TaskCompleted?.Invoke(task.Description, true, null);
                        }
                        catch (Exception ex)
                        {
                            Interlocked.Increment(ref _failedTaskCount);
                            if (task is TextLogWriteTask textTask)
                            {
                                AddPendingEntryCount(-textTask.EntryCount);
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

        /// <summary>
        /// 计算文件键对应的分片索引。
        /// </summary>
        private static int GetShardIndex(string fileKey)
        {
            var hash = fileKey?.GetHashCode() ?? 0;
            return (int)(((uint)hash) % ShardCount);
        }

        /// <summary>
        /// 检查等待写入的日志条目总数是否超过阈值。
        /// </summary>
        private void CheckBufferEntryCountThreshold()
        {
            var total = PendingTextLogEntryCountInt;
            if (total > BufferEntryCountThreshold)
            {
                if (Interlocked.CompareExchange(ref _bufferEntryCountAlertState, 1, 0) == 0)
                {
                    try
                    {
                        BackgroundThreadLog.Warning($"[LogWriteManager] 等待写入的日志条目总数超过阈值: {total} > {BufferEntryCountThreshold}");
                        // Infrastructure 不直接弹 UI：超阈值提示由 Bootstrap 订阅 BufferEntryCountExceeded 事件展示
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

        /// <summary>
        /// 创建分片队列数组。
        /// </summary>
        private static LogWriteShard[] CreateShards()
        {
            var shards = new LogWriteShard[ShardCount];
            for (int i = 0; i < shards.Length; i++)
                shards[i] = new LogWriteShard();
            return shards;
        }

        private static TimeSpan GetStopWaitTimeout()
        {
            return Debugger.IsAttached ? DebuggerStopWaitTimeout : StopWaitTimeout;
        }

        /// <summary>
        /// 等待处理线程结束（同步等待，忽略取消聚合异常）。
        /// </summary>
        public static void WaitAll(Task[] tasksToWait)
        {
            try
            {
                if (tasksToWait != null)
                    Task.WaitAll(tasksToWait, GetStopWaitTimeout());
            }
            catch (AggregateException) { }
        }

        /// <summary>
        /// 文件键分片：独立队列与信号量，供单个消费者串行消费，保证同文件键写入顺序。
        /// </summary>
        private sealed class LogWriteShard
        {
            public readonly ConcurrentQueue<LogWriteTask> Queue = new();
            public readonly SemaphoreSlim Signal = new(0);
        }
    }
}
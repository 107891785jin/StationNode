using Samsun.SGamma.StationNode.Application.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Writers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Buffering;
using Samsun.SGamma.StationNode.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Samsun.SGamma.StationNode.Compatibility;

using Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging
{
    /// <summary>
    /// 日志后台写入线程管理器外观（Facade）。保留单例与全部 public/internal 方法签名及零变化行为。
    /// 内部按职责委托给 <see cref="LogDispatcher"/>（分发）、<see cref="ProcessLogBufferCoordinator"/>（流程日志缓冲排序）、
    /// <see cref="ProcessLogCacheStore"/>（流程日志缓存+时间日志）、<see cref="DetectionEventStore"/>（检测事件+检测日志/相机CT）、
    /// <see cref="TriggerLogTracker"/>（触发日志实时追踪）与 <see cref="TimingLogAggregator"/>（耗时节点/统计）。
    /// </summary>
    public class LogWriteManager : ILogSink
    {
        #region 单例

        private static readonly Lazy<LogWriteManager> _instance = new(() => new LogWriteManager());

        public static LogWriteManager Instance => _instance.Value;

        private LogWriteManager()
        {
            _dispatcher = new LogDispatcher();
            _detectionEventStore = new DetectionEventStore(this);
            _bufferCoordinator = new ProcessLogBufferCoordinator(this);
            _processLogCacheStore = new ProcessLogCacheStore(this, _detectionEventStore);
            _triggerLogTracker = new TriggerLogTracker(this, _detectionEventStore);
            _timingAggregator = new TimingLogAggregator();
            _logPathProvider = new LogPathProvider();
        }

        #endregion

        #region 字段（组件 + 停止标志）

        private readonly LogDispatcher _dispatcher;
        private readonly ProcessLogBufferCoordinator _bufferCoordinator;
        private readonly ProcessLogCacheStore _processLogCacheStore;
        private readonly DetectionEventStore _detectionEventStore;
        private readonly TriggerLogTracker _triggerLogTracker;
        private readonly TimingLogAggregator _timingAggregator;
        private readonly ILogPathProvider _logPathProvider;

        /// <summary>各工位最近一轮的 MQ 卡控等待时长（毫秒），供生成时间日志时输出互斥等待CT</summary>
        private readonly ConcurrentDictionary<string, double> _mqWaitTimePerStation = new ConcurrentDictionary<string, double>();
        private int _isStopping;

        /// <summary>日志生命周期状态：Running 时允许入队，Stopping/Stopped 时拒绝普通日志</summary>
        private int _state = (int)LogManagerState.Stopped;

        private LogManagerState State => (LogManagerState)Volatile.Read(ref _state);

        #endregion

        #region 属性

        public bool IsRunning => _dispatcher.IsRunning;
        public int PendingTaskCount => _dispatcher.PendingTaskCount;
        public long CompletedTaskCount => _dispatcher.CompletedTaskCount;
        public long FailedTaskCount => _dispatcher.FailedTaskCount;
        public int PendingTextLogEntryCount => _dispatcher.PendingTextLogEntryCountInt;
        public int TotalPendingLogEntryCount => _dispatcher.PendingTextLogEntryCountInt;

        #endregion

        #region 事件（转发到 LogDispatcher）

        public event Action<string, bool, Exception?>? TaskCompleted
        {
            add => _dispatcher.TaskCompleted += value;
            remove => _dispatcher.TaskCompleted -= value;
        }

        public event Action<Exception>? ProcessingError
        {
            add => _dispatcher.ProcessingError += value;
            remove => _dispatcher.ProcessingError -= value;
        }

        public event Action<int>? BufferEntryCountExceeded
        {
            add => _dispatcher.BufferEntryCountExceeded += value;
            remove => _dispatcher.BufferEntryCountExceeded -= value;
        }

        #endregion

        #region ILogSink 显式实现（供各组件下行调用）

        void ILogSink.Enqueue(LogWriteRequest request) => EnqueueTextLogWrite(request);

        void ILogSink.EnqueueDirect(LogWriteTask task) => _dispatcher.Enqueue(task);

        void ILogSink.AddPendingEntryCount(int delta) => _dispatcher.AddPendingEntryCount(delta);

        long ILogSink.PendingTextLogEntryCount => _dispatcher.PendingTextLogEntryCount;

        #endregion

        #region 公开方法

        /// <summary>
        /// 启动后台写入线程。
        /// </summary>
        public void Start()
        {
            if (Interlocked.CompareExchange(
                    ref _state,
                    (int)LogManagerState.Running,
                    (int)LogManagerState.Stopped)
                != (int)LogManagerState.Stopped)
            {
                return;
            }

            if (_dispatcher.Start())
                AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        }

        /// <summary>
        /// 停止后台写入线程，处理完剩余任务后释放资源。
        /// 注意：完全同步执行，不使用多线程操作，避免关闭时的线程死锁。
        /// </summary>
        public void Stop()
        {
            if (Interlocked.Exchange(ref _isStopping, 1) == 1)
                return;

            // 切换为 Stopping：后续普通日志调用直接拒绝，防止停止期间继续入队
            Interlocked.Exchange(ref _state, (int)LogManagerState.Stopping);

            // 先设置关闭标志，阻止后续所有日志调用
            BackgroundThreadLog.IsShuttingDown = true;

            Task[] processingTasksToWait = null;
            CancellationTokenSource? ctsToDispose = null;

            // 锁内仅做状态检查与必要的同步设置（取消令牌 / 唤醒消费者）
            if (!_dispatcher.PrepareStop(out processingTasksToWait, out ctsToDispose))
            {
                BackgroundThreadLog.IsShuttingDown = false;
                Interlocked.Exchange(ref _state, (int)LogManagerState.Running);
                Interlocked.Exchange(ref _isStopping, 0);
                return;
            }

            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;

            // 同步等待处理线程结束
            LogDispatcher.WaitAll(processingTasksToWait);

            // 同步刷盘缓冲区和排空队列
            _bufferCoordinator.StopTimer();
            _bufferCoordinator.FlushAll();
            _dispatcher.Drain();

            // 清理资源
            ctsToDispose?.Dispose();

            Interlocked.Exchange(ref _state, (int)LogManagerState.Stopped);
        }

        /// <summary>
        /// 判断是否允许接收普通日志：仅 Running 且后台线程未在关闭时返回 true（生命周期末段及关闭中返回 false）。
        /// </summary>
        private bool CanAcceptNormalLog()
        {
            return State == LogManagerState.Running
                && !BackgroundThreadLog.IsShuttingDown;
        }

        /// <summary>
        /// 提交 Excel 写入任务。
        /// </summary>
        public void EnqueueExcelWrite(TimeIntervalExcelWriteRequest request)
        {
            if (!CanAcceptNormalLog())
                return;

            if (request == null || request.Rows == null || !request.Rows.Any())
            {
                BackgroundThreadLog.Warning("[ExcelWriter] 请求为空或无数据，跳过");
                return;
            }

            var task = new ExcelWriteTask(request);
            _dispatcher.Enqueue(task);
            BackgroundThreadLog.Info($"[ExcelWriter] 请求已入队，队列大小: {PendingTaskCount}");
        }

        /// <summary>
        /// 提交文本日志写入任务。流程日志统一走缓冲区排序后批量写入，保证多源并发的时序正确性。
        /// </summary>
        public void EnqueueTextLogWrite(LogWriteRequest request)
        {
            // 生命周期条目（-----打开/-----关闭）必须始终可写，豁免停止状态拦截，
            // 保证关闭/开启工程的生命周期记录不因日志管线停止而丢失
            bool isLifecycle = request?.Entries != null
                && request.Entries.Any(e =>
                    e.Content?.Contains("-----打开") == true ||
                    e.Content?.Contains("-----关闭") == true);

            if (!isLifecycle && !CanAcceptNormalLog())
                return;

            if (request == null
                || string.IsNullOrWhiteSpace(request.StationName)
                || string.IsNullOrWhiteSpace(request.LogType)
                || request.Entries == null || request.Entries.Count == 0)
            {
                BackgroundThreadLog.Warning("[TextLogWriter] 请求参数不完整，跳过");
                return;
            }

            // 对未显式指定日志根目录的请求统一填充默认路径，避免依赖 Models 层的静态路径
            if (string.IsNullOrWhiteSpace(request.OutputRootDirectory))
            {
                request.OutputRootDirectory = _logPathProvider.RootDirectory;
            }

            // 流程日志统一走缓冲区（生命周期条目除外），解决多源并发时序错乱
            if (request.LogType == LogTypeNames.ProcessLog && request.StationName != LogTypeNames.CommonStation)
            {
                if (!isLifecycle)
                {
                    _bufferCoordinator.BufferProcessLogEntries(request);
                    return;
                }
            }

            var task = new TextLogWriteTask(request);
            _dispatcher.Enqueue(task);
            _dispatcher.AddPendingEntryCount(task.EntryCount);
            BackgroundThreadLog.Info($"[TextLogWriter] 请求已入队，队列大小: {PendingTaskCount}, 待写入日志条目总数={TotalPendingLogEntryCount}");
        }

        /// <summary>
        /// 同步写入文本日志（直接执行写入任务，不经过队列），用于崩溃时防止日志丢失。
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
        /// 向所有工位的流程日志写入生命周期日志（如 -----打开 / -----关闭）。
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
                        OutputRootDirectory = _logPathProvider.RootDirectory,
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

        /// <summary>
        /// 同步向所有工位的流程日志写入生命周期日志（如 -----关闭）。
        /// 直接同步落盘、绕过日志管线停止状态与队列，确保进程关闭阶段的生命周期记录必然写入。
        /// </summary>
        public void WriteLifecycleLogToAllStationsSync(string content)
        {
            try
            {
                var stationNames = StationParameterService.GetStationsWithProcesses();
                var now = DateTime.Now;

                foreach (var station in stationNames)
                {
                    var request = new LogWriteRequest
                    {
                        OutputRootDirectory = _logPathProvider.RootDirectory,
                        StationName = station,
                        LogType = LogTypeNames.ProcessLog,
                        Entries = new List<LogEntry>
                        {
                            new LogEntry { TimeValue = now, Content = $"\n\n\n{content}" }
                        }
                    };
                    WriteTextLogSync(request);
                }
            }
            catch (Exception ex)
            {
                BackgroundThreadLog.Error($"同步写入生命周期日志异常: {content}", ex);
            }
        }

        /// <summary>
        /// 清空流程日志缓存（用于测试或异常恢复），同时清除触发去重记录、触发日志状态、检测日志缓存和流程日志缓冲区。
        /// 注意：流程静态状态（ProcessFlowState）不再由本类清理，交由 Application 层 RuntimeResetCoordinator 统一编排，
        /// 避免 Infrastructure 反向依赖 Feature。
        /// </summary>
        public void ClearLogCache()
        {
            _bufferCoordinator.ClearBuffers();
            _processLogCacheStore.ClearCache();
            _triggerLogTracker.ClearState();
            _timingAggregator.ClearCache();
            _detectionEventStore.ClearCache();

            BackgroundThreadLog.Info("[LogWriteManager] 流程日志、检测日志缓存及缓冲区已清空");
        }

        /// <summary>
        /// 清除工位的触发日志状态（周期结束时调用）。
        /// </summary>
        public void ClearTriggerTracking(string station) => _triggerLogTracker.ClearTriggerTracking(station);

        /// <summary>
        /// 清除指定工位和检测名的触发日志状态（单相机重置时调用）。
        /// </summary>
        public void ClearTriggerTracking(string station, string detection) => _triggerLogTracker.ClearTriggerTracking(station, detection);

        #region 耗时节点缓存

        public void CacheTimingNode(string cacheKey, string nodeName, DateTime time) => _timingAggregator.CacheTimingNode(cacheKey, nodeName, time);

        public (string NodeName, DateTime Time)? GetPreviousTimingNode(string cacheKey) => _timingAggregator.GetPreviousTimingNode(cacheKey);

        public void ClearTimingNodes(string cacheKey) => _timingAggregator.ClearTimingNodes(cacheKey);

        #endregion

        #region 耗时统计追踪

        public void RecordTimingSegment(string flowKey, int segmentIndex, string fromNode, string toNode, double ms) => _timingAggregator.RecordTimingSegment(flowKey, segmentIndex, fromNode, toNode, ms);

        public int IncrementTimingExecutionCount(string flowKey) => _timingAggregator.IncrementTimingExecutionCount(flowKey);

        public TimingFlowStats GetTimingStats(string flowKey) => _timingAggregator.GetTimingStats(flowKey);

        public void ResetTimingStats(string flowKey) => _timingAggregator.ResetTimingStats(flowKey);

        /// <summary>缓存指定工位最近一轮的 MQ 卡控等待时长（毫秒）</summary>
        internal void CacheMqWaitTime(string stationName, double ms) => _mqWaitTimePerStation[stationName] = ms;

        /// <summary>读取指定工位最近一轮的 MQ 卡控等待时长（毫秒）；无记录返回 null</summary>
        internal double? GetMqWaitTime(string stationName) =>
            _mqWaitTimePerStation.TryGetValue(stationName, out var ms) ? ms : null;

        /// <summary>清除指定工位的 MQ 卡控等待时长缓存</summary>
        internal void ClearMqWaitTime(string stationName) => _mqWaitTimePerStation.TryRemove(stationName, out _);

        #endregion
        #endregion

        #region 内部方法（转发到组件，保留原签名）

        /// <summary>
        /// 缓存流程日志条目，检测到 -----End 时生成时间日志并入队写入（由 TextLogWriteTask 反向调用）。
        /// </summary>
        internal void CacheProcessLogAndGenerateTimeLog(string stationName, string outputRootDirectory, List<LogEntryWithTime> entries)
            => _processLogCacheStore.CacheProcessLogAndGenerateTimeLog(stationName, outputRootDirectory, entries);

        /// <summary>
        /// 向指定工位流程日志写入一条内容（检测内部流程日志）。
        /// </summary>
        internal void EnqueueDetectionProcessLog(string stationName, string cameraName, string content, DateTime time)
        {
            var request = new LogWriteRequest
            {
                OutputRootDirectory = _logPathProvider.RootDirectory,
                StationName = stationName,
                LogType = LogTypeNames.ProcessLog,
                Entries = new List<LogEntry>
                {
                    new LogEntry { TimeValue = time, Content = content }
                }
            };
            EnqueueTextLogWrite(request);
        }

        internal void CacheDetectionEvent(DetectionContext ctx, List<DetectionEvent> events) => _detectionEventStore.CacheDetectionEvent(ctx, events);

        internal void EnqueueTriggerLogStart(string station, string detection, DateTime startTime) => _triggerLogTracker.EnqueueTriggerLogStart(station, detection, startTime);

        internal DateTime? EnqueueTriggerLogEntries(string station, string detection, List<DateTime> triggerTimes) => _triggerLogTracker.EnqueueTriggerLogEntries(station, detection, triggerTimes);

        internal void ResetTriggerState(string station) => _triggerLogTracker.ResetTriggerState(station);

        internal void EnqueueStageLog(string station, string detection, DetectionEvent startEvent, DetectionEvent endEvent, bool includeStart, bool isResultStage, DateTime startTime)
            => _triggerLogTracker.EnqueueStageLog(station, detection, startEvent, endEvent, includeStart, isResultStage, startTime);

        internal void EnqueueStageEndLine(string station, string detection, DateTime stageEndTime) => _triggerLogTracker.EnqueueStageEndLine(station, detection, stageEndTime);

        internal void EnqueueTriggerCT(string station, string detection) => _triggerLogTracker.EnqueueTriggerCT(station, detection);

        internal void EnqueueTriggerLogEnd(string station, string detection, DateTime endTime) => _triggerLogTracker.EnqueueTriggerLogEnd(station, detection, endTime);

        internal void EnqueueStageCTLog(string station, string detection, double totalDurationMs, DateTime displayTime) => _triggerLogTracker.EnqueueStageCTLog(station, detection, totalDurationMs, displayTime);

        internal DetectionEvent GetStageStartEvent(string station, string detection, int pairIndex) => _detectionEventStore.GetStageStartEvent(station, detection, pairIndex);

        internal List<(DetectionEvent Start, DetectionEvent End)> GetAllStagePairs(string station, string detection) => _detectionEventStore.GetAllStagePairs(station, detection);

        internal List<DateTime> GetAllTriggerTimes(string station, string detection) => _detectionEventStore.GetAllTriggerTimes(station, detection);

        internal void GenerateAndEnqueueDetectionLog(string station, string detection, DateTime startTime, DateTime endTime) => _detectionEventStore.GenerateAndEnqueueDetectionLog(station, detection, startTime, endTime);

        internal void ComputeAndCacheCameraCT(string station, string detection, DateTime resultEndTime) => _detectionEventStore.ComputeAndCacheCameraCT(station, detection, resultEndTime);

        internal Dictionary<string, (double AlgoCT, double ResultCT)> GetCameraCTCache(string station) => _detectionEventStore.GetCameraCTCache(station);

        internal void ClearCameraCTCache(string station) => _detectionEventStore.ClearCameraCTCache(station);

        #endregion

        #region 私有方法 - 进程退出处理

        /// <summary>
        /// 进程退出时的处理：取消防片消费者、刷盘缓冲区、排空队列。
        /// 注意：完全同步执行，不调用 BackgroundThreadLog，避免因 SGammaLog 阻塞导致死锁。
        /// </summary>
        private void OnProcessExit(object? sender, EventArgs e)
        {
            if (Interlocked.Exchange(ref _isStopping, 1) == 1)
                return;

            BackgroundThreadLog.IsShuttingDown = true;

            _dispatcher.ForceStopShutdown();

            // 先刷盘缓冲区，再排空队列
            _bufferCoordinator.StopTimer();
            _bufferCoordinator.FlushAll();
            _dispatcher.Drain();
        }

        #endregion
    }
}
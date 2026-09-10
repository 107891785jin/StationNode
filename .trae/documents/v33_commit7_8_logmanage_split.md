# V3.3 Commit 7+8：LogWriteManager 独立组件拆分与 Logging 目录迁移方案

## Context

V3.3 目标版本是"低风险架构升级"。已完成 Commit 1~6（P0/P1 修复、`StationScopeBase`、Features 目录重构、`IStationRuntime`/`IDeviceGateway`、`IStationProvisioningService`），主项目编译 0 错误。

剩余 Commit 7（拆 `LogWriteManager`）与 Commit 8（目录迁移）交织：`BackgroundThread` 需迁入 `Infrastructure/Logging` 并按职责拆分。用户已明确**采用"拆成独立组件类"**而非 `partial` 文件拆分。

当前 `BackgroundThread/Core/LogWriteManager.cs` 约 1500 行单体，6 大职责交织：
1. **日志分发**：`_shards`（8 分片消费者）、`_cts`、计数、`Start/Stop/EnqueueTask`
2. **流程日志缓冲排序**：`BufferProcessLogEntries`、定时器、`FlushProcessLogBuffer`
3. **流程日志缓存+时间日志生成**：`CacheProcessLogAndGenerateTimeLog`、`_processLogCache`、`_lastEndTimePerStation`
4. **检测事件存储+检测日志/相机CT**：`_detectionLogCache`、`_perCameraCTCache`
5. **触发日志追踪**：`_triggerLogState`、`EnqueueTriggerLog*`、阶段日志/CT
6. **耗时节点/统计**：`_timingNodeCache`、`_timingStats`

**核心约束（不得破坏）：**
- 38 个外部调用点（`StartUp`、`Features/*`、`TextLogWriteTask`）的 `LogWriteManager.Instance.xxx` 方法签名与行为必须 100% 不变。
- `TextLogWriteTask.cs:145` 反向调用 `Instance.CacheProcessLogAndGenerateTimeLog` → Facade 必须保留该 public 方法。
- `ClearLogCache` 必须清空所有子组件缓存并调用 `ProcessLogNodeStatement.ClearStaticCache()`。
- 分片路由（`ShardCount=8`、同 FileKey 同分片保序）、`_pendingTextLogEntryCount` 阈值告警、事件 `TaskCompleted/ProcessingError/BufferEntryCountExceeded` 保持。
- namespace 迁移：为最小化改动，**组件与 Facade 统一采用新命名空间 `Samsun.SGamma.StationNode.Infrastructure.Logging`**，其余 `BackgroundThread` 类（Models/Generator/Tasks）**保留原 namespace** 仅物理移动（纯文件移动零行为影响）。

---

## 一、拆分架构（独立组件类，无环依赖）

**解耦原则**：组件不反向引用 `LogWriteManager` 具体类。组件需要"下发写入、累加提交计数、触发阈值告警"时，依赖一个**下行小接口** `ILogSink`：

```csharp
// Infrastructure/Logging/Abstractions/ILogSink.cs
public interface ILogSink
{
    void Enqueue(LogWriteRequest request);          // 文本/Excel 统一入队（含流程日志缓冲拦截）
    void AddPendingEntryCount(int delta);           // 累加待写入条目计数（阈值告警用）
    long PendingTextLogEntryCount { get; }         // 供阈值判断
}
```

`LogWriteManager` 实现 `ILogSink`；各组件构造时注入 `ILogSink`。依赖方向：组件 → ILogSink 接口（向下），Facade → 各组件（向下）。无环。

### 组件清单与职责

| 组件（namespace `…Infrastructure.Logging`） | 职责 / 承载的状态与方法 |
|---|---|
| **`LogDispatcher`** | 纯分发核心：`_shards`/`_cts`/`_processingTasks`/`_completedTaskCount`/`_failedTaskCount`/`EnqueueTask/GetShardIndex`/`CreateShards`/`LogWriteShard`。暴露 `Enqueue(LogWriteTask)`、`Start(cancellation, events)`、`Drain()`、`ShardCount=8`。不直接实现 `ILogSink`。 |
| **`LogWriteManager`（Facade）** | 保留单例 `Instance` 与**全部 public/internal 方法签名**；持有以下组件；实现 `ILogSink`（转发到 `_dispatcher.Enqueue` 并维护自己的 nil 校验/缓冲拦截）；编排 `Start/Stop` 依次调用 dispatcher 与 buffer 生命周期；`ClearLogCache` 遍历各组件清空。 |
| **`ProcessLogBufferCoordinator`** | 流程日志缓冲排序：`_processLogBuffers`/`_processLogBufferTimer`/`_bufferSortOrderCounter`/`BufferProcessLogEntries/FlushProcessLogBuffer/FlushAll/OnTimer/StopTimer`。注入 `ILogSink`（刷盘时 `sink.Enqueue(request)`）。 |
| **`ProcessLogCacheStore`** | `_processLogCache`/`_lastEndTimePerStation`/`SplitEntriesByRound/ProcessSingleRoundEntries/Trim`、时间日志生成。注入 `ILogSink`。承载 Facade 的 `CacheProcessLogAndGenerateTimeLog`（该 public 方法转发到此）。 |
| **`DetectionEventStore`** | `_detectionLogCache`/`_perCameraCTCache`/`CacheDetectionEvent/GenerateAndEnqueueDetectionLog/ComputeAndCacheCameraCT/GetStageStartEvent/GetAllStagePairs/GetAllTriggerTimes/GetCameraCTCache/ClearCameraCTCache`。注入 `ILogSink`。 |
| **`TriggerLogTracker`** | `_triggerLogState`/`EnqueueTriggerLogStart`（清缓存协同）/`EnqueueTriggerLogEntries/ResetTriggerState/ClearTriggerTracking/EnqueueStageLog/EnqueueStageEndLine/EnqueueTriggerCT/EnqueueTriggerLogEnd/EnqueueStageCTLog`。注入 `ILogSink` + 对 `DetectionEventStore` 的清缓存需求 → 通过**注入的小接口 `IDetectionCacheGuard`**（`void ClearCachedEventsFor(station, detection)`）解耦。 |
| **`TimingLogAggregator`** | `_timingNodeCache`/`_timingStats`/`CacheTimingNode/GetPreviousTimingNode/ClearTimingNodes/RecordTimingSegment/IncrementTimingExecutionCount/GetTimingStats/ResetTimingStats`。无日志下发，无注入。 |

### 依赖关系（明确无环）
```
LogWriteManager(Facade) --> LogDispatcher
LogWriteManager --> ProcessLogBufferCoordinator --> ILogSink
LogWriteManager --> ProcessLogCacheStore --> ILogSink
LogWriteManager --> DetectionEventStore --> ILogSink
LogWriteManager --> TriggerLogTracker --> ILogSink, IDetectionCacheGuard
LogWriteManager --> TimingLogAggregator
LogWriteManager : ILogSink (Facade 自己实现，回灌给各组件)
DetectionEventStore : IDetectionCacheGuard (实现方是 Facade 注入的 store)
```
数据流：一切入队最终由 Facade 的 `ILogSink.Enqueue` → `_dispatcher.Enqueue(TextLogWriteTask/ExcelWriteTask)`。

---

## 二、Commit 8：目录迁移（保留 namespace 的纯文件移动）

| 原文件 | 新位置 |
|---|---|
| `BackgroundThread/StartUp.cs` | `Bootstrap/StartUp.cs`（namespace 保留 `…BackgroundThread`） |
| `BackgroundThread/Core/ExcelWriteTask.cs` | `Infrastructure/Logging/Writers/ExcelWriteTask.cs` |
| `BackgroundThread/Core/LogWriteTaskBase.cs` | `Infrastructure/Logging/Writers/LogWriteTaskBase.cs` |
| `BackgroundThread/Core/TextLogWriteTask.cs` | `Infrastructure/Logging/Writers/TextLogWriteTask.cs` |
| `BackgroundThread/Core/ProcessLogBuffer.cs` | `Infrastructure/Logging/Buffering/ProcessLogBuffer.cs` |
| `BackgroundThread/Generator/*.cs` | `Infrastructure/Logging/Generation/*.cs` |
| `BackgroundThread/Models/*.cs` | `Infrastructure/Logging/Models/*.cs` |
| `BackgroundThread/Utility/LogFileHelper.cs` | `Infrastructure/Logging/Writers/LogFileHelper.cs` |
| `BackgroundThread/Utility/BackgroundThreadLog.cs` | `Infrastructure/Logging/Diagnostics/BackgroundThreadLog.cs` |
| `BackgroundThread/Core/LogWriteManager.cs` → 重建 | `Infrastructure/Logging/LogWriteManager.cs`(Facade) + `…/LogDispatcher.cs` + `…/Buffering/ProcessLogBufferCoordinator.cs` + `…/ProcessLogCacheStore.cs` + `…/DetectionEventStore.cs` + `…/TriggerLogTracker.cs` + `…/Logging/TimingLogAggregator.cs` + `…/Abstractions/ILogSink.cs` + `…/Abstractions/IDetectionCacheGuard.cs` |

> `Bootstrap/StartUp.cs` 归属 Bootstrap 更具语义，但 namespace 保持 `…BackgroundThread` 以零改动引用方（`StartUp.ParamModel` 多处被 `using Samsun.SGamma.StationNode.BackgroundThread` 访问；保留 namespace 即可）。

---

## 三、执行顺序

1. 创建 `Infrastructure/Logging` 子目录（Abstractions/Buffering/Generation/Models/Writers/Diagnostics）。
2. 移动 `BackgroundThread` 的非 Manager 类到表内新路径（纯移动，namespace 不变）。（Commit 8 主体）
3. 新建 `ILogSink`、`IDetectionCacheGuard` 下行接口。
4. 新建 `LogDispatcher`，迁移分片消费者/队列/计数/生命周期逻辑，暴露 `Start/Enqueue/Drain`。
5. 依次新建各组件类（ProcessLogBufferCoordinator/ProcessLogCacheStore/DetectionEventStore/TriggerLogTracker/TimingLogAggregator），把原 LogWriteManager 对应方法体**原样迁入**，入队处改走注入的 `ILogSink`。
6. 重写 `LogWriteManager` 为 Facade：保留单例与全部 public/internal 签名，持组件 + 实现 `ILogSink`，编排 `Start/Stop/ClearLogCache`。
7. 删除旧 `BackgroundThread` 空目录。
8. 编译主项目（期望 0 error，仅既存告警）。

---

## 四、验证

- `dotnet build -c Debug` → 0 错误。
- **行为零变化验证**：复跑 `doc/Tests`（82 例，尤其 PhaseHandler/TriggerExceptionWindow/EndResetSignal 用例），确认流程日志/检测日志/触发日志/耗时逻辑不变。
- 待用户启动测试 Agent 全量回归，重点：缓冲刷盘排序、时间日志生成、检测日志/相机CT、触发日志、耗时统计、`Stop` 刷盘、`ClearLogCache` 全清。

> 风险提示：本步骤是 V3.3 最高风险环节。方法体迁移保持逐字复制，仅替换"`EnqueueTask(task)`→`_sink.Enqueue(request)`式改写"与"`this.xxx`→组件自身"的等价改写；每个组件迁移后编译一次，最后全量回归。
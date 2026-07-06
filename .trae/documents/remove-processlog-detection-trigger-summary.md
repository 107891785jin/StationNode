# 移除流程日志中检测流程的触发First/Last与汇总队列节点

## Context

检测日志节点（DetectionLogNode）已独立实现触发时间采集与阶段事件缓存，流程日志（PorcessLogNode）中检测流程的「触发First」「触发Last」「汇总队列」三个节点属于重复采集，且需要在流程日志节点中遍历图像接收节点、调用 `StoreTriggerTimes` 中转存储，链路冗长。

本次改动将这三个节点从流程日志模板中移除，时间日志所需的触发时间改为从检测日志缓存（`_detectionLogCache`）中直接提取。汇总队列的时间点即检测日志中结果节点的结束时间，无需在流程日志中单独打印。

## 改动文件与内容

### 1. `Models\LogTemplateContent.cs` — 移除3个枚举值
- 删除 `CameraTriggerFirst`、`CameraTriggerLast`、`CameraSummaryQueue` 三个枚举成员
- 保留 `CameraDetectLast`（检测Last，仍需在流程日志中记录相机检测完成时间点）

### 2. `Helpers\LogElementNodeHelper.cs` — 精简检测流程模板序列
- `GetLogTemplateSequence` 中 `ProcessType.Detect` 分支只保留 `CameraDetectLast` 一项

### 3. `Core\PorcessLogNodeStatement.cs` — 移除触发时间采集逻辑
- `DetermineLogTime`：移除检测流程的特殊处理分支（index=0/1 时遍历图像节点取 Min/Max、调用 `StoreTriggerTimes`），方法简化为直接返回 `DateTime.Now`；移除不再需要的 `variableScope`、`taskTree` 参数及调用处相应实参
- 移除 `CollectImageReceiveTimes` 方法（仅被 DetermineLogTime 调用，检测日志节点有独立实现不受影响）
- `BuildLogContent`：检测流程 Tab 缩进逻辑保留（现在 index 恒为 0，tabCount 恒为 1），注释更新为仅「检测Last」

### 4. `BackgroundThread\Generator\TimeLogGenerator.cs` — 触发时间改为外部注入
- 移除 `_currentCycleTriggers` 静态字典、`StoreTriggerTimes`、`RetrieveAndClearTriggers` 三个成员
- `Generate` 方法新增参数 `Dictionary<string, List<DateTime>> cameraTriggers`（工位各相机的触发时间列表），移除内部 `RetrieveAndClearTriggers` 调用
- `ExtractTimePoints` 新增 `cameraTriggers` 参数：
  - 移除 `<相机x>触发First`、`<相机x>触发Last` 的正则匹配提取
  - 保留 `<相机x>检测Last` 的提取（仍从流程日志获取）
  - 从 `cameraTriggers` 计算 `CameraTriggerFirst`（每相机最早=Min）、`CameraTriggerLast`（每相机最晚=Max）、`TriggerStartTime`、`TriggerEndTime`
- `BuildTimeLogContent`、`CalcTriggerIntervals`、`TimePointCollection` 结构保持不变（字段含义一致：触发First=最早，触发Last=最晚）

### 5. `BackgroundThread\Core\LogWriteManager.cs` — 从检测缓存提取触发时间并清除缓存
- `CacheProcessLogAndGenerateTimeLog`：在 `-----End` 生成时间日志前，调用新增私有方法 `ExtractCameraTriggers(stationName)` 从 `_detectionLogCache` 提取该工位各相机（检测名）的触发时间列表，传给 `TimeLogGenerator.Generate`
- 新增 `ExtractCameraTriggers`：遍历 `_detectionLogCache[工位]`，对每个检测名提取 `Trigger` 类型事件的时间，去重排序后按检测名（=相机名）返回
- `finally` 块中在移除 `_processLogCache[工位]` 的同时移除 `_detectionLogCache[工位]`，避免跨周期累积（此时检测日志已在结果节点结束时生成完毕，清除安全）

## 时序保证
流程执行顺序：开始流程 → 检测流程 → 结束流程。检测日志在结果节点结束时生成（`GenerateAndEnqueueDetectionLog`），时间日志在结束流程 `-----End` 时生成。因此时间日志生成时检测日志缓存数据已完整且未被清除。

## 验证
1. 编译通过，0 错误
2. 运行检测流程，确认流程日志中检测流程仅输出一行 `<相机x>检测Last`
3. 确认时间日志中触发相关计算项（1.2 机构起步CT、2.1 触发结束→收到结束信号、4.1/4.2 软件CT、5.1/5.2/5.3 相机CT）仍有数据且数值合理
4. 确认检测日志三类日志（触发日志、阶段日志、检测日志）输出正常，不受影响

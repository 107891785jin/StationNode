# 检测日志节点实现计划

## 一、目标与背景

在现有日志节点体系（流程日志 / 警告日志 / 异常日志）基础上新增 **检测日志节点**，用于在检测流程中实时采集以下三类时序数据，并异步写入独立日志文件：

| 日志类型 | 内容 | 用途 |
|---------|------|------|
| 触发日志 | 相邻图像接收事件的间隔、触发异常位置、运动异常停止位置 | 评估触发稳定性，定位机械/电气抖动 |
| 阶段日志 | 算法执行阶段耗时（两个检测节点包裹一个算法阶段） | 定位算法卡顿阶段 |
| 检测日志 | 触发与阶段的时序关联，算法空闲时间分布、算法耽误时间分布 | 综合分析节拍瓶颈 |

### 设计决策（已与用户确认）

1. **节点角色**：统一节点类型，按执行顺序两两自动配对为「阶段开始 / 阶段结束」。无需用户区分开始/结束节点。
2. **触发来源**：自动遍历任务树采集图像接收节点（`ReceiveImageElementNode` / `CameraElementNode`）的输出时间，无需用户手动绑定。
3. **日志关系**：检测日志与现有流程日志、时间日志并存。流程日志中"检测相关流程内容"由检测节点采集，时间日志保持现有逻辑。
4. **检测命名**：从任务树名称提取尖括号内容。如 `[xxx工位]<检测1>` → 检测名为「检测1」，写入子目录 `[工位A]《检测1》`。
5. **结果节点**：检测流程中最后两次「开始/结束」匹配对应结果节点（不参与阶段配对，仅作为流程终结标记）。

### 输出文件结构

```
D:\SAMSUN-Log\SGamma标准日志\
└─ 2026年07月03日\
   ├─ [工位A] 流程日志 10时.txt              (现有)
   ├─ [工位A] 时间日志 10时.txt              (现有)
   ├─ [工位A]《检测1》\
   │   ├─ [工位A]《检测1》 触发日志 10时.txt
   │   ├─ [工位A]《检测1》 阶段日志 10时.txt
   │   └─ [工位A]《检测1》 检测日志 10时.txt
   └─ [工位A]《检测1》\
       └─ ...
```

---

## 二、整体架构

沿用现有 MVVM + Factory + Statement 六件套模式，新增第 4 类日志节点。所有日志仍走 `LogWriteManager` 单例队列异步写入。

### 数据流

```
[检测节点执行]
   │
   ├─ DetectionLogNodeStatement.Run()
   │     ├─ 解析上下文（工位/检测名/配对索引/是否末对）
   │     ├─ 采集图像接收时间（仅阶段开始节点采集）
   │     └─ 构造 DetectionEvent 入缓存
   │
   ▼
[LogWriteManager._detectionLogCache]   工位 → 检测名 → 事件列表
   │
   ├─ 检测到流程日志 -----End 时触发
   ▼
[DetectionLogGenerator.Generate()]
   ├─ 排序统一事件列表
   ├─ 去重触发时间
   ├─ 阶段配对计算耗时
   └─ 生成三类日志内容
   ▼
[LogWriteManager 入队 3 个 TextLogWriteTask]
   ├─ 触发日志（带子目录）
   ├─ 阶段日志（带子目录）
   └─ 检测日志（带子目录）
   ▼
[TextLogWriteTask.WriteLogDirectly()]
   └─ 写入 [工位]《检测名》\ 子目录
```

---

## 三、新建文件清单（8 个）

### 1. `Models\DetectionLogNode.cs`

节点模型，仿 `PorcessLogNode.cs`。

```csharp
public class DetectionLogNode : AElementNode
{
    public override string StrNodeType => "DetectionLogNode";
    public DetectionLogNode() { ... }
    public override IElementNodeInputs Inputs { get; set; }
    public override OutputDefines ... // 执行状态 / 输出文本
}
```

- `StrNodeType = "DetectionLogNode"` 区分于 PorcessLogNode
- Inputs 类型为 `WinDetectionNodeVM`，仅含 `ToolName`

### 2. `ViewModels\WinDetectionNodeVM.cs`

仿 `WinProcessNodeVM.cs`，仅一个 `ToolName` 字段，继承 `DataModelParaBase`，含拷贝构造。

### 3. `Views\WinDetectionNode.xaml` + `WinDetectionNode.xaml.cs`

仿 `WinProcessNode.xaml`，属性面板宽度 360，包含：
- 工具名称输入框
- 使用方法折叠面板（说明节点自动配对规则、触发自动采集、子目录输出格式）

code-behind 六件套：`ShowProperty` / `OnLoaded` / `OnDragWindow` / `BtnConfirm_Click` / `BtnClose_Click` / `OnUnloaded`。

### 4. `Core\DetectionLogNodeFactory.cs`

仿 `PorcessLogNodeFactory.cs`，实现 `IElementFactoryInterface`（约定式自动发现，无需注册）：
- `LoadResource()` 通过 pack URI 加载 Icons.xaml
- `GetIcon()` 调用 `ResourceHelper.GetResource<DrawingImage>("Image_DetectionLog")`
- `CreateNode()` 返回 `DetectionLogNode`
- `CreatePropertyPanel()` 返回 `WinDetectionNode`

### 5. `Core\DetectionLogNodeStatement.cs`

仿 `PorcessLogNodeStatement.cs`，核心执行逻辑：

```csharp
internal class DetectionLogNodeStatement : BaseStatement
{
    internal ExecutionResult InnerRun()
    {
        // 1. 解析上下文
        var ctx = BuildDetectionContext(taskTreeObj);
        //   - 工位名、检测名（尖括号内容）
        //   - 同检测下 DetectionLogNode 前序遍历索引 PairIndex
        //   - 计算 IsStartNode（偶数索引）/ IsEndNode（奇数索引）
        //   - 计算 IsLastPair（最后两次配对为结果节点）

        // 2. 仅阶段开始节点采集触发时间
        if (ctx.IsStartNode && !ctx.IsLastPair)
        {
            var triggerTimes = CollectImageReceiveTimes(variableScope, taskTree);
            // 去重并构造 TriggerEvent
        }

        // 3. 构造 StageEvent（开始/结束各一）
        //    StageName = "阶段{PairIndex/2 + 1}"

        // 4. 入缓存（调用 LogWriteManager.CacheDetectionEvent）
        LogWriteManager.Instance.CacheDetectionEvent(ctx, events);

        // 5. 分配输出
        return ExecutionResult.Success;
    }
}
```

**关键方法**：
- `BuildDetectionContext(taskTreeObj)`：解析工位名、检测名、计算 `PairIndex`、`IsStartNode`、`IsEndNode`、`IsLastPair`、`StageName`
- `CalculateCurrentIndex(taskTree)`：复用 PorcessLogNodeStatement 的前序遍历模式，统计同检测名下 DetectionLogNode 次序
- `CollectImageReceiveTimes(variableScope, taskTree)`：复用现有遍历模式，但仅采集触发时间，去重后入事件列表

### 6. `BackgroundThread\Generator\DetectionLogGenerator.cs`

仿 `TimeLogGenerator.cs`，纯静态类，从缓存事件生成三类日志内容：

```csharp
internal static class DetectionLogGenerator
{
    public static GeneratedLogs Generate(List<DetectionEvent> events, string stationName, string detectionName)
    {
        // 1. 按时间统一排序所有事件
        var sorted = events.OrderBy(e => e.Time).ToList();

        // 2. 分离并去重触发事件
        var triggers = sorted.Where(e => e.Type == EventType.Trigger)
                             .Select(e => e.Time).Distinct().OrderBy(t => t).ToList();

        // 3. 阶段配对（按 PairIndex 配对开始/结束）
        var stagePairs = PairStages(sorted);

        // 4. 构建触发日志：触发间隔列表 + 异常位置标注
        var triggerLog = BuildTriggerLog(triggers);

        // 5. 构建阶段日志：阶段耗时列表 + 卡顿标注
        var stageLog = BuildStageLog(stagePairs);

        // 6. 构建检测日志：时序关联，算法空闲/耽误分布
        var detectionLog = BuildDetectionLog(triggers, stagePairs);

        return new GeneratedLogs { TriggerLog, StageLog, DetectionLog };
    }
}
```

**算法细节**：
- **触发间隔** = `triggers[i] - triggers[i-1]`，超过阈值（如 2×平均间隔）标注「触发异常位置」
- **阶段耗时** = `end.Time - start.Time`，超过阈值标注「算法卡顿位置」
- **算法空闲** = 相邻阶段结束到下一阶段开始的间隔
- **算法耽误** = 阶段开始到上一次触发的间隔（触发等待算法完成）

### 7. `BackgroundThread\Models\DetectionEvent.cs`

事件数据模型：

```csharp
internal enum EventType { Trigger, StageStart, StageEnd }

internal class DetectionEvent
{
    public DateTime Time { get; set; }
    public EventType Type { get; set; }
    public int PairIndex { get; set; }      // 阶段配对索引
    public string StageName { get; set; }   // 阶段名称
}

internal class StagePair
{
    public DetectionEvent Start { get; set; }
    public DetectionEvent End { get; set; }
    public string StageName => Start.StageName;
    public TimeSpan Duration => End.Time - Start.Time;
}

internal class GeneratedLogs
{
    public string TriggerLog { get; set; }
    public string StageLog { get; set; }
    public string DetectionLog { get; set; }
}

internal class DetectionContext
{
    public string StationName { get; set; }
    public string DetectionName { get; set; }
    public int PairIndex { get; set; }
    public bool IsStartNode => PairIndex % 2 == 0;
    public bool IsEndNode => PairIndex % 2 == 1;
    public bool IsLastPair { get; set; }
    public string StageName => $"阶段{PairIndex / 2 + 1}";
}
```

---

## 四、修改文件清单（7 个）

### 1. `BackgroundThread\Models\LogWriteRequest.cs`

新增 `DetectionName` 属性，用于子目录路径构建：

```csharp
public class LogWriteRequest
{
    public string OutputRootDirectory { get; set; } = @"D:\SAMSUN-Log\SGamma标准日志";
    public string StationName { get; set; } = "默认工位";
    public string LogType { get; set; } = "流程日志";
    public string DetectionName { get; set; }  // 新增：检测名，用于子目录
    public IList<LogEntry> Entries { get; set; } = new List<LogEntry>();
}
```

### 2. `BackgroundThread\Core\TextLogWriteTask.cs`

`WriteLogWriteTask` 工厂方法新增对检测日志类型的子目录处理：

```csharp
private void WriteLogDirectly()
{
    // 现有日期目录构建
    var dateDirectory = Path.Combine(_request.OutputRootDirectory, $"{hourTime:yyyy年MM月dd日}");

    // 新增：检测日志类型使用子目录
    string fileDirectory = dateDirectory;
    if (!string.IsNullOrEmpty(_request.DetectionName))
    {
        var subDirName = $"[{safeStation}]《{SanitizeFileNamePart(_request.DetectionName)}》";
        fileDirectory = Path.Combine(dateDirectory, subDirName);
    }
    Directory.CreateDirectory(fileDirectory);

    var fileName = $"[{safeStation}]《{_request.DetectionName}》 {safeLogType} {hourTime:HH}时.txt";
    // 或保持现有文件名格式（不含检测名）当 DetectionName 为空

    var baseFilePath = Path.Combine(fileDirectory, fileName);

    // ... 其余现有写入逻辑

    // 检测日志缓存钩子（流程日志的检测节点事件入缓存）
    if (safeLogType == "流程日志" && safeStation != "公共")
    {
        LogWriteManager.Instance.CacheProcessLogAndGenerateTimeLog(...);
    }
}
```

### 3. `BackgroundThread\Core\LogWriteManager.cs`

新增检测事件缓存与生成入口：

```csharp
// 新增三层缓存：工位 → 检测名 → 事件列表
private readonly Dictionary<string, Dictionary<string, List<DetectionEvent>>> _detectionLogCache = new();

internal void CacheDetectionEvent(DetectionContext ctx, List<DetectionEvent> events)
{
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

// 修改现有 CacheProcessLogAndGenerateTimeLog，在检测到 -----End 时同时触发检测日志生成
internal void CacheProcessLogAndGenerateTimeLog(string stationName, string outputRootDirectory, List<LogEntryWithTime> entries)
{
    lock (_cacheLock)
    {
        // ... 现有流程日志缓存与时间日志生成 ...

        var hasEnd = entries.Any(e => e.Content?.Contains("-----End") == true);
        if (hasEnd)
        {
            // 现有时间日志生成
            var timeLogEntries = TimeLogGenerator.Generate(cache, stationName);
            // 入队时间日志 ...

            // 新增：检测日志生成（遍历该工位下所有检测名）
            if (_detectionLogCache.TryGetValue(stationName, out var byDetection))
            {
                foreach (var (detectionName, eventList) in byDetection)
                {
                    if (eventList.Count == 0) continue;
                    var generated = DetectionLogGenerator.Generate(eventList, stationName, detectionName);
                    EnqueueDetectionLogWrite(stationName, detectionName, outputRootDirectory, generated);
                }
                _detectionLogCache.Remove(stationName);
            }

            _processLogCache.Remove(stationName);
        }
    }
}

private void EnqueueDetectionLogWrite(string station, string detection, string root, GeneratedLogs logs)
{
    var now = DateTime.Now;
    foreach (var (logType, content) in new[]
    {
        ("触发日志", logs.TriggerLog),
        ("阶段日志", logs.StageLog),
        ("检测日志", logs.DetectionLog),
    })
    {
        if (string.IsNullOrEmpty(content)) continue;
        LogWriteManager.Instance.EnqueueTextLogWrite(new LogWriteRequest
        {
            OutputRootDirectory = root,
            StationName = station,
            LogType = logType,
            DetectionName = detection,
            Entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = now, Content = content, SkipTimeStamp = true }
            }
        });
    }
}
```

### 4. `Helpers\LogElementNodeHelper.cs`

新增检测名提取方法：

```csharp
/// <summary>
/// 从任务树名称提取检测名（尖括号内容）
/// 如 "[xxx工位]<检测1>" → "检测1"
/// </summary>
public static string GetDetectionName(string taskTreeName)
{
    if (string.IsNullOrEmpty(taskTreeName)) return string.Empty;
    int start = taskTreeName.IndexOf('<');
    int end = taskTreeName.IndexOf('>');
    if (start >= 0 && end > start)
    {
        return taskTreeName.Substring(start + 1, end - start - 1);
    }
    return string.Empty;
}

/// <summary>
/// 判断任务树是否为检测流程（名称包含"检测"关键字）
/// </summary>
public static bool IsDetectionProcess(string taskTreeName)
{
    return taskTreeName?.Contains("检测") == true;
}
```

### 5. `Resources\Icons.xaml`

新增检测日志图标（用户偏好：清晰视觉层次、高辨识度）：

```xml
<!-- 检测日志图标：菱形 + 内部时钟刻度（区别于流程日志的文档样式） -->
<Geometry x:Key="Geometry_DetectionLog">M12 2 L22 12 L12 22 L2 12 Z M12 7 V12 L15 14</Geometry>
<DrawingImage x:Key="Image_DetectionLog">
    <DrawingImage.Drawing>
        <DrawingGroup>
            <GeometryDrawing Geometry="M12 2 L22 12 L12 22 L2 12 Z">
                <GeometryDrawing.Pen>
                    <Pen Brush="Black" Thickness="1.6" />
                </GeometryDrawing.Pen>
            </GeometryDrawing>
            <GeometryDrawing Geometry="M12 7 V12 L15 14">
                <GeometryDrawing.Pen>
                    <Pen Brush="Black" Thickness="1.6" />
                </GeometryDrawing.Pen>
            </GeometryDrawing>
        </DrawingGroup>
    </DrawingImage.Drawing>
</DrawingImage>
```

图标采用菱形外框 + 时钟指针，与流程日志（文档样式）、警告日志（三角）、异常日志（圆圈）形成明确视觉区分，体现"时序检测"语义。

### 6. `Samsun.SGamma.FlowTools.LogElementNode.csproj`

新增 WinDetectionNode.xaml.cs 的 Compile Update：

```xml
<ItemGroup>
  <Compile Update="Views\WinProcessNode.xaml.cs"><SubType>Code</SubType></Compile>
  <Compile Update="Views\WinWarningNode.xaml.cs"><SubType>Code</SubType></Compile>
  <Compile Update="Views\WinExceptionNode.xaml.cs"><SubType>Code</SubType></Compile>
  <Compile Update="Views\WinDetectionNode.xaml.cs"><SubType>Code</SubType></Compile>  <!-- 新增 -->
</ItemGroup>
```

### 7. `BackgroundThread\Generator\TimeLogGenerator.cs`

**优化点**：现有 `ExtractTimePoints` 通过字符串包含匹配提取时间点，存在重复匹配和性能问题。

- 提取时间点逻辑改用更精确的模板字符串匹配（`LogTemplateContent` 枚举的 `GetChineseName()` 而非硬编码字符串）
- 消除重复的时间点累加（同一时间点被多个模板匹配的情况）
- 保持对外接口 `Generate(entries, stationName)` 不变

此优化为附带改进，不改变时间日志输出格式。

---

## 五、实现顺序

按依赖关系分 5 个阶段：

### 阶段 1：基础模型与资源（无依赖）
1. `DetectionEvent.cs` - 事件模型
2. `LogWriteRequest.cs` - 新增 DetectionName
3. `LogElementNodeHelper.cs` - 新增 GetDetectionName / IsDetectionProcess
4. `Icons.xaml` - 新增图标
5. `csproj` - 新增 Compile Update

### 阶段 2：节点 UI 层（依赖阶段 1）
6. `DetectionLogNode.cs` - 节点模型
7. `WinDetectionNodeVM.cs` - 视图模型
8. `WinDetectionNode.xaml` + `.xaml.cs` - 视图
9. `DetectionLogNodeFactory.cs` - 工厂

### 阶段 3：生成器与缓存（依赖阶段 1）
10. `DetectionLogGenerator.cs` - 三类日志生成
11. `LogWriteManager.cs` - 检测事件缓存 + 生成入口
12. `TextLogWriteTask.cs` - 子目录写入

### 阶段 4：节点执行语句（依赖阶段 2、3）
13. `DetectionLogNodeStatement.cs` - 核心执行逻辑

### 阶段 5：附带优化
14. `TimeLogGenerator.cs` - 优化时间点提取

---

## 六、验证策略

1. **编译验证**：构建项目，确保无编译错误
2. **插件加载验证**：通过 PostBuild xcopy 到宿主目录，启动宿主确认检测日志节点出现在节点面板
3. **节点放置验证**：在检测流程中放置两个检测日志节点（包裹算法阶段），打开属性面板确认 ToolName 编辑正常
4. **日志生成验证**：
   - 运行一次完整检测流程（含触发、阶段、结束）
   - 检查 `D:\SAMSUN-Log\SGamma标准日志\{日期}\[工位]《检测名》\` 子目录是否生成三个日志文件
   - 检查触发日志包含间隔列表与异常标注
   - 检查阶段日志包含耗时与卡顿标注
   - 检查检测日志包含时序关联内容
   - 检查流程日志和时间日志保持原有行为不变

---

## 七、风险与注意点

1. **配对索引计算**：前序遍历统计 DetectionLogNode 次序时，需排除其他节点类型。参考 `PorcessLogNodeStatement.CalculateCurrentIndex` 的实现。
2. **触发时间去重**：同一图像接收节点可能被多个检测节点采集，需在 `DetectionLogGenerator` 内按时间 Distinct。
3. **结果节点处理**：最后两次配对为结果节点（IsLastPair），仅作流程终结标记，不参与阶段耗时计算，但仍记录触发时间。
4. **缓存清空时机**：检测事件缓存在 `-----End` 时与流程日志缓存同步清空，确保一次性生成完整日志。
5. **子目录命名安全**：检测名经 `SanitizeFileNamePart` 处理，避免非法字符。
6. **向后兼容**：现有流程日志、警告日志、异常日志的 `DetectionName` 为空，`TextLogWriteTask` 对空 DetectionName 走原有路径，不影响现有日志输出。

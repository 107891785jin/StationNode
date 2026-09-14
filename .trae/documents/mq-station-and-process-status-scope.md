# 工位 MQ 类型配置 + 设置流程状态节点改 Scope（含 MQ 阶段卡控）

## Context

现有工位参数（`WinStationProcessSetting` 的 StationGrid：序号/工位名称/产品数/检测数）只有 `StationInfo{Name,Index,ProductCount,DetectionCount}`；「设置流程状态」节点当前是 Statement 模式（`SetProcessStatusNodeStatement`）。

需求有二：
1. 工位参数增加「类型」下拉框（MQ/飞拍）。当类型为 MQ 时，可配置多个阶段工位（前端/中端/后端…，右键可增加阶段）与阶段超时时间（默认 5s）。
2. 将「设置流程状态」节点改为 **Scope** 类型（可挂子节点，参考刚完成的 `VirtualCodeSetNodeScope`）。当目标状态=1（开始流程）且当前工位是 MQ 时，按**环形卡控**：
   - 阶段列表 `[s0,s1,…,s_{N-1}]`，当前阶段 `s_i` 卡「前一个阶段」`s_{i-1}`（首阶段 `s_0` 卡尾阶段 `s_{N-1}`）。
   - 轮询被卡阶段的「流程状态」变量，直到其 **≠1** 才把当前工位流程状态置为 1 并正常退出（**跳过子节点**）；若在超时时间内一直 **=1**，则**不置 1**、视为异常并执行子节点。

## 实施步骤

### A. 新增工位 MQ 配置持久化 + 运行期读取（新文件 `Helpers/StationMqHelper.cs`）

仿照现有 `Helpers/StationDeviceHelper.cs`（Section `"工位参数"`、`SdkServices.Config.ReadConfig/WriteConfig`、JSON + 双检锁缓存）：

- 内部记录类：`StationMqRecord { string StationName; string Type; List<string> StageNames; int TimeoutMs = 5000; }`
- 配置键：`Section="工位参数"`、`Key="MQ工位配置"`，内存缓存 `Dictionary<string, StationMqRecord>`（忽略大小写 key）。
- 对外方法：
  1. `GetAllRecords()` / `SaveRecords(IEnumerable<StationMqRecord>)` → 供工位界面读取/保存
  2. `IsMq(stationName)` → 是否为 MQ 类型
  3. `GetTimeoutMs(stationName)` → 获取该 MQ 工位的阶段超时毫秒数
  4. **`GetBlockedStageName(currentStationName)`** → 查询当前工位对应的**被卡阶段工位名称**（环形：`stages[i=0] → stages[N-1]`；`stages[i>0] → stages[i-1]`；列表少于2阶段或找不到 → 返回 `null`）

### B. 扩展 `ViewModels/StationInfo.cs`

新增可绑定、可持久化字段（拷贝构造一并同步）：
- `StationType`（string，默认 `"飞拍"`）
- `StageNames`（`ObservableCollection<string>`）
- `MqTimeoutSec`（double，默认 5）

### C. 工位参数 UI（`Views/WinStationProcessSetting.xaml` + `Views/WinStationProcessSetting.xaml.cs` + `ViewModels/WinStationSettingVM.cs`）

- `StationGrid` 增加「类型」列：`hc:ComboBox`，选项 `飞拍`/`MQ`，`SelectedValue` 绑定 `StationInfo.StationType`。
- 用 `DataGrid.RowDetailsTemplate`：当选中行 `StationType==MQ` 时展开，展示：
  - 「MQ 阶段工位」`ListBox` 绑定 `StageNames`，每项可编辑（下拉候选=项目已有工位，也允许直接输入）；`ListBox.ContextMenu` 提供「增加阶段」菜单项（右键追加一个空阶段）。
  - 「阶段超时(秒)」`hc:NumericUpDown` 绑定 `MqTimeoutSec`（默认 5）。
- `WinStationSettingVM` 新增收集方法（例如 `ParseMqConfigs()`：遍历 `Stations`，有名称且 `Type=="MQ"` 的生成 `StationMqRecord`）。
- 保存：在 `WinStationProcessSetting.xaml.cs` 的 `BtnUpdate_Click` 提交编辑后，除既有 `ApplyStationParameters` 外，调用 `StationMqHelper.SaveRecords(VM.ParseMqConfigs())`（对**全部**工位保存，含已有工位，与新增/Apply 解耦）。

### D. 「设置流程状态」改 Scope

参考已完成的 `Features/VirtualCodeSet/VirtualCodeSetNodeScope.cs`（`: StationScopeBase`）：

- `Features/SetProcessStatus/SetProcessStatusNode.cs`：实现 `IScopeElement`，构造加 `CanHasChildren = true`。
- 新增 `Features/SetProcessStatus/SetProcessStatusNodeScope.cs`：将原 Statement 的 `NodeIdentifier.Resolve`/`ResolveCachedContext`/`ResolveTargetStatus`/`ResetAllStationStatus` 迁入；新增 `public override ExecutionResult Run()`。
- `Features/SetProcessStatus/SetProcessStatusNodeFactory.cs`：`CreateStatement` 返回 `new SetProcessStatusNodeScope(...)`。
- 删除 `Features/SetProcessStatus/SetProcessStatusNodeStatement.cs`（确认无其它引用）。

### E. MQ 卡控逻辑（在 Scope 的 `Run()` 内）

1. 解析 `stationName`、`targetStatus`（复用 `ResolveTargetStatus`）。
2. **仅当** `targetStatus == 1`（开始流程）**且** `StationMqHelper.IsMq(stationName)` 时进入卡控；否则按原逻辑：写目标状态 → `Succeed()` 正常返回（不执行子节点）。初始化流程（`ResetAllStationStatus`）保持原样。
3. 卡控：
   - `blocked = StationMqHelper.GetBlockedStageName(stationName)`；若为 `null`（非MQ / 阶段<2 / 未命中自身列表）→ 直接按原逻辑设置并 `Succeed()`。
   - 被卡工位「流程状态」变量：`VariableHelper.FindGlobalVariables(blocked, "流程状态")`，取首个 `Id`。
   - 轮询：`deadline = now + StationMqHelper.GetTimeoutMs(stationName)`；每次用 `SdkServices.VariableScope.WaitVariable(Cancellation, varId, 50)` 取当前值（转 number，经 `VariableHelper.GetVariableNumberValue` 读取）：
     - 值 **≠1** → 命中超时前完成：把当前工位状态置 1（`VariableHelper.SetGlobalVariableValue(当前状态变量.Id, 1, type)`），`Succeed()` 并返回 `Success`（跳过子节点）。
     - `now >= deadline` 且仍 **=1** → 超时：**不置 1**，`SetResultNG(...)` + `Assign(1, 错误信息)`，返回 `ExecuteChildrenCore()`（执行子节点）。

## 复用的既有设施

- `Helpers/StationDeviceHelper.cs`：持久化/缓存/运行期读取的一整套模式。
- `Helpers/VariableHelper.cs`：`FindGlobalVariables` / `SetGlobalVariableValue`，并补一个 `GetVariableNumberValue(variableId)`（仿 `SetGlobalVariableValue`，用 `SdkServices.VariableScope` 读取运行时值）供卡控轮询使用。
- `Runtime/Execution/StationScopeBase.cs`：`ExecuteChildrenCore` / `Assign` / `SetResultOK` / `SetResultNG`。
- `Features/VirtualCodeSet/VirtualCodeSetNodeScope.cs`：Statement→Scope 改造的参照模板。

## 验证

1. `dotnet build Samsun.SGamma.StationNode.csproj` 无 `error CS/MC`。
2. 工位设置界面：类型下拉可选 MQ/飞拍；MQ 行选中可展开，右键可「增加阶段」，阶段超时默认 5s；保存后 `SdkServices.Config.ReadConfig("工位参数","MQ工位配置")` 存在且含已保存记录。
3. 运行期：开始流程中 MQ 工位的「设置流程状态」节点：
   - 被卡阶段 ≠1 → 当前状态被置 1，正常继续，不执行子节点。
   - 被卡阶段保持 1 超过超时 → 不置 1、执行子节点。

## 采纳的默认（可调整）

- 阶段工位允许「下拉选已有工位 + 手动输入」；下拉候选为项目现有工位名。
- `stages.Count < 2`（单阶段或空）按「无卡控」直接设置并跳过子节点。
- MQ 配置随工位参数界面一起保存，作用于全部工位，不依赖「新增工位」。
# MQ 阶段配置迁移：从「工位管理」迁到「工位参数 → 工位设备配置」

## Context（背景）

当前 MQ 配置（工位类型 飞拍/MQ、MQ 阶段工位列表、阶段超时）只在「工位设置」窗口（`WinStationProcessSetting`）的「工位管理」表（**待新增工位**）中编辑，保存时经 `StationMqHelper.SaveRecords(VM.ParseMqConfigs())` 写入 `StationMqHelper`（配置键 `工位参数/MQ工位配置`，以工位名为 key）。

而「工位参数」窗口（`WinStationSetting`）的「工位设备配置」表（`StationDevices`，来源于**已有工位**，taskname 提取）目前只有 设备/信号监控 两列，不含 MQ。这导致用户找不到 MQ 配置。

本次改造：**MQ 配置彻底迁到「工位参数 → 工位设备配置」表**，并从「工位管理」表移除类型列与 MQ 行展开，两处不再重复配置。

## 方案

### 1. 数据模型 `ViewModels/StationDeviceInfo.cs`
给行模型新增可绑定字段（仿 `StationInfo`）：
- `StationType`（string，默认 `"飞拍"`）
- `StageNames`（`ObservableCollection<string>`）
- `MqTimeoutSec`（double，默认 5）

这些字段驱动「类型」列、MQ 行展开与保存。

### 2. 视图 `Views/WinStationSetting.xaml`（工位参数）
在 `DeviceConfigGrid`（绑定 `StationDevices`）：
- 新增「类型」列：`ComboBox`，选项 `飞拍`/`MQ`（复用 `WinStationProcessSetting` 中的 `StationTypes` `<x:Array>` 写法），`SelectedItem="{Binding StationType, UpdateSourceTrigger=PropertyChanged}"`。
- 增加 `DataGrid.RowDetailsTemplate`：当行 `StationType == "MQ"` 时展开，展示 MQ 阶段 `ListBox`（绑定 `StageNames`，可编辑下拉 + 右键「增加阶段」/「删除当前阶段」）与「阶段超时(秒)」`hc:NumericUpDown`（绑定 `MqTimeoutSec`）。UI 结构直接复用 [WinStationProcessSetting.xaml](file:///e:/Code/Samsun.SGamma.StationNode/Views/WinStationProcessSetting.xaml#L247-L283) 的 RowDetailsTemplate。
- `RowStyle` 加 `DataTrigger Binding="{Binding StationType}" Value="MQ"` → `DetailsVisibility=Visible`（复用现有 [第85-87行](file:///e:/Code/Samsun.SGamma.StationNode/Views/WinStationProcessSetting.xaml#L84-L87) 写法）。
- 为「增加阶段」需要定位当前行：给 `DeviceConfigGrid` 增加 `SelectedItem="{Binding SelectedDevice}"`（VM 新增属性）。

### 3. 视图模型 `Views/WinStationSettingVM.cs`
- `LoadStationDevices()`：每行创建 `StationDeviceInfo` 后，从 `StationMqHelper.GetAllRecords()` 读取该工位名的 `Type`/`StageNames`/`TimeoutMs`，回填 `StationType`/`StageNames`/`MqTimeoutSec`（非 MQ 等缺失则用默认）。
- 新增 `SelectedDevice` 属性（`StationDeviceInfo`）。
- 新增 `CollectMqConfigs()`：遍历 `StationDevices`，每行生成 `StationMqRecord{ StationName=行工位名, Type=StationType, StageNames=StageNames, TimeoutMs=(int)(MqTimeoutSec*1000) }`（仿现有 [ParseMqConfigs](file:///e:/Code/Samsun.SGamma.StationNode/Views/WinStationSettingVM.cs#L225-L246)，对全部工位保存以持久化类型变更）。
- 删除 `ParseMqConfigs()`（迁走后无其它调用；grep 确认仅在 `WinStationProcessSetting.xaml.cs` 被调用）。

### 4. 保存入口 `Views/WinStationSetting.xaml.cs`
在 `BtnSave_Click` 中，保存工位设备映射后追加 `StationMqHelper.SaveRecords(VM.CollectMqConfigs())`，使 MQ 配置随「工位参数」保存 一并持久化。
新增 `AddMqStage_Click` / `RemoveMqStage_Click`（操作 `DeviceConfigGrid.SelectedItem` / 菜单命中的行），逻辑迁移自 `WinStationProcessSetting.xaml.cs` 的对应方法，包括默认阶段名生成。

### 5. 从「工位管理」表移除 MQ（`Views/WinStationProcessSetting.xaml` + `.xaml.cs`）
- `WinStationProcessSetting.xaml`：删除 `StationGrid` 的「类型」列、`RowStyle` 的 MQ `DataTrigger` 与 `RowDetailsTemplate`（MQ 阶段 + 阶段超时）。
- `WinStationProcessSetting.xaml.cs`：删除 `AddMqStage_Click`、`RemoveMqStage_Click`、`NextUnusedStationName`；删除 `BtnUpdate_Click` 中的 `StationMqHelper.SaveRecords(VM.ParseMqConfigs())` 调用。
- 若 `StationInfo.StationType / StageNames / MqTimeoutSec` 迁走后无引用，一并从 `ViewModels/StationInfo.cs` 移除（含拷贝构造同步），避免死代码。

## 复用的既有设施
- `Helpers/StationMqHelper.cs`：`GetAllRecords()` / `SaveRecords()` / `IsMq()`，持久化与缓存、运行时查询不变。
- 工位设备配置加载/保存链路：`WinStationSettingVM.LoadStationDevices()` / `WinStationSetting.xaml.cs.SaveDeviceConfigs()`，MQ 保存并入同一条保存链路。
- MQ 行展开 UI：直接复用 `WinStationProcessSetting.xaml` 的 RowDetailsTemplate 结构。

## 验证
1. `dotnet build Samsun.SGamma.StationNode.csproj` 无 `error CS/MC`。
2. 打开「工位参数」：工位设备配置表出现「类型」列；选中一行类型设为 `MQ` 后该行展开 MQ 阶段列表 + 阶段超时；右键「增加阶段」可加阶段。
3. 「保存」后 `SdkServices.Config.ReadConfig("工位参数","MQ工位配置")` 存在且含该工位记录（类型/阶段/超时正确）。
4. 打开「工位设置」：工位管理表不再有「类型」列与 MQ 阶段展开。
5. 运行时：MQ 工位的「设置流程状态」节点卡控仍按 `StationMqHelper` 生效（`IsMq`/`GetBlockedStageName`/`GetTimeoutMs` 未改）。
using System.Collections;
using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.ViewModels
{
    /// <summary>
    /// 统一参数设置窗体视图模型
    /// 包含工位参数管理和日志参数配置两部分
    /// </summary>
    public class WinStationSettingVM : DataModelParaBase
    {
        #region 工位参数

        public ObservableCollection<StationInfo> Stations { get; set; } = new ObservableCollection<StationInfo>();

        /// <summary>项目已有工位名（供 MQ 互斥流程下拉候选）</summary>
        public ObservableCollection<string> ExistingStationOptions { get; set; } = new ObservableCollection<string>();

        /// <summary>可选设备列表（由窗体加载时填充，供"参数"界面工位设备配置使用）</summary>
        public List<string> DeviceList { get; set; } = new List<string>();

        /// <summary>"参数"界面的工位设备配置列表（打开时按当前工位填充）</summary>
        public ObservableCollection<StationDeviceInfo> StationDevices { get; set; } = new ObservableCollection<StationDeviceInfo>();

        private StationInfo _SelectedStation;
        public StationInfo SelectedStation
        {
            get => _SelectedStation;
            set => Set(ref _SelectedStation, value);
        }

        private StationDeviceInfo _SelectedDevice;
        /// <summary>"参数"界面工位设备配置当前选中行（供 MQ 阶段右键操作定位）</summary>
        public StationDeviceInfo SelectedDevice
        {
            get => _SelectedDevice;
            set => Set(ref _SelectedDevice, value);
        }

        public IRelayCommand AddStationCommand { get; }
        /// <summary>删除选中工位命令（支持多选，参数为选中项集合）</summary>
        public IRelayCommand<IList> RemoveStationsCommand { get; }

        #endregion

        #region 日志参数 - 开关

        private bool _ProcessLogEnabled = true;
        /// <summary>
        /// 流程日志总开关（控制流程/检测日志统一启用或禁用）
        /// </summary>
        public bool ProcessLogEnabled
        {
            get => _ProcessLogEnabled;
            set => Set(ref _ProcessLogEnabled, value);
        }

        private bool _DebugLogEnabled = true;
        /// <summary>
        /// 调试日志开关（独立于流程日志总开关）
        /// </summary>
        public bool DebugLogEnabled
        {
            get => _DebugLogEnabled;
            set => Set(ref _DebugLogEnabled, value);
        }

        private bool _TimingLogEnabled = true;
        /// <summary>
        /// 耗时日志开关（独立于流程日志总开关）
        /// </summary>
        public bool TimingLogEnabled
        {
            get => _TimingLogEnabled;
            set => Set(ref _TimingLogEnabled, value);
        }

        #endregion

        #region 日志参数 - 阶段超时

        private int _SummaryTimeout = 1000;
        public int SummaryTimeout
        {
            get => _SummaryTimeout;
            set => Set(ref _SummaryTimeout, value);
        }

        private int _MesTimeout = 1000;
        public int MesTimeout
        {
            get => _MesTimeout;
            set => Set(ref _MesTimeout, value);
        }

        private int _GradeTimeout = 1000;
        public int GradeTimeout
        {
            get => _GradeTimeout;
            set => Set(ref _GradeTimeout, value);
        }

        private int _OutputTimeout = 1000;
        public int OutputTimeout
        {
            get => _OutputTimeout;
            set => Set(ref _OutputTimeout, value);
        }

        #endregion

        #region 日志参数 - 触发异常监控

        private bool _TriggerMonitorEnabled = true;
        public bool TriggerMonitorEnabled
        {
            get => _TriggerMonitorEnabled;
            set => Set(ref _TriggerMonitorEnabled, value);
        }

        private int _TriggerMonitorTotalRounds = 5;
        public int TriggerMonitorTotalRounds
        {
            get => _TriggerMonitorTotalRounds;
            set => Set(ref _TriggerMonitorTotalRounds, value);
        }

        private int _TriggerMonitorExceptionThreshold = 3;
        public int TriggerMonitorExceptionThreshold
        {
            get => _TriggerMonitorExceptionThreshold;
            set => Set(ref _TriggerMonitorExceptionThreshold, value);
        }

        #endregion

        public WinStationSettingVM()
        {
            AddStationCommand = new RelayCommand(AddStation);
            RemoveStationsCommand = new RelayCommand<IList>(RemoveStations);
        }

        #region 工位管理方法

        public void AddStation()
        {
            Stations.Add(new StationInfo(NextStationName()));
            RefreshIndices();
        }

        /// <summary>
        /// 生成下一个默认工位名：工位1、工位2、工位3...（自动递增）。
        /// 自动与当前配置（Stations）及项目中已有流程的工位对比，若已有则序号加一，直到没有已有的。
        /// </summary>
        private string NextStationName()
        {
            // 既有编号来源：当前配置表 + 项目中已有流程的工位
            var occupied = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var station in Stations)
            {
                if (!string.IsNullOrWhiteSpace(station.Name))
                    occupied.Add(station.Name.Trim());
            }

            try
            {
                var existing = StationParameterService.GetStationsWithProcesses();
                if (existing != null)
                {
                    foreach (var name in existing)
                    {
                        if (!string.IsNullOrWhiteSpace(name))
                            occupied.Add(name.Trim());
                    }
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error("获取已有工位失败，仅按当前配置命名", ex);
            }

            int number = 1;
            while (occupied.Contains($"工位{number}"))
                number++;

            return $"工位{number}";
        }

        /// <summary>
        /// 删除选中的工位（支持多选），删除后默认选中上一行
        /// </summary>
        public void RemoveStations(IList selected)
        {
            if (selected == null || selected.Count == 0)
                return;

            var selectedList = selected.Cast<StationInfo>().Where(s => s != null && Stations.Contains(s)).ToList();
            if (selectedList.Count == 0)
                return;

            // 记录最早选中项在原集合中的索引，删除后选中其上一行
            int targetIndex = Stations.IndexOf(selectedList[0]) - 1;

            foreach (var station in selectedList)
                Stations.Remove(station);

            RefreshIndices();

            if (Stations.Count == 0)
                return;

            if (targetIndex < 0) targetIndex = 0;
            if (targetIndex >= Stations.Count) targetIndex = Stations.Count - 1;

            SelectedStation = Stations[targetIndex];
        }

        public void RefreshIndices()
        {
            for (int i = 0; i < Stations.Count; i++)
                Stations[i].Index = i + 1;
        }

        /// <summary>
        /// 收集工位设备配置中每行的 MQ 配置（类型/互斥流程/超时），用于持久化到工位MQ配置。
        /// 对全部工位生成记录，使类型变更（MQ↔其他类型）亦能正确持久化。
        /// </summary>
        internal List<StationMqRecord> CollectMqConfigs()
        {
            var result = new List<StationMqRecord>();
            foreach (var sd in StationDevices)
            {
                var name = sd.Name?.Trim();
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                result.Add(new StationMqRecord
                {
                    StationName = name,
                    Type = string.IsNullOrWhiteSpace(sd.StationType) ? "直线飞拍" : sd.StationType.Trim(),
                    NextStationName = sd.NextStationName?.Trim() ?? string.Empty,
                    TimeoutMs = (int)(sd.MqTimeoutSec * 1000)
                });
            }

            return result;
        }

        /// <summary>
        /// 解析去重后的工位配置列表
        /// </summary>
        public List<StationConfig> ParseStationConfigs()
        {
            var result = new List<StationConfig>();
            var seen = new HashSet<string>();
            foreach (var s in Stations)
            {
                var name = s.Name?.Trim();
                if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                    continue;

                result.Add(new StationConfig
                {
                    Name = name,
                    ProductCount = s.ProductCount < 1 ? 1 : s.ProductCount,
                    DetectionCount = s.DetectionCount < 1 ? 1 : s.DetectionCount
                });
            }

            return result;
        }

        #endregion

        #region 工位设备配置方法

        /// <summary>
        /// 打开窗口时加载"参数"界面的工位设备配置：
        /// 以任务名(taskname)为工位来源，提取[]内的内容为工位名并按工位名去重（同一工位可能对应多个任务，共用一个配置）；
        /// 按工位名读取已保存的设备/延时配置，并清理已不存在工位的缓存。
        /// </summary>
        public void LoadStationDevices()
        {
            var records = StationDeviceHelper.GetAllRecords();

            // 逐任务提取工位名：取自任务名中括号[]内内容（每任务取一个主段），按工位名去重
            var taskNameAndIds = SdkServices.WorkflowDesigner?.GetTaskNameAndIds();
            var stationNames = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (taskNameAndIds != null)
            {
                foreach (var tni in taskNameAndIds)
                {
                    if (string.IsNullOrWhiteSpace(tni.Item1))
                        continue;
                    foreach (var seg in LogElementNodeHelper.GetStationSegments(tni.Item1))
                    {
                        var station = seg.Trim();
                        if (string.IsNullOrWhiteSpace(station))
                            continue;
                        if (seen.Add(station))
                            stationNames.Add(station);
                        break;
                    }
                }
            }

            // 清理已不存在工位的缓存（工位名不在任务列表中说明该工位已删除）
            StationDeviceHelper.PruneStaleRecords(stationNames);
            StationMqHelper.PruneStaleRecords(stationNames);

            // 加载已保存的工位 MQ 配置（类型/互斥流程/超时），按工位名读取
            var mqRecords = StationMqHelper.GetAllRecords();

            StationDevices.Clear();
            // 默认设备：未配置设备（新增工位）时默认选中设备列表的第一个，与信号节点执行时的回退逻辑一致
            string defaultDevice = DeviceList.Count > 0 ? DeviceList[0] : string.Empty;
            for (int i = 0; i < stationNames.Count; i++)
            {
                records.TryGetValue(stationNames[i], out var rec);
                var mqRec = mqRecords.TryGetValue(stationNames[i], out var recMq) ? recMq : null;
                var deviceInfo = new StationDeviceInfo
                {
                    Index = i + 1,
                    Name = stationNames[i],
                    Device = !string.IsNullOrWhiteSpace(rec?.Device) ? rec.Device : defaultDevice,
                    MonitorTimeMs = rec != null ? Math.Max(1, rec.MonitorTimeMs) : 1,
                    DeviceList = DeviceList,
                    StationType = NormalizeStationType(mqRec?.Type),
                    MqTimeoutSec = mqRec != null && mqRec.TimeoutMs > 0 ? Math.Round(mqRec.TimeoutMs / 1000.0, 1) : 5,
                    NextStationName = mqRec?.NextStationName?.Trim() ?? string.Empty
                };
                // 加载完成后订阅互斥流程变更事件（初始化赋值不触达成对同步，仅在用户选择时同步）
                deviceInfo.MutualExclusionChanged += OnMutualExclusionChanged;
                StationDevices.Add(deviceInfo);
            }
        }

        /// <summary>工位类型显示名迁移：旧类型名「飞拍」对应新名「直线飞拍」；未配置时默认「直线飞拍」</summary>
        private static string NormalizeStationType(string type)
        {
            if (string.IsNullOrWhiteSpace(type))
                return "直线飞拍";
            type = type.Trim();
            return type == "飞拍" ? "直线飞拍" : type;
        }

        /// <summary>互斥流程成对同步进行中标志（防止级联设置再次触发同步）</summary>
        private bool _SyncingMutualExclusion;

        /// <summary>
        /// 互斥流程变更的成对同步：选择某工位为互斥流程后，对方的互斥流程自动回选本工位；
        /// 变更或清除时同步解除双方原有配对，保证任一时刻互斥关系保持成对。
        /// </summary>
        private void OnMutualExclusionChanged(StationDeviceInfo station, string oldPartner, string newPartner)
        {
            if (_SyncingMutualExclusion)
                return;

            _SyncingMutualExclusion = true;
            try
            {
                string selfName = station.Name?.Trim();

                // 不允许选择自身为互斥流程：回退为原值
                if (!string.IsNullOrEmpty(newPartner) && string.Equals(newPartner, selfName, StringComparison.OrdinalIgnoreCase))
                {
                    station.NextStationName = oldPartner;
                    return;
                }

                // 解除旧互斥对象的回选（仅当对方确实回选本工位时）
                if (!string.IsNullOrEmpty(oldPartner))
                {
                    var oldInfo = FindDevice(oldPartner);
                    if (oldInfo != null && string.Equals(oldInfo.NextStationName, selfName, StringComparison.OrdinalIgnoreCase))
                        oldInfo.NextStationName = string.Empty;
                }

                if (string.IsNullOrEmpty(newPartner))
                    return;

                var partnerInfo = FindDevice(newPartner);
                if (partnerInfo == null)
                    return;

                // 解除新互斥对象原有配对的回选
                string partnerOld = partnerInfo.NextStationName;
                if (!string.IsNullOrEmpty(partnerOld) && !string.Equals(partnerOld, selfName, StringComparison.OrdinalIgnoreCase))
                {
                    var partnerOldInfo = FindDevice(partnerOld);
                    if (partnerOldInfo != null && string.Equals(partnerOldInfo.NextStationName, newPartner, StringComparison.OrdinalIgnoreCase))
                        partnerOldInfo.NextStationName = string.Empty;
                }

                // 对方自动回选本工位（成对卡控）
                partnerInfo.NextStationName = selfName;
            }
            finally
            {
                _SyncingMutualExclusion = false;
            }
        }

        /// <summary>按工位名查找"参数"界面的工位设备配置行（忽略大小写）</summary>
        private StationDeviceInfo FindDevice(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            return StationDevices.FirstOrDefault(s => string.Equals(s.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 收集界面中的工位设备配置（按工位名组织记录，忽略缺工位名的条目）
        /// </summary>
        internal List<StationDeviceRecord> CollectStationDevices()
        {
            var result = new List<StationDeviceRecord>();
            foreach (var sd in StationDevices)
            {
                if (string.IsNullOrWhiteSpace(sd.Name?.Trim()))
                    continue;
                result.Add(new StationDeviceRecord
                {
                    StationName = sd.Name.Trim(),
                    Device = sd.Device?.Trim() ?? string.Empty,
                    MonitorTimeMs = sd.MonitorTimeMs < 1 ? 1 : sd.MonitorTimeMs
                });
            }
            return result;
        }

        #endregion

        #region 日志参数加载/保存

        /// <summary>
        /// 从全局参数模型加载日志参数到本地缓存
        /// </summary>
        public void LoadLogParamsFromModel(LogParamModel model)
        {
            if (model == null)
                return;

            ProcessLogEnabled = model.ProcessLogEnabled;
            DebugLogEnabled = model.DebugLogEnabled;
            TimingLogEnabled = model.TimingLogEnabled;
            SummaryTimeout = model.SummaryTimeout;
            MesTimeout = model.MesTimeout;
            GradeTimeout = model.GradeTimeout;
            OutputTimeout = model.OutputTimeout;
            TriggerMonitorEnabled = model.TriggerMonitorEnabled;
            TriggerMonitorTotalRounds = model.TriggerMonitorTotalRounds;
            TriggerMonitorExceptionThreshold = model.TriggerMonitorExceptionThreshold;
        }

        /// <summary>
        /// 将本地缓存的日志参数写回全局参数模型
        /// </summary>
        public void SaveLogParamsToModel(LogParamModel model)
        {
            if (model == null)
                return;

            model.ProcessLogEnabled = ProcessLogEnabled;
            // 触发/阶段/检测日志统一由流程日志开关控制（无独立检测日志开关）
            model.DebugLogEnabled = DebugLogEnabled;
            model.TimingLogEnabled = TimingLogEnabled;
            model.SummaryTimeout = SummaryTimeout;
            model.MesTimeout = MesTimeout;
            model.GradeTimeout = GradeTimeout;
            model.OutputTimeout = OutputTimeout;
            model.TriggerMonitorEnabled = TriggerMonitorEnabled;
            model.TriggerMonitorTotalRounds = TriggerMonitorTotalRounds;
            model.TriggerMonitorExceptionThreshold = TriggerMonitorExceptionThreshold;
        }

        #endregion
    }
}

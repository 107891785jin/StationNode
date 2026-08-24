using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using System.Collections.Generic;
using System.Collections.ObjectModel;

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

        /// <summary>可选设备列表（由窗体加载时填充，供"参数"界面工位设备配置使用）</summary>
        public System.Collections.Generic.List<string> DeviceList { get; set; } = new System.Collections.Generic.List<string>();

        /// <summary>"参数"界面的工位设备配置列表（打开时按当前工位填充）</summary>
        public ObservableCollection<StationDeviceInfo> StationDevices { get; set; } = new ObservableCollection<StationDeviceInfo>();

        private StationInfo _SelectedStation;
        public StationInfo SelectedStation
        {
            get => _SelectedStation;
            set => Set(ref _SelectedStation, value);
        }

        public IRelayCommand AddStationCommand { get; }
        public IRelayCommand<StationInfo> RemoveStationCommand { get; }

        #endregion

        #region 日志参数 - 开关

        private bool _ProcessLogEnabled = true;
        public bool ProcessLogEnabled
        {
            get => _ProcessLogEnabled;
            set => Set(ref _ProcessLogEnabled, value);
        }

        private bool _DetectionLogEnabled = true;
        public bool DetectionLogEnabled
        {
            get => _DetectionLogEnabled;
            set => Set(ref _DetectionLogEnabled, value);
        }

        private bool _TimingLogEnabled = true;
        public bool TimingLogEnabled
        {
            get => _TimingLogEnabled;
            set => Set(ref _TimingLogEnabled, value);
        }

        private bool _DebugLogEnabled = true;
        public bool DebugLogEnabled
        {
            get => _DebugLogEnabled;
            set => Set(ref _DebugLogEnabled, value);
        }

        private bool _DebugAsyncWrite = true;
        /// <summary>调试日志异步写入（默认开启，关闭后同步写入以防崩溃丢日志）</summary>
        public bool DebugAsyncWrite
        {
            get => _DebugAsyncWrite;
            set => Set(ref _DebugAsyncWrite, value);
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
            RemoveStationCommand = new RelayCommand<StationInfo>(RemoveStation);
        }

        #region 工位管理方法

        public void AddStation()
        {
            Stations.Add(new StationInfo());
            RefreshIndices();
        }

        public void RemoveStation(StationInfo station)
        {
            if (station != null && Stations.Contains(station))
            {
                Stations.Remove(station);
                RefreshIndices();
            }
        }

        public void RefreshIndices()
        {
            for (int i = 0; i < Stations.Count; i++)
                Stations[i].Index = i + 1;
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
        /// 打开窗口时加载"参数"界面的工位设备配置：先读取当前工位（由全局变量解析），再读取已保存的设备配置与信号监控延时
        /// </summary>
        public void LoadStationDevices()
        {
            var map = StationDeviceHelper.GetAllDevices();
            var monitorMap = StationDeviceHelper.GetAllMonitorTimes();

            // 读取当前工位：以全局变量解析出的工位名为准，同时合并设备配置中仍存在的工位，避免丢失配置
            var names = new System.Collections.Generic.List<string>();
            var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var n in LogElementNodeHelper.GetAllStationNamesFromGlobalVariables())
            {
                if (string.IsNullOrWhiteSpace(n) || !seen.Add(n))
                    continue;
                names.Add(n);
            }
            foreach (var n in map.Keys)
            {
                if (string.IsNullOrWhiteSpace(n) || !seen.Add(n))
                    continue;
                names.Add(n);
            }
            foreach (var n in monitorMap.Keys)
            {
                if (string.IsNullOrWhiteSpace(n) || !seen.Add(n))
                    continue;
                names.Add(n);
            }
            names.Sort(System.StringComparer.CurrentCulture);

            StationDevices.Clear();
            for (int i = 0; i < names.Count; i++)
            {
                var name = names[i];
                StationDevices.Add(new StationDeviceInfo
                {
                    Index = i + 1,
                    Name = name,
                    Device = map.TryGetValue(name, out var device) ? device : string.Empty,
                    MonitorTimeMs = monitorMap.TryGetValue(name, out var ms) ? Math.Max(1, ms) : 1,
                    DeviceList = DeviceList
                });
            }
        }

        /// <summary>
        /// 收集界面中的工位设备选择（忽略未配置设备的空条目）
        /// </summary>
        public System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>> CollectStationDevices()
        {
            var result = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string>>();
            foreach (var sd in StationDevices)
            {
                var name = sd.Name?.Trim();
                var device = sd.Device?.Trim();
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(device))
                    continue;
                result.Add(new System.Collections.Generic.KeyValuePair<string, string>(name, device));
            }
            return result;
        }

        /// <summary>
        /// 收集界面中的工位信号监控延时（忽略无效条目）
        /// </summary>
        public System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>> CollectStationMonitorTimes()
        {
            var result = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, int>>();
            foreach (var sd in StationDevices)
            {
                var name = sd.Name?.Trim();
                if (string.IsNullOrWhiteSpace(name) || sd.MonitorTimeMs < 1)
                    continue;
                result.Add(new System.Collections.Generic.KeyValuePair<string, int>(name, sd.MonitorTimeMs));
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
            DetectionLogEnabled = model.DetectionLogEnabled;
            TimingLogEnabled = model.TimingLogEnabled;
            DebugLogEnabled = model.DebugLogEnabled;
            DebugAsyncWrite = model.DebugAsyncWrite;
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
            model.DetectionLogEnabled = DetectionLogEnabled;
            model.TimingLogEnabled = TimingLogEnabled;
            model.DebugLogEnabled = DebugLogEnabled;
            model.DebugAsyncWrite = DebugAsyncWrite;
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

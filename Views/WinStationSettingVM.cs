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

        #region 日志参数 - 耗时日志

        private int _TimingThresholdMs = -1;
        public int TimingThresholdMs
        {
            get => _TimingThresholdMs;
            set => Set(ref _TimingThresholdMs, value);
        }

        private int _TimingStatisticsInterval = 100;
        public int TimingStatisticsInterval
        {
            get => _TimingStatisticsInterval;
            set => Set(ref _TimingStatisticsInterval, value);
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
            TimingThresholdMs = model.TimingThresholdMs;
            TimingStatisticsInterval = model.TimingStatisticsInterval;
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
            model.TimingThresholdMs = TimingThresholdMs;
            model.TimingStatisticsInterval = TimingStatisticsInterval;
        }

        #endregion
    }
}

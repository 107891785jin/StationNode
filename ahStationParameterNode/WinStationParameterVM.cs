using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.FlowTools.Base;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    public class WinStationParameterVM : DataModelParaBase
    {
        private string _ToolName;
        public string ToolName
        {
            get => _ToolName;
            set => Set(ref _ToolName, value);
        }

        private string _Label;
        public string Label
        {
            get => _Label;
            set => Set(ref _Label, value);
        }

        public ObservableCollection<StationInfo> Stations { get; set; } = new ObservableCollection<StationInfo>();

        public bool IsUpdated { get; set; }

        private StationInfo _SelectedStation;
        public StationInfo SelectedStation
        {
            get => _SelectedStation;
            set => Set(ref _SelectedStation, value);
        }

        public IRelayCommand AddStationCommand { get; }
        public IRelayCommand<StationInfo> RemoveStationCommand { get; }

        public WinStationParameterVM()
        {
            AddStationCommand = new RelayCommand(AddStation);
            RemoveStationCommand = new RelayCommand<StationInfo>(RemoveStation);
        }

        public WinStationParameterVM(WinStationParameterVM vm)
        {
            if (vm == null)
                return;

            ToolName = vm.ToolName;
            Label = vm.Label;
            IsUpdated = vm.IsUpdated;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;

            foreach (var s in vm.Stations)
                Stations.Add(new StationInfo(s));

            RefreshIndices();

            AddStationCommand = new RelayCommand(AddStation);
            RemoveStationCommand = new RelayCommand<StationInfo>(RemoveStation);
        }

        public void CopyFrom(WinStationParameterVM vm)
        {
            if (vm == null)
                return;
            ToolName = vm.ToolName;
            Label = vm.Label;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            Stations.Clear();
            foreach (var s in vm.Stations)
                Stations.Add(new StationInfo(s));
            RefreshIndices();
        }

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

        private void RemoveSelectedStation()
        {
            if (SelectedStation != null)
            {
                Stations.Remove(SelectedStation);
                SelectedStation = null;
                RefreshIndices();
            }
        }

        public void RefreshIndices()
        {
            for (int i = 0; i < Stations.Count; i++)
                Stations[i].Index = i + 1;
        }

        /// <summary>
        /// 解析去重后的工位名称列表
        /// </summary>
        public List<string> ParseStationNames()
        {
            var result = new List<string>();
            var seen = new HashSet<string>();
            foreach (var s in Stations)
            {
                var name = s.Name?.Trim();
                if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                    result.Add(name);
            }

            return result;
        }

        /// <summary>
        /// 解析去重后的工位配置列表（名称 + 产品数 + 检测数），同一名称以第一次出现为准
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
    }

    /// <summary>
    /// 工位配置（去重后），携带该工位独立的产品数与检测数
    /// </summary>
    public struct StationConfig
    {
        public string Name;
        public int ProductCount;
        public int DetectionCount;
    }
}
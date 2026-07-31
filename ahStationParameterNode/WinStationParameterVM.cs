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

        private int _ProductCount = 1;
        public int ProductCount
        {
            get => _ProductCount;
            set
            {
                try
                {
                    if (value >= 1 && value <= 99)
                        Set(ref _ProductCount, value);
                }
                catch
                {
                    // 忽略无效值导致的绑定异常
                }
            }
        }

        private int _DetectionCount = 1;
        public int DetectionCount
        {
            get => _DetectionCount;
            set
            {
                try
                {
                    if (value >= 1 && value <= 99)
                        Set(ref _DetectionCount, value);
                }
                catch
                {
                    // 忽略无效值导致的绑定异常
                }
            }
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
            ProductCount = vm.ProductCount;
            DetectionCount = vm.DetectionCount;
            IsUpdated = vm.IsUpdated;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;

            foreach (var s in vm.Stations)
                Stations.Add(new StationInfo(s.Name));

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
            ProductCount = vm.ProductCount;
            DetectionCount = vm.DetectionCount;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            Stations.Clear();
            foreach (var s in vm.Stations)
                Stations.Add(new StationInfo(s.Name));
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
    }
}
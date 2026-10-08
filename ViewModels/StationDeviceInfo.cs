using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Samsun.SGamma.StationNode.ViewModels
{
    /// <summary>
    /// 工位设备配置项：在"参数"界面展示当前工位及其对应的设备选择。
    /// 信号交互节点不在节点自身选择设备，而是按工位名直接读取此处保存的设备配置。
    /// </summary>
    public class StationDeviceInfo : INotifyPropertyChanged
    {
        private int _Index;
        /// <summary>序号</summary>
        public int Index
        {
            get => _Index;
            set
            {
                if (_Index != value)
                {
                    _Index = value;
                    OnPropertyChanged();
                }
            }
        }

        private string _Name;
        /// <summary>工位名称（主键，来源于任务名中括号[]内的内容，同一工位共用一份设备/延时配置）</summary>
        public string Name
        {
            get => _Name;
            set
            {
                if (_Name != value)
                {
                    _Name = value;
                    OnPropertyChanged();
                }
            }
        }

        private string _Device;
        /// <summary>该工位对应的设备</summary>
        public string Device
        {
            get => _Device;
            set
            {
                if (_Device != value)
                {
                    _Device = value;
                    OnPropertyChanged();
                }
            }
        }

        private int _MonitorTimeMs = 1;
        /// <summary>该工位信号监控延时（毫秒），供信号判断节点读取</summary>
        public int MonitorTimeMs
        {
            get => _MonitorTimeMs;
            set
            {
                if (_MonitorTimeMs != value)
                {
                    _MonitorTimeMs = value;
                    OnPropertyChanged();
                }
            }
        }

        private string _StationType = "直线飞拍";
        /// <summary>
        /// 工位类型：手动机 / 直线搬运 / 直线飞拍 / MQ（所有类型均可配置互斥卡控）
        /// </summary>
        public string StationType
        {
            get => _StationType;
            set
            {
                if (_StationType != value)
                {
                    _StationType = value;
                    OnPropertyChanged();
                }
            }
        }

        private string _NextStationName = string.Empty;
        /// <summary>
        /// 互斥流程（与本工位成对互卡的工位名），从已有工位中选择单个；
        /// 选择后由 VM 自动让对方的互斥流程回选本工位（成对卡控）。
        /// </summary>
        public string NextStationName
        {
            get => _NextStationName;
            set
            {
                var v = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
                if (_NextStationName != v)
                {
                    string old = _NextStationName;
                    _NextStationName = v;
                    OnPropertyChanged();
                    MutualExclusionChanged?.Invoke(this, old, v);
                }
            }
        }

        /// <summary>
        /// 互斥流程变更通知（参数：本工位、旧互斥工位名、新互斥工位名），供 VM 做成对同步。
        /// </summary>
        internal event System.Action<StationDeviceInfo, string, string> MutualExclusionChanged;

        private double _MqTimeoutSec = 5;
        /// <summary>
        /// MQ 阶段超时时间（秒），默认 5
        /// </summary>
        public double MqTimeoutSec
        {
            get => _MqTimeoutSec;
            set
            {
                var v = value < 1 ? 1 : value;
                if (_MqTimeoutSec != v)
                {
                    _MqTimeoutSec = v;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>可选设备列表（由窗体加载时填充）</summary>
        public List<string> DeviceList { get; set; } = new List<string>();

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
using System.Collections.Generic;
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

        /// <summary>可选设备列表（由窗体加载时填充）</summary>
        public List<string> DeviceList { get; set; } = new List<string>();

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
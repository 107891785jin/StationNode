using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Samsun.SGamma.StationNode.ViewModels
{
    /// <summary>
    /// 工位信息项，支持双向绑定与编辑
    /// 每个工位独立配置产品数与检测数（设备在"参数"界面单独配置）
    /// </summary>
    public class StationInfo : INotifyPropertyChanged
    {
        private string _Name = string.Empty;
        public string Name
        {
            get => _Name;
            set
            {
                if (_Name != value)
                {
                    _Name = value;           
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsNotEmpty));
                }
            }
        }

        private int _Index;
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

        private int _ProductCount = 1;
        /// <summary>
        /// 该工位的产品数（对应虚拟码个数、分档信号地址个数）
        /// </summary>
        public int ProductCount
        {
            get => _ProductCount;
            set
            {
                if (value >= 1 && value <= 99 && _ProductCount != value)
                {
                    _ProductCount = value;
                    OnPropertyChanged();
                }
            }
        }

        private int _DetectionCount = 1;
        /// <summary>
        /// 该工位的检测数（对应检测流程个数、汇总队列列数）
        /// </summary>
        public int DetectionCount
        {
            get => _DetectionCount;
            set
            {
                if (value >= 1 && value <= 99 && _DetectionCount != value)
                {
                    _DetectionCount = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsNotEmpty => !string.IsNullOrWhiteSpace(_Name);

        public StationInfo() { }

        public StationInfo(string name)
        {
            _Name = name ?? string.Empty;
        }

        /// <summary>
        /// 拷贝构造，保留产品数/检测数
        /// </summary>
        public StationInfo(StationInfo other)
        {
            if (other == null)
                return;
            _Name = other._Name ?? string.Empty;
            _ProductCount = other._ProductCount;
            _DetectionCount = other._DetectionCount;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}

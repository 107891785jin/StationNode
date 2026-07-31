using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    /// <summary>
    /// 工位信息项，支持双向绑定与编辑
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

        public bool IsNotEmpty => !string.IsNullOrWhiteSpace(_Name);

        public StationInfo() { }

        public StationInfo(string name)
        {
            _Name = name ?? string.Empty;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}

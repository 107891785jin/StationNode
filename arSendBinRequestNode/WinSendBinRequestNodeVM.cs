using Samsun.SGamma.FlowTools.Base;
using System.Collections.ObjectModel;

namespace Samsun.SGamma.StationNode.ViewModels
{
    /// <summary>
    /// 虚拟码读取类型选项（显示名 + 设备数据类型）
    /// </summary>
    public class VirtualCodeTypeOption
    {
        public string DisplayName { get; set; } = string.Empty;
        public string TypeValue { get; set; } = string.Empty;
    }

    /// <summary>
    /// 分档请求节点视图模型。
    /// 参数分组：基本参数(名称)、产品参数(数量)、线程参数(循环间隔/超时时间)、虚拟码参数(首地址/类型/字符长度)、
    /// 标志位参数(地址/读取数值/写入数值)、分档参数(首地址/写入数值)。
    /// </summary>
    public class WinSendBinRequestNodeVM : DataModelParaBase
    {
        // ---------- 基本参数 ----------
        private string _ToolName = string.Empty;
        public string ToolName
        {
            get => _ToolName;
            set => Set(ref _ToolName, value);
        }

        private string _Label = string.Empty;
        public string Label
        {
            get => _Label;
            set => Set(ref _Label, value);
        }

        private string _WindowTitle = string.Empty;
        public string WindowTitle
        {
            get => _WindowTitle;
            set => Set(ref _WindowTitle, value);
        }

        // ---------- 标志位：判定是否有分档请求 ----------
        private string _FlagAddress = "100";
        public string FlagAddress
        {
            get => _FlagAddress;
            set => Set(ref _FlagAddress, value);
        }

        // ---------- 线程参数：标志位轮询 ----------
        private int _FlagIntervalMs = 100;
        public int FlagIntervalMs
        {
            get => _FlagIntervalMs;
            set => Set(ref _FlagIntervalMs, value);
        }

        // ---------- 产品参数：虚拟码从首地址按类型连续读取 n 个 ----------
        private string _VirtualCodeAddress = "200";
        public string VirtualCodeAddress
        {
            get => _VirtualCodeAddress;
            set => Set(ref _VirtualCodeAddress, value);
        }

        private int _VirtualCodeCount = 12;
        public int VirtualCodeCount
        {
            get => _VirtualCodeCount;
            set => Set(ref _VirtualCodeCount, value);
        }

        private int _VirtualCodeAddressInterval = 0;
        /// <summary>虚拟码地址间隔（每个虚拟码占用的寄存器数）：0 表示不启用间隔，按类型宽度连续读取；
        /// 设备为每个虚拟码预留地址时填写预留值（如每个虚拟码预留20个地址填20）</summary>
        public int VirtualCodeAddressInterval
        {
            get => _VirtualCodeAddressInterval;
            set => Set(ref _VirtualCodeAddressInterval, value);
        }

        private string _VirtualCodeType = "short";
        /// <summary>虚拟码读取类型（设备数据类型：ushort/short/uint/int/string）</summary>
        public string VirtualCodeType
        {
            get => _VirtualCodeType;
            set
            {
                Set(ref _VirtualCodeType, value);
                OnPropertyChanged(nameof(IsStringType));
            }
        }

        /// <summary>是否为字符串类型（控制字符串长度输入框显隐）</summary>
        public bool IsStringType => string.Equals(VirtualCodeType, "string", System.StringComparison.OrdinalIgnoreCase);

        private int _VirtualCodeLength = 4;
        /// <summary>字符串类型的字符长度</summary>
        public int VirtualCodeLength
        {
            get => _VirtualCodeLength;
            set => Set(ref _VirtualCodeLength, value);
        }

        /// <summary>虚拟码读取类型选项列表（值对齐 DeviceReadItem.DataType：有/无符号整型/字符串）</summary>
        public ObservableCollection<VirtualCodeTypeOption> VirtualCodeTypeOptions { get; } = new ObservableCollection<VirtualCodeTypeOption>
        {
            new VirtualCodeTypeOption { DisplayName = "无符号短整型", TypeValue = "ushort" },
            new VirtualCodeTypeOption { DisplayName = "有符号短整型", TypeValue = "short" },
            new VirtualCodeTypeOption { DisplayName = "无符号整型", TypeValue = "uint" },
            new VirtualCodeTypeOption { DisplayName = "有符号整型", TypeValue = "int" },
            new VirtualCodeTypeOption { DisplayName = "字符串", TypeValue = "string" }
        };

        private VirtualCodeTypeOption _SelectedVirtualCodeType;
        /// <summary>当前选中的虚拟码读取类型选项</summary>
        public VirtualCodeTypeOption SelectedVirtualCodeType
        {
            get => _SelectedVirtualCodeType;
            set
            {
                Set(ref _SelectedVirtualCodeType, value);
                if (value != null)
                    VirtualCodeType = value.TypeValue;
            }
        }

        // ---------- 分档参数：从首地址连续写入 n 个产品的分档信号 ----------
        private string _BinAddress = "300";
        public string BinAddress
        {
            get => _BinAddress;
            set => Set(ref _BinAddress, value);
        }

        private int _BinResolveTimeoutMs = 5000;
        /// <summary>读取标志位后等待分档结果的超时时间（毫秒），超时未取到则按 NG 分档写入并写标志位3</summary>
        public int BinResolveTimeoutMs
        {
            get => _BinResolveTimeoutMs;
            set => Set(ref _BinResolveTimeoutMs, value);
        }

        private int _BinNgValue = 2;
        /// <summary>超时未取到分档结果时写入的 NG 分档值（默认2）</summary>
        public int BinNgValue
        {
            get => _BinNgValue;
            set => Set(ref _BinNgValue, value);
        }

        // ---------- 标志位参数：协议读写数值 ----------
        private int _FlagReadValue = 1;
        /// <summary>标志位读取数值，等于该值表示有分档请求</summary>
        public int FlagReadValue
        {
            get => _FlagReadValue;
            set => Set(ref _FlagReadValue, value);
        }

        private int _FlagNormalValue = 2;
        /// <summary>分档获取正常时回写的标志位数值</summary>
        public int FlagNormalValue
        {
            get => _FlagNormalValue;
            set => Set(ref _FlagNormalValue, value);
        }

        private int _FlagAbnormalValue = 3;
        /// <summary>分档获取超时/异常时回写的标志位数值</summary>
        public int FlagAbnormalValue
        {
            get => _FlagAbnormalValue;
            set => Set(ref _FlagAbnormalValue, value);
        }

        public WinSendBinRequestNodeVM()
        {
        }

        public WinSendBinRequestNodeVM(WinSendBinRequestNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            Label = vm.Label;
            WindowTitle = vm.WindowTitle;
            FlagAddress = vm.FlagAddress;
            FlagIntervalMs = vm.FlagIntervalMs;
            VirtualCodeAddress = vm.VirtualCodeAddress;
            VirtualCodeCount = vm.VirtualCodeCount;
            VirtualCodeAddressInterval = vm.VirtualCodeAddressInterval;
            VirtualCodeType = vm.VirtualCodeType;
            VirtualCodeLength = vm.VirtualCodeLength;
            BinAddress = vm.BinAddress;
            BinResolveTimeoutMs = vm.BinResolveTimeoutMs;
            BinNgValue = vm.BinNgValue;
            FlagReadValue = vm.FlagReadValue;
            FlagNormalValue = vm.FlagNormalValue;
            FlagAbnormalValue = vm.FlagAbnormalValue;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }

        /// <summary>根据当前类型值同步选中的下拉选项</summary>
        public void SyncSelectedType()
        {
            foreach (var opt in VirtualCodeTypeOptions)
            {
                if (string.Equals(opt.TypeValue, VirtualCodeType, System.StringComparison.OrdinalIgnoreCase))
                {
                    _SelectedVirtualCodeType = opt;
                    OnPropertyChanged(nameof(SelectedVirtualCodeType));
                    return;
                }
            }
        }
    }
}
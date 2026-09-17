using Samsun.SGamma.FlowTools.Base;
using System.Collections.ObjectModel;

namespace Samsun.SGamma.StationNode.Features.SendBinRequest.Presentation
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
    /// 参数分组：基本参数(名称)、标志位(地址/间隔)、虚拟码(地址/数量/类型/字符串长度)、分档(首地址/写入类型)。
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

        private int _FlagIntervalMs = 50;
        public int FlagIntervalMs
        {
            get => _FlagIntervalMs;
            set => Set(ref _FlagIntervalMs, value);
        }

        // ---------- 虚拟码：从首地址按类型连续读取 n 个产品的虚拟码 ----------
        private string _VirtualCodeAddress = "200";
        public string VirtualCodeAddress
        {
            get => _VirtualCodeAddress;
            set => Set(ref _VirtualCodeAddress, value);
        }

        private int _VirtualCodeCount = 1;
        public int VirtualCodeCount
        {
            get => _VirtualCodeCount;
            set => Set(ref _VirtualCodeCount, value);
        }

        private string _VirtualCodeType = "ushort";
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

        // ---------- 分档：从首地址连续写入 n 个产品的分档信号（当前暂全写 1） ----------
        private string _BinAddress = "300";
        public string BinAddress
        {
            get => _BinAddress;
            set => Set(ref _BinAddress, value);
        }

        private string _BinType = "ushort";
        /// <summary>分档写入类型（设备数据类型）</summary>
        public string BinType
        {
            get => _BinType;
            set => Set(ref _BinType, value);
        }

        /// <summary>分档写入类型选项列表（值对齐 DeviceWriteItem.DataType）</summary>
        public ObservableCollection<VirtualCodeTypeOption> BinTypeOptions { get; } = new ObservableCollection<VirtualCodeTypeOption>
        {
            new VirtualCodeTypeOption { DisplayName = "无符号短整型", TypeValue = "ushort" },
            new VirtualCodeTypeOption { DisplayName = "有符号短整型", TypeValue = "short" },
            new VirtualCodeTypeOption { DisplayName = "无符号整型", TypeValue = "uint" },
            new VirtualCodeTypeOption { DisplayName = "有符号整型", TypeValue = "int" },
            new VirtualCodeTypeOption { DisplayName = "单精度浮点型", TypeValue = "float" },
            new VirtualCodeTypeOption { DisplayName = "双精度浮点型", TypeValue = "double" }
        };

        private VirtualCodeTypeOption _SelectedBinType;
        /// <summary>当前选中的分档写入类型选项</summary>
        public VirtualCodeTypeOption SelectedBinType
        {
            get => _SelectedBinType;
            set
            {
                Set(ref _SelectedBinType, value);
                if (value != null)
                    BinType = value.TypeValue;
            }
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
            VirtualCodeType = vm.VirtualCodeType;
            VirtualCodeLength = vm.VirtualCodeLength;
            BinAddress = vm.BinAddress;
            BinType = vm.BinType;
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

        /// <summary>根据当前分档写入类型值同步选中的下拉选项</summary>
        public void SyncSelectedBinType()
        {
            foreach (var opt in BinTypeOptions)
            {
                if (string.Equals(opt.TypeValue, BinType, System.StringComparison.OrdinalIgnoreCase))
                {
                    _SelectedBinType = opt;
                    OnPropertyChanged(nameof(SelectedBinType));
                    return;
                }
            }
        }
    }
}
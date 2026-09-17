using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.SummaryQueue.Send.Presentation
{
    /// <summary>
    /// 发送汇总队列节点属性面板数据
    /// </summary>
    public class WinSendSummaryQueueNodeVM : DataModelParaBase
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

        /// <summary>发送值（手动填写，默认"1"，引用变量时此值作为备用）</summary>
        private string _SendValue = "1";
        public string SendValue
        {
            get => _SendValue;
            set
            {
                Set(ref _SendValue, value);
                OnPropertyChanged(nameof(DisplayValue));
            }
        }

        /// <summary>引用的文本变量Key</summary>
        private string _SendValueKey;
        public string SendValueKey
        {
            get => _SendValueKey;
            set
            {
                Set(ref _SendValueKey, value);
                OnPropertyChanged(nameof(IsReferenced));
                OnPropertyChanged(nameof(DisplayValue));
            }
        }

        /// <summary>引用的文本变量显示名</summary>
        private string _SendValueStr;
        public string SendValueStr
        {
            get => _SendValueStr;
            set
            {
                Set(ref _SendValueStr, value);
                OnPropertyChanged(nameof(DisplayValue));
            }
        }

        /// <summary>是否已引用变量（用于控制 IsReadOnly 和 ShowClearButton）</summary>
        public bool IsReferenced => !string.IsNullOrEmpty(SendValueKey);

        /// <summary>
        /// TextBox 显示值：引用时显示变量名，未引用时显示手动填写的值
        /// </summary>
        public string DisplayValue
        {
            get => IsReferenced ? SendValueStr : SendValue;
            set
            {
                if (IsReferenced)
                {
                    // 引用状态下被清空（清除按钮触发）：清除引用
                    if (string.IsNullOrEmpty(value))
                    {
                        SendValueKey = null;
                        SendValueStr = null;
                    }
                }
                else
                {
                    // 未引用：写入手动填写的值
                    SendValue = value;
                }
            }
        }

        public WinSendSummaryQueueNodeVM()
        {
        }

        public WinSendSummaryQueueNodeVM(WinSendSummaryQueueNodeVM vm)
        {
            if (vm == null)
                return;
            ToolName = vm.ToolName;
            Label = vm.Label;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            SendValue = vm.SendValue;
            SendValueKey = vm.SendValueKey;
            SendValueStr = vm.SendValueStr;
        }
    }
}

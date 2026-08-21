using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Views;
using System.Collections.Generic;
using System.Windows;

namespace Samsun.SGamma.StationNode.ViewModels
{
    /// <summary>
    /// 发送开始信号节点视图模型
    /// </summary>
    public class WinSendStartSignalNodeVM : DataModelParaBase
    {
        /// <summary>
        /// 关闭窗口动作
        /// </summary>
        public Action CloseAction { get; set; }

        /// <summary>
        /// 确认命令
        /// </summary>
        public IRelayCommand ConfirmCommand { get; }

        /// <summary>
        /// 关闭命令
        /// </summary>
        public IRelayCommand CloseCommand { get; }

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

        private string _DeviceName;
        public string DeviceName
        {
            get => _DeviceName;
            set => Set(ref _DeviceName, value);
        }

        private List<string> _DeviceList;
        public List<string> DeviceList
        {
            get => _DeviceList;
            set => Set(ref _DeviceList, value);
        }

        private string _WindowTitle;
        public string WindowTitle
        {
            get => _WindowTitle;
            set => Set(ref _WindowTitle, value);
        }

        public WinSendStartSignalNodeVM()
        {
            ConfirmCommand = new RelayCommand(Confirm);
            CloseCommand = new RelayCommand(() => CloseAction?.Invoke());
            DeviceList = DeviceDriverHelper.GetDeviceNames();
        }

        public WinSendStartSignalNodeVM(WinSendStartSignalNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            Label = vm.Label;
            DeviceName = vm.DeviceName;
            DeviceList = vm.DeviceList;
            WindowTitle = vm.WindowTitle;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }

        /// <summary>
        /// 确认当前配置
        /// </summary>
        private void Confirm()
        {
            if (string.IsNullOrWhiteSpace(ToolName))
            {
                TipExtension.Error("请输入工具名称".ToLanguage());
                return;
            }

            // 通过 Window 的 DataContext 找到对应的 View 并保存
            if (Application.Current.Windows.Count > 0)
            {
                foreach (var window in Application.Current.Windows)
                {
                    if (window is WinSendStartSignalNode win && win.DataContext == this)
                    {
                        win.SaveSnapshot(this);
                        break;
                    }
                }
            }

            CloseAction?.Invoke();
        }
    }
}

using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Views;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.StationNode.ViewModels
{
    /// <summary>
    /// 判断开始信号节点视图模型
    /// 固定匹配 ushort 类型的 1，无需配置 MatchValue/DataType
    /// </summary>
    public class WinReceiveStartSignalNodeVM : DataModelParaBase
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

        private string toolName = string.Empty;
        public string ToolName
        {
            get => toolName;
            set => Set(ref toolName, value);
        }

        private string label = string.Empty;
        public string Label
        {
            get => label;
            set => Set(ref label, value);
        }

        private string deviceName = string.Empty;
        public string DeviceName
        {
            get => deviceName;
            set => Set(ref deviceName, value);
        }

        private List<string> deviceList = new List<string>();
        public List<string> DeviceList
        {
            get => deviceList;
            set => Set(ref deviceList, value);
        }

        /// <summary>延时（毫秒），默认 1</summary>
        private int waitTimeMs = 1;
        public int WaitTimeMs
        {
            get => waitTimeMs;
            set => Set(ref waitTimeMs, value);
        }

        /// <summary>
        /// 构造函数
        /// </summary>
        public WinReceiveStartSignalNodeVM()
        {
            ConfirmCommand = new RelayCommand(Confirm);
            CloseCommand = new RelayCommand(() => CloseAction?.Invoke());
        }

        /// <summary>
        /// 拷贝构造函数
        /// </summary>
        public WinReceiveStartSignalNodeVM(WinReceiveStartSignalNodeVM vm)
        {
            if (vm == null)
                return;

            ToolName = vm.ToolName;
            Label = vm.Label;
            DeviceName = vm.DeviceName;
            WaitTimeMs = vm.WaitTimeMs;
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
                    if (window is WinReceiveStartSignalNode win && win.DataContext == this)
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

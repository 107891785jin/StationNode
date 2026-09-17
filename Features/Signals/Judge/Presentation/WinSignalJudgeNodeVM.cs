using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.Language;
using System.Windows;

namespace Samsun.SGamma.StationNode.Features.Signals.Judge.Presentation
{
    /// <summary>
    /// 信号判断节点视图模型（判断开始/结束信号合并）。
    /// 固定匹配 ushort 类型的 1；延时与设备均从工位参数配置读取，不在节点上单独配置
    /// </summary>
    public class WinSignalJudgeNodeVM : DataModelParaBase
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

        /// <summary>
        /// 构造函数
        /// </summary>
        public WinSignalJudgeNodeVM()
        {
            ConfirmCommand = new RelayCommand(Confirm);
            CloseCommand = new RelayCommand(() => CloseAction?.Invoke());
        }

        /// <summary>
        /// 拷贝构造函数
        /// </summary>
        public WinSignalJudgeNodeVM(WinSignalJudgeNodeVM vm)
        {
            if (vm == null)
                return;

            ToolName = vm.ToolName;
            Label = vm.Label;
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
            if (System.Windows.Application.Current.Windows.Count > 0)
            {
                foreach (var window in System.Windows.Application.Current.Windows)
                {
                    if (window is WinSignalJudgeNode win && win.DataContext == this)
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
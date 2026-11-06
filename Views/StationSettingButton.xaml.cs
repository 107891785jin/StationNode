using System;
using System.Windows;
using System.Windows.Controls;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 工位参数 / 工位设置 入口按钮：分别弹出"工位参数"（参数/说明）与"工位设置"（工位/模板）两个独立窗口
    /// </summary>
    public partial class StationSettingButton : UserControl
    {
        public StationSettingButton()
        {
            InitializeComponent();
            // 按钮文字由 XAML {x:Static models:NodeNames.StationParam/StationSetting} 提供（已 ToLanguage）
            // 与工位参数窗口一致：构造时即订阅语言切换事件（不再依赖 Loaded 事件接线，避免永不订阅导致不刷新）
            LocalizationManager.CultureChanged += OnCultureChanged;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            LocalizationManager.CultureChanged -= OnCultureChanged;
        }

        /// <summary>
        /// 语言切换回调：常驻状态栏按钮原地刷新，无需重建控件。
        /// 宿主在 ChangeLanguage 时逐个调用订阅者，本处理器抛异常不影响其他订阅者。
        /// </summary>
        private void OnCultureChanged(object sender, EventArgs e)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null)
                return;

            if (dispatcher.CheckAccess())
            {
                RefreshTexts();
            }
            else
            {
                dispatcher.Invoke(RefreshTexts);
            }
        }

        private void RefreshTexts()
        {
            paramButton.Content = NodeNames.StationParam;
            settingButton.Content = NodeNames.StationSetting;
        }

        private void ParamButtonClick(object sender, RoutedEventArgs e)
        {
            Open(new WinStationSetting());
        }

        private void SettingButtonClick(object sender, RoutedEventArgs e)
        {
            Open(new WinStationProcessSetting());
        }

        private void Open(Window window)
        {
            window.Owner = ElementExtension.MainWin;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.ShowDialog();
        }
    }
}
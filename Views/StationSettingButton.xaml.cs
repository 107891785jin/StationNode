using System.Windows;
using System.Windows.Controls;
using Samsun.SGamma.Common.UI.Extensions;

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
using System.Windows;
using System.Windows.Controls;
using Samsun.SGamma.Common.UI.Extensions;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 工位设置按钮，点击弹出统一参数设置窗体
    /// </summary>
    public partial class StationSettingButton : UserControl
    {
        public StationSettingButton()
        {
            InitializeComponent();
        }

        private void SettingButtonClick(object sender, RoutedEventArgs e)
        {
            var window = new WinStationSetting();
            window.Owner = ElementExtension.MainWin;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.ShowDialog();
        }
    }
}

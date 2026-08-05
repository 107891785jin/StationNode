using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
{
    /// <summary>
    /// WinDetectionNode.xaml 的交互逻辑
    /// </summary>
    public partial class WinDetectionNode : Window, IElementPropertyPanel
    {
        private WinDetectionNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinDetectionNode()
        {
            InitializeComponent();

            Title = $"[工位] 检测节点 {NodeVersionInfo.NodeVersion}";
            WindowTitleText.Text = Title;

            VM = DataContext as WinDetectionNodeVM;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
            DataContext = null;
            VM = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is DetectionLogNode node)
            {
                VM.ToolName = node.Name;
                VM.Label = node.Label;
                node.Inputs ??= VM;

                var config = ContainerBuilderHelper.Resolve<IConfig>();
                if (config != null)
                {
                    VM.EnablePrint = config.ReadConfig("日志参数", "检测日志启用打印", true);
                }
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnOpenLogDir_Click(object sender, RoutedEventArgs e)
        {
            LogElementNodeHelper.OpenLogDirectory();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is DetectionLogNode node)
            {
                node.Inputs = new WinDetectionNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
            }

            var config = ContainerBuilderHelper.Resolve<IConfig>();
            if (config != null)
            {
                config.WriteConfig("日志参数", "检测日志启用打印", VM.EnablePrint);
            }

            // 同步更新全局参数模型，避免项目保存时覆盖用户修改的参数
            BackgroundThread.StartUp.ParamModel.DetectionLogEnabled = VM.EnablePrint;

            Close();
        }
    }
}

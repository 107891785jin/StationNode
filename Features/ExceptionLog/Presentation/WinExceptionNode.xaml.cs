using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Extensions;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Utils;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.Language;
using Samsun.SGamma.Common;
using Samsun.SGamma.StationNode.Features.ExceptionLog;

namespace Samsun.SGamma.StationNode.Features.ExceptionLog.Presentation
{
    public partial class WinExceptionNode : Window, IElementPropertyPanel
    {
        private WinExceptionNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }

        private WinExceptionNodeVM OriginalSnapshot { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinExceptionNode()
        {
            InitializeComponent();
            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.Exception} ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;
            VM = DataContext as WinExceptionNodeVM;
            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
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
            if (ElementNode is ExceptionLogNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinExceptionNodeVM(node.Inputs) : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                try
                {
                    node.CheckInput();
                    if (node.Inputs != null)
                    {
                        // 将节点已引用的异常信息变量同步给控件，使打开界面时正确显示当前引用
                        VM.VariableDefine = node.Inputs.VariableDefine;
                        VM.VariableTypes = node.Inputs.VariableTypes;
                        // 兼容旧配置：若变量定义名称缺失，用节点输入定义的名称（如"异常信息"）补全标题显示
                        if (string.IsNullOrEmpty(VM.VariableDefine?.Name) && node.InputDefines?.Length > 0)
                            VM.VariableDefine.Name = node.InputDefines[0].Name;
                    }
                }
                catch (Exception ex)
                {
                    LogHelper.Error($"异常日志节点加载出错{ex.Message}");
                    TipExtension.Warning($"异常日志节点加载出错{ex.Message}");
                }
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinExceptionNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
                // 将控件中选择的异常信息变量写回节点输入
                if (node.InputDefines?.Length > 0)
                    node.InputDefines[0] = VM.VariableDefine;
            }
            Close();
        }

        private void BtnCancle_Click(object sender, RoutedEventArgs e)
        {
            if (IsConfirmed || ElementNode is not ExceptionLogNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinExceptionNodeVM(OriginalSnapshot) : null;
            if (node.InputDefines?.Length > 0)
                node.InputDefines[0] = OriginalSnapshot.VariableDefine;
        }
    }
}

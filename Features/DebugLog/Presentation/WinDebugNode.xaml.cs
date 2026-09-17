using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Extensions;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Utils;
using System.Windows;
using System.Windows.Input;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Features.DebugLog;

namespace Samsun.SGamma.StationNode.Features.DebugLog.Presentation
{
    public partial class WinDebugNode : Window, IElementPropertyPanel
    {
        private WinDebugNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private string OriginalNodeLabel { get; set; }

        private string OriginalInputRefId { get; set; }

        private WinDebugNodeVM OriginalSnapshot { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinDebugNode()
        {
            InitializeComponent();
            Title = $"{NodeNames.DisplayStationPrefix}{NodeNames.Debug} ".ToLanguage()+ NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;
            VM = DataContext as WinDebugNodeVM;
            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            RestoreNodeStateIfCancelled();

            Owner = null;
            DataContext = null;
            VM = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is DebugLogNode node)
            {
                IsConfirmed = false;
                OriginalNodeName = node.Name;
                OriginalNodeLabel = node.Label;
                OriginalSnapshot = node.Inputs != null ? new WinDebugNodeVM(node.Inputs) : null;
                OriginalInputRefId = node.InputDefines?.Length > 0 ? node.InputDefines[0].RefId : null;

                VM.ToolName = node.Name;
                VM.Label = node.Label;
                VM.IsAsync = node.Inputs?.IsAsync ?? true;
                try
                {
                    node.CheckInput();
                    if (node.Inputs != null)
                    {
                        // 将节点已引用的文本变量同步给控件，使打开界面时正确显示当前引用/输入
                        VM.VariableDefine = node.Inputs.VariableDefine;
                        VM.VariableTypes = node.Inputs.VariableTypes;
                        // 兼容旧配置：若变量定义名称缺失，用节点输入定义的名称（如"文本"）补全标题显示
                        if (string.IsNullOrEmpty(VM.VariableDefine?.Name) && node.InputDefines?.Length > 0)
                            VM.VariableDefine.Name = node.InputDefines[0].Name;
                    }
                }
                catch (Exception ex)
                {
                    VM.VariableDefine = new VariableDefine("文本", EnumVariableType.Text) { IsRef = false };
                    TipExtension.Warning(ex.Message);
                }
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is DebugLogNode node)
            {
                IsConfirmed = true;
                node.Inputs = new WinDebugNodeVM(VM);
                node.Name = node.Inputs.ToolName;
                node.Label = VM.Label;
                // 将控件中选择/输入的文本变量写回节点输入
                if (node.InputDefines?.Length > 0)
                    node.InputDefines[0] = VM.VariableDefine;
            }
            Close();
        }

        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not DebugLogNode node)
                return;

            node.Name = OriginalNodeName;
            node.Label = OriginalNodeLabel;
            node.Inputs = OriginalSnapshot != null ? new WinDebugNodeVM(OriginalSnapshot) : null;
            if (node.InputDefines?.Length > 0 && OriginalSnapshot != null)
                node.InputDefines[0] = OriginalSnapshot.VariableDefine;
        }

    }
}

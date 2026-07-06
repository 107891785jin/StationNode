using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
{
    /// <summary>
    /// WinExceptionNode.xaml 的交互逻辑
    /// 异常日志节点属性面板，支持选择文本类型变量作为异常信息
    /// </summary>
    public partial class WinExceptionNode : Window, IElementPropertyPanel
    {
        private WinExceptionNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinExceptionNode()
        {
            InitializeComponent();
            VM = DataContext as WinExceptionNodeVM;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                VM.ToolName = node.Name;
                node.Inputs ??= VM;
                // 回显已选变量名称
                if (node.Inputs != null)
                {
                    VM.ExceptionInfoDisplayName = node.Inputs.ExceptionInfoDisplayName;
                    if (node.Inputs.ExceptionInfoVariable != null)
                    {
                        VM.ExceptionInfoVariable.RefId = node.Inputs.ExceptionInfoVariable.RefId;
                    }
                }
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        /// <summary>
        /// 选择文本类型变量作为异常信息
        /// </summary>
        private void BtnSelectExceptionInfoVariable_Click(object sender, RoutedEventArgs e)
        {
            if (VM?.ExceptionInfoVariable == null)
                return;

            try
            {
                IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                designer.VariableSelector(VM.ExceptionInfoVariable, ElementNode);

                if (VM.ExceptionInfoVariable.RefId != null)
                {
                    VM.ExceptionInfoDisplayName = ResolveVariableDisplayName(VM.ExceptionInfoVariable.RefId);
                }
                else
                {
                    VM.ExceptionInfoDisplayName = string.Empty;
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error("选择异常信息变量异常", ex);
            }
        }

        /// <summary>
        /// 根据变量Id解析变量的显示名称
        /// </summary>
        private string ResolveVariableDisplayName(string refId)
        {
            try
            {
                IGlobalVariableManager globalVbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var globalVb = globalVbManager.Get(refId);
                if (globalVb != null)
                    return $"全局变量.{globalVb.Name}";

                ISystemVariableManager systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
                var systemVb = systemVbManager.GetVariableDefineById(refId);
                if (systemVb != null)
                    return $"系统变量.{systemVb.Name}";

                IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var elementNode = designer.GetVariableElementNode(refId);
                if (elementNode != null)
                {
                    var vd = elementNode.OutputDefines?.FirstOrDefault(r => r.Id == refId);
                    if (vd != null)
                        return $"{elementNode.Name}.{vd.Name}";
                }
            }
            catch
            {
            }
            return "未知变量";
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is ExceptionLogNode node)
            {
                node.Inputs = new WinExceptionNodeVM(VM);
                node.Name = node.Inputs.ToolName;
            }
            Close();
        }
    }
}

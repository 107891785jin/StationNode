using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.SDK;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
{
    /// <summary>
    /// WinProcessNode.xaml 的交互逻辑
    /// </summary>
    public partial class WinProcessNode : Window, IElementPropertyPanel
    {
        private WinProcessNodeVM VM { get; set; }

        public AElementNode ElementNode { get; set; }

        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        public WinProcessNode()
        {
            InitializeComponent();

            VM = DataContext as WinProcessNodeVM;

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (ElementNode is PorcessLogNode node)
            {
                VM.ToolName = node.Name;
                node.Inputs ??= VM;
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (ElementNode is PorcessLogNode node2)
            {
                node2.Inputs = new WinProcessNodeVM(VM);
                node2.Name = node2.Inputs.ToolName;
            }

            Close();
        }

        private bool GetInputValues(VariableDefine vb, ref string vbname, ref string vbkey)
        {
            IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            designer.VariableSelector(vb, ElementNode);
            if (vb.RefId != null)
            {
                IGlobalVariableManager globalvbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var globalvb = globalvbManager.Get(vb.RefId);
                if (globalvb != null)
                {
                    vbname = $"全局变量.{globalvb.Name}";
                    vbkey = vb.RefId;
                    return true;
                }
                else
                {
                    ISystemVariableManager systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
                    var systemvb = systemVbManager.GetVariableDefineById(vb.RefId);
                    if (systemvb != null)
                    {
                        vbname = $"系统变量.{systemvb.Name}";
                        vbkey = vb.RefId;
                        return true;
                    }
                    else
                    {
                        var elementNode = designer.GetVariableElementNode(vb.RefId);
                        if (elementNode != null)
                        {
                            var vd = elementNode.OutputDefines.Where(r => r.Id == vb.RefId).FirstOrDefault();
                            vbname = $"{elementNode.Name}.{vd.Name}";
                            vbkey = vb.RefId;
                            return true;
                        }
                        else
                        {
                            return false;
                        }
                    }
                }
            }
            else
            {
                return false;
            }
        }

    }
}

using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Core;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 设置全局变量节点属性面板交互逻辑
    /// </summary>
    public partial class WinVirtualCodeSetNode : Window, IElementPropertyPanel, IVirtualCodeSetNodeViewHost
    {
        private WinVirtualCodeSetNodeVM VM { get; set; }

        private bool IsConfirmed { get; set; }

        private string OriginalNodeName { get; set; }

        private WinVirtualCodeSetNodeVM OriginalSnapshot { get; set; }

        /// <summary>
        /// 当前关联的节点对象
        /// </summary>
        public AElementNode ElementNode { get; set; }

        /// <summary>
        /// 显示属性面板
        /// </summary>
        /// <returns> 是否确认关闭 </returns>
        public bool ShowProperty()
        {
            Owner = ElementExtension.MainWin;
            return this.ShowDialogWithMask();
        }

        /// <summary>
        /// 构造函数
        /// </summary>
        public WinVirtualCodeSetNode()
        {
            InitializeComponent();

            Title = $"[工位] 虚拟码设置节点 {NodeVersionInfo.NodeVersion}";
            WindowTitleText.Text = Title;

            VM = DataContext as WinVirtualCodeSetNodeVM;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        /// <summary>
        /// 窗口卸载时恢复未确认的数据并释放事件
        /// </summary>
        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            RestoreNodeStateIfCancelled();

            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;

            if (VM != null)
            {
                VM.CloseAction = null;
                VM.CleanupSubscriptions();
                VM.DetachHost();
            }

            DataContext = null;
            VM = null;
            Owner = null;
        }

        /// <summary>
        /// 窗口加载时初始化节点快照和宿主绑定
        /// </summary>
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (VM == null)
            {
                return;
            }

            IsConfirmed = false;
            VM.CloseAction = Close;

            if (ElementNode is VirtualCodeSetNode node)
            {
                OriginalNodeName = node.Name;
                OriginalSnapshot = node.Inputs != null ? new WinVirtualCodeSetNodeVM(node.Inputs) : CreateEmptySnapshot(node.Name);
                VM.AttachHost(this, node.Name, node.Inputs);
                node.Inputs ??= VM;
            }
        }

        /// <summary>
        /// 拖动窗口
        /// </summary>
        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        /// <summary>
        /// 鼠标在映射列表区域滚动时，滚动父级内容
        /// </summary>
        private void OnMappingListPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var scrollViewer = FindVisualChild<ScrollViewer>(sender as DependencyObject);
            if (scrollViewer == null)
            {
                return;
            }

            if ((e.Delta > 0 && scrollViewer.VerticalOffset <= 0)
                || (e.Delta < 0 && scrollViewer.VerticalOffset >= scrollViewer.ScrollableHeight))
            {
                e.Handled = true;
                var parentScrollViewer = FindVisualParent<ScrollViewer>(scrollViewer);
                parentScrollViewer?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source = sender,
                });
            }
        }

        /// <summary>
        /// 行点击事件处理（支持 Ctrl/Shift 多选）
        /// </summary>
        private void OnRowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Grid grid || grid.Tag is not VirtualCodeMappingData clickedItem)
            {
                return;
            }

            var isCtrlPressed = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            var isShiftPressed = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

            VM.HandleRowClick(clickedItem, isCtrlPressed, isShiftPressed);
            e.Handled = true;
        }

        /// <summary>
        /// 选择节点输出变量（右列）
        /// </summary>
        /// <param name="inputIndex"> 输入索引 </param>
        /// <param name="name"> 变量名称 </param>
        /// <param name="key"> 变量标识 </param>
        /// <returns> 是否选择成功 </returns>
        public bool TrySelectNodeOutput(int inputIndex, out string name, out string key)
        {
            name = string.Empty;
            key = string.Empty;

            if (ElementNode is not VirtualCodeSetNode node)
            {
                return false;
            }

            var currentMapping = inputIndex >= 0 && inputIndex < VM.Mappings.Count ? VM.Mappings[inputIndex] : null;
            if (currentMapping == null)
            {
                return false;
            }

            IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            var vb = designer.VariableSelector([currentMapping.VariableType], node);

            if (vb == null || vb.RefId == null)
                return false;

            var globalVbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
            var globalVb = globalVbManager.Get(vb.RefId);
            if (globalVb != null)
            {
                name = $"全局变量.{globalVb.Name}";
                key = vb.RefId;
                return true;
            }

            var systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
            var systemVb = systemVbManager.GetVariableDefineById(vb.RefId);
            if (systemVb != null)
            {
                name = $"系统变量.{systemVb.Name}";
                key = vb.RefId;
                return true;
            }

            var element = designer.GetVariableElementNode(vb.RefId);
            if (element != null)
            {
                var vd = element.GetOutputs()?.FirstOrDefault(r => r.Id == vb.RefId);
                if (vd != null)
                {
                    var taskName = designer.GetTask(element).Name;
                    name = $"{taskName}.{element.Name}.{vd.Name}";
                    key = vb.RefId;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 选择目标变量（左列，支持全局变量与系统变量）
        /// </summary>
        /// <param name="name"> 变量名称 </param>
        /// <param name="key"> 变量标识 </param>
        /// <returns> 是否选择成功 </returns>
        public bool TrySelectVariable(out EnumVariableType variableType, out string name, out string key)
        {
            name = string.Empty;
            key = string.Empty;
            variableType = EnumVariableType.Text;

            if (ElementNode is not VirtualCodeSetNode node)
            {
                return false;
            }

            IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            var vb = designer.VariableSelector([EnumVariableType.Text, EnumVariableType.Number, EnumVariableType.Boolean], node, EnumVariablCollectionType.Global);

            if (vb == null || vb.RefId == null)
                return false;

            variableType = vb.VariableType;

            var globalVbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
            var globalVb = globalVbManager.Get(vb.RefId);
            if (globalVb != null)
            {
                name = $"全局变量.{globalVb.Name}";
                key = vb.RefId;
                return true;
            }

            var systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
            var systemVb = systemVbManager.GetVariableDefineById(vb.RefId);
            if (systemVb != null)
            {
                name = $"系统变量.{systemVb.Name}";
                key = vb.RefId;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 获取 DeviceReadElementNode 节点的输出项
        /// </summary>
        /// <returns> 映射集合 </returns>
        public IEnumerable<VirtualCodeMappingData> CollectDeviceReadOutputs()
        {
            return CollectOutputsByNodeType("DeviceReadElementNode", null, ["是否成功", "消息", "耗时", "结束时间"], true);
        }

        /// <summary>
        /// 获取 ImageCaptureSetting 节点的 id_ 前缀输出项
        /// </summary>
        /// <returns> 映射集合 </returns>
        public IEnumerable<VirtualCodeMappingData> CollectImageCaptureOutputs()
        {
            return CollectOutputsByNodeType("ImageCaptureSetting", "id_");
        }

        /// <summary>
        /// 自动匹配全局变量中 [工位x]虚拟码x 的项，按虚拟码序号排序
        /// </summary>
        /// <returns> 排序后的全局变量定义集合 </returns>
        public IEnumerable<VariableDefine> AutoMatchGlobalVariables()
        {
            try
            {
                IGlobalVariableManager globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var allVariables = globalVariableManager.GlobalVariableDefines;
                var workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var taskTree = workflowDesigner.GetTaskTree(ElementNode);

                var stationName = LogElementNodeHelper.GetStationSegments(taskTree.Data.Name).FirstOrDefault();

                if (allVariables == null || allVariables.Length == 0)
                {
                    return Enumerable.Empty<VariableDefine>();
                }

                // 过滤出包含指定工位名称的虚拟码，格式为 [工位x]虚拟码x
                var pattern = new Regex($@"\[{stationName}\]虚拟码(\d+)", RegexOptions.Compiled);
                return allVariables
                    .Where(r => r != null && !string.IsNullOrWhiteSpace(r.Name) && r.Name.Contains("虚拟码"))
                    .Select(r => new { Variable = r, Match = pattern.Match(r.Name) })
                    .Where(r => r.Match.Success)
                    .OrderBy(r => int.Parse(r.Match.Groups[1].Value))
                    .Select(r => r.Variable)
                    .ToList();
            }
            catch (Exception ex)
            {
                LogHelper.Error("自动匹配全局变量失败", ex);
                return Enumerable.Empty<VariableDefine>();
            }
        }

        /// <summary>
        /// 收集指定类型节点的输出项
        /// </summary>
        /// <param name="nodeType">节点类型</param>
        /// <param name="outputNamePrefix">输出名称前缀过滤，为 null 时收集全部输出</param>
        /// <param name="exceptitems">排除的输出项</param>
        /// <returns>映射集合</returns>
        private IEnumerable<VirtualCodeMappingData> CollectOutputsByNodeType(string nodeType, string? outputNamePrefix = null, string[]? exceptitems = null, bool onlyLast = false)
        {
            if (ElementNode == null)
            {
                return Enumerable.Empty<VirtualCodeMappingData>();
            }

            try
            {
                IWorkflowDesigner workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var taskTree = workflowDesigner.GetTaskTree(ElementNode);
                if (taskTree == null)
                {
                    return Enumerable.Empty<VirtualCodeMappingData>();
                }

                AElementNode lastNode = null;

                List<VirtualCodeMappingData> mappings = new List<VirtualCodeMappingData>();

                taskTree.Preorder(r =>
                {
                    if (r == null)
                    {
                        return true;
                    }

                    if (ReferenceEquals(r, ElementNode))
                    {
                        if (onlyLast)
                        {
                            foreach (var item in CreateMappingsFromOutputs(lastNode, outputNamePrefix, exceptitems))
                            {
                                mappings.Add(item);
                            }
                        }
                        return false;
                    }

                    if (r.NodeType != nodeType)
                    {
                        return true;
                    }

                    lastNode = r;

                    if (!onlyLast)
                    {
                        foreach (var item in CreateMappingsFromOutputs(r, outputNamePrefix, exceptitems))
                        {
                            mappings.Add(item);
                        }
                    }
                    return true;
                });

                return mappings;
            }
            catch (System.Exception ex)
            {
                LogHelper.Error($"收集[{nodeType}]节点输出失败", ex);
                return Enumerable.Empty<VirtualCodeMappingData>();
            }
        }

        /// <summary>
        /// 保存界面快照到节点
        /// </summary>
        /// <param name="snapshot"> 当前配置快照 </param>
        public void SaveSnapshot(WinVirtualCodeSetNodeVM snapshot)
        {
            if (ElementNode is VirtualCodeSetNode node)
            {
                IsConfirmed = true;
                node.Inputs = snapshot;
                node.Name = snapshot.ToolName;
                node.Label = snapshot.Label;

                var variableDefine = new List<VariableDefine>();
                foreach (var item in VM.Mappings)
                {
                    if (item.NodeOutputId == null)
                        continue;
                    variableDefine.Add(new VariableDefine() { RefId = item.NodeOutputId, IsRef = true });
                }

                node.SetInputDefines(variableDefine.ToArray());
            }
        }

        /// <summary>
        /// 使用当前快照测试节点执行
        /// </summary>
        /// <param name="snapshot"> 当前配置快照 </param>
        /// <returns> 是否执行成功 </returns>
        public bool TestSnapshot(WinVirtualCodeSetNodeVM snapshot)
        {
            if (ElementNode is not VirtualCodeSetNode node)
            {
                return false;
            }

            var factory = new VirtualCodeSetNodeFactory();
            var originalNodeName = node.Name;
            var originalInputs = node.Inputs != null ? new WinVirtualCodeSetNodeVM(node.Inputs) : null;

            try
            {
                node.Name = snapshot.ToolName;
                node.Label = snapshot.Label;
                node.Inputs = snapshot;

                VirtualCodeSetNodeStatement statement = factory.CreateStatement(node, new Dictionary<string, ElementOutputInfo>()) as VirtualCodeSetNodeStatement;
                var result = statement?.Run() ?? ExecutionResult.Error;
                return result.IsSuccess();
            }
            catch (Exception ex)
            {
                LogHelper.Error("测试节点执行失败", ex);
                return false;
            }
            finally
            {
                node.Name = originalNodeName;
                node.Inputs = originalInputs != null ? new WinVirtualCodeSetNodeVM(originalInputs) : null;
            }
        }

        /// <summary>
        /// 未确认关闭时恢复节点原始状态
        /// </summary>
        private void RestoreNodeStateIfCancelled()
        {
            if (IsConfirmed || ElementNode is not VirtualCodeSetNode node)
            {
                return;
            }

            node.Name = OriginalNodeName;
            node.Inputs = OriginalSnapshot != null ? new WinVirtualCodeSetNodeVM(OriginalSnapshot) : null;
        }

        /// <summary>
        /// 创建空快照
        /// </summary>
        /// <param name="nodeName"> 节点名称 </param>
        /// <returns> 空快照对象 </returns>
        private static WinVirtualCodeSetNodeVM CreateEmptySnapshot(string nodeName)
        {
            var snapshot = new WinVirtualCodeSetNodeVM
            {
                NodeName = nodeName
            };
            return snapshot;
        }

        /// <summary>
        /// 解析输入索引对应的变量定义，索引越界时创建临时定义
        /// </summary>
        /// <param name="node"> 节点对象 </param>
        /// <param name="inputIndex"> 输入索引 </param>
        /// <returns> 变量定义 </returns>
        private static VariableDefine ResolveInputDefine(VirtualCodeSetNode node, int inputIndex)
        {
            var inputDefines = node.InputDefines;
            if (inputIndex >= 0 && inputIndex < inputDefines.Length)
            {
                return inputDefines[inputIndex];
            }

            return new VariableDefine(string.Empty, EnumVariableType.Text);
        }

        /// <summary>
        /// 从节点输出中提取映射数据
        /// </summary>
        /// <param name="elementNode"> 节点对象 </param>
        /// <param name="outputNamePrefix"> 输出名称前缀过滤，为 null 时收集全部输出 </param>
        /// <returns> 映射集合 </returns>
        private static IEnumerable<VirtualCodeMappingData> CreateMappingsFromOutputs(AElementNode elementNode, string? outputNamePrefix, string[]? exceptitems)
        {
            var outputs = elementNode.GetOutputs();
            if (outputs == null || outputs.Length == 0)
            {
                return Enumerable.Empty<VirtualCodeMappingData>();
            }

            List<VirtualCodeMappingData> mappings = new List<VirtualCodeMappingData>();
            foreach (var output in outputs)
            {
                if (string.IsNullOrWhiteSpace(output.Id))
                {
                    continue;
                }

                if (exceptitems != null && exceptitems.Contains(output.Name))
                {
                    continue;
                }
                else if (outputNamePrefix != null && !output.Name.StartsWith(outputNamePrefix))
                {
                    continue;
                }

                mappings.Add(new VirtualCodeMappingData
                {
                    NodeOutputId = output.Id,
                    NodeOutputName = elementNode.Name + "." + output.Name,
                });
            }

            return mappings;
        }

        /// <summary>
        /// 向上查找指定类型的父级可视元素
        /// </summary>
        /// <typeparam name="T"> 父级元素类型 </typeparam>
        /// <param name="dependencyObject"> 起始可视元素 </param>
        /// <returns> 匹配到的父级元素 </returns>
        private static T? FindVisualParent<T>(DependencyObject dependencyObject) where T : DependencyObject
        {
            while (dependencyObject != null)
            {
                if (dependencyObject is T parent)
                {
                    return parent;
                }

                dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
            }

            return null;
        }

        /// <summary>
        /// 向下查找指定类型的子级可视元素
        /// </summary>
        /// <typeparam name="T"> 子级元素类型 </typeparam>
        /// <param name="dependencyObject"> 起始可视元素 </param>
        /// <returns> 匹配到的子级元素 </returns>
        private static T? FindVisualChild<T>(DependencyObject? dependencyObject) where T : DependencyObject
        {
            if (dependencyObject == null)
            {
                return null;
            }

            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(dependencyObject); i++)
            {
                var child = VisualTreeHelper.GetChild(dependencyObject, i);
                if (child is T result)
                {
                    return result;
                }

                var sub = FindVisualChild<T>(child);
                if (sub != null)
                {
                    return sub;
                }
            }

            return null;
        }
    }
}

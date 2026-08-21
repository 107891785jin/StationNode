using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Core;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Samsun.SGamma.SDK.Extensions;
using Samsun.SGamma.Utils;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 虚拟码设置节点属性面板交互逻辑（事件直接处理，不使用命令绑定）
    /// </summary>
    public partial class WinVirtualCodeSetNode : Window, IElementPropertyPanel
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

            Title = $"[工位] 虚拟码设置节点 ".ToLanguage() + NodeVersionInfo.NodeVersion;
            WindowTitleText.Text = Title;

            VM = DataContext as WinVirtualCodeSetNodeVM;
            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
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
            }

            DataContext = null;
            VM = null;
            Owner = null;
        }

        /// <summary>
        /// 窗口加载时初始化节点快照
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
                try
                {
                    node.CheckInput();
                }
                catch (Exception ex)
                {
                    TipExtension.Warning(ex.Message);
                }
                VM.Initialize(node.Name, node.Inputs);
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
            if (VM == null || sender is not Grid grid || grid.Tag is not VirtualCodeMappingData clickedItem)
            {
                return;
            }

            var isCtrlPressed = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            var isShiftPressed = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;

            VM.HandleRowClick(clickedItem, isCtrlPressed, isShiftPressed);
            e.Handled = true;
        }

        #region 按钮事件处理

        /// <summary>
        /// 新增映射项
        /// </summary>
        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            VM?.AddMapping();
        }

        /// <summary>
        /// 删除选中的映射项
        /// </summary>
        private void BtnRemove_Click(object sender, RoutedEventArgs e)
        {
            if (VM == null || !VM.HasSelectedMappings())
            {
                return;
            }

            VM.RemoveSelectedMappings();
        }

        /// <summary>
        /// 获取虚拟码（自动匹配全局变量填充左列）
        /// </summary>
        private void BtnAutoMatchVariables_Click(object sender, RoutedEventArgs e)
        {
            if (VM == null)
            {
                return;
            }

            var variables = AutoMatchGlobalVariables()?.ToList();
            if (variables == null || variables.Count == 0)
            {
                TipExtension.Error("未找到匹配的虚拟码全局变量");
                return;
            }

            // 过滤掉已存在的变量
            var existingVariableIds = new HashSet<string>(VM.Mappings.Select(m => m.VariableId).Where(id => !string.IsNullOrWhiteSpace(id)));
            var newVariables = variables.Where(v => !existingVariableIds.Contains(v.Id)).ToList();
            if (newVariables.Count == 0)
            {
                return;
            }

            // 收集左列为空的行索引
            var emptyIndices = VM.Mappings
                .Select((m, i) => new { Index = i, Mapping = m })
                .Where(x => string.IsNullOrWhiteSpace(x.Mapping.VariableId))
                .Select(x => x.Index)
                .ToList();

            // 优先填充空行
            var filledCount = 0;
            foreach (var idx in emptyIndices)
            {
                if (filledCount >= newVariables.Count)
                    break;

                VM.Mappings[idx].VariableId = newVariables[filledCount].Id;
                VM.Mappings[idx].VariableName = $"全局变量.{newVariables[filledCount].Name}";
                VM.Mappings[idx].VariableType = newVariables[filledCount].VariableType;
                filledCount++;
            }

            // 不够的再新增
            while (filledCount < newVariables.Count)
            {
                var newItem = new VirtualCodeMappingData
                {
                    VariableId = newVariables[filledCount].Id,
                    VariableName = $"全局变量.{newVariables[filledCount].Name}",
                    VariableType = newVariables[filledCount].VariableType,
                };
                VM.Mappings.Add(newItem);
                VM.SubscribeMapping(newItem);
                filledCount++;
            }

            if (VM.Mappings.Count > 0)
            {
                VM.SelectedMapping = VM.Mappings[0];
            }

            VM.UpdateItemLabels();
        }

        /// <summary>
        /// 获取采图任务（填充右列）
        /// </summary>
        private void BtnAutoCollectImageCapture_Click(object sender, RoutedEventArgs e)
        {
            FillNodeOutputs(CollectImageCaptureOutputs());
        }

        /// <summary>
        /// 获取寄存器（填充右列）
        /// </summary>
        private void BtnAutoCollectDeviceRead_Click(object sender, RoutedEventArgs e)
        {
            FillNodeOutputs(CollectDeviceReadOutputs());
        }

        /// <summary>
        /// 选择目标变量（左列）
        /// </summary>
        private void BtnSelectVariable_Click(object sender, RoutedEventArgs e)
        {
            if (VM == null || sender is not FrameworkElement fe || fe.DataContext is not VirtualCodeMappingData item)
            {
                return;
            }

            try
            {
                if (TrySelectVariable(out var variableType, out var name, out var key))
                {
                    item.VariableType = variableType;
                    item.VariableName = name;
                    item.VariableId = key;

                    // 类型不匹配时清除节点输出
                    if (!string.IsNullOrWhiteSpace(item.NodeOutputId))
                    {
                        var outputType = ResolveNodeOutputType(item.NodeOutputId);
                        if (outputType.HasValue && outputType.Value != variableType)
                        {
                            item.NodeOutputName = string.Empty;
                            item.NodeOutputId = string.Empty;
                        }
                    }
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error(ex.Message);
            }
        }

        /// <summary>
        /// 选择节点输出变量（右列）
        /// </summary>
        private void BtnSelectNodeOutput_Click(object sender, RoutedEventArgs e)
        {
            if (VM == null || sender is not FrameworkElement fe || fe.DataContext is not VirtualCodeMappingData item)
            {
                return;
            }

            try
            {
                if (TrySelectNodeOutput(item.VariableType, out var name, out var key))
                {
                    item.NodeOutputName = name;
                    item.NodeOutputId = key;
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error(ex.Message);
            }
        }

        /// <summary>
        /// 测试当前配置
        /// </summary>
        private void BtnTest_Click(object sender, RoutedEventArgs e)
        {
            if (VM == null)
            {
                return;
            }

            if (!TryCreateValidSnapshot(out var snapshot))
            {
                return;
            }

            if (TestSnapshot(snapshot))
            {
                TipExtension.Success("执行成功");
            }
        }

        /// <summary>
        /// 确认保存
        /// </summary>
        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            if (VM == null)
            {
                return;
            }

            if (!TryCreateValidSnapshot(out var snapshot))
            {
                return;
            }

            SaveSnapshot(snapshot);
            Close();
        }

        /// <summary>
        /// 取消关闭
        /// </summary>
        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        #endregion

        #region 变量选择

        /// <summary>
        /// 选择节点输出变量（右列）
        /// </summary>
        /// <param name="variableType"> 目标变量类型（用于过滤） </param>
        /// <param name="name"> 变量名称 </param>
        /// <param name="key"> 变量标识 </param>
        /// <returns> 是否选择成功 </returns>
        private bool TrySelectNodeOutput(EnumVariableType variableType, out string name, out string key)
        {
            name = string.Empty;
            key = string.Empty;

            if (ElementNode is not VirtualCodeSetNode node)
            {
                return false;
            }

            IWorkflowDesigner designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            var vb = designer.VariableSelector([variableType], node);

            if (vb == null || vb.RefId == null)
                return false;

            return TryResolveVariableDisplay(vb.RefId, out name, out key);
        }

        /// <summary>
        /// 选择目标变量（左列，支持全局变量与系统变量）
        /// </summary>
        /// <param name="variableType"> 变量类型 </param>
        /// <param name="name"> 变量名称 </param>
        /// <param name="key"> 变量标识 </param>
        /// <returns> 是否选择成功 </returns>
        private bool TrySelectVariable(out EnumVariableType variableType, out string name, out string key)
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

            return TryResolveVariableDisplay(vb.RefId, out name, out key);
        }

        /// <summary>
        /// 根据变量引用ID解析显示名称
        /// </summary>
        /// <param name="refId"> 变量引用ID </param>
        /// <param name="name"> 显示名称 </param>
        /// <param name="key"> 变量标识 </param>
        /// <returns> 是否解析成功 </returns>
        private bool TryResolveVariableDisplay(string refId, out string name, out string key)
        {
            name = string.Empty;
            key = refId;

            var globalVbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
            var globalVb = globalVbManager.Get(refId);
            if (globalVb != null)
            {
                name = globalVb.GetDisplayName();
                return true;
            }

            var systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
            var systemVb = systemVbManager.GetVariableDefineById(refId);
            if (systemVb != null)
            {
                name = systemVb.GetDisplayName();
                return true;
            }

            var designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            var element = designer.GetVariableElementNode(refId);
            if (element != null)
            {
                var vd = element.GetOutputs()?.FirstOrDefault(r => r.Id == refId);
                if (vd != null)
                {
                    name = vd.GetDisplayName();
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 根据节点输出引用ID解析其变量类型
        /// </summary>
        private EnumVariableType? ResolveNodeOutputType(string outputId)
        {
            try
            {
                var designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var globalVbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var globalVb = globalVbManager.Get(outputId);
                if (globalVb != null)
                    return globalVb.VariableType;

                var systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
                var systemVb = systemVbManager.GetVariableDefineById(outputId);
                if (systemVb != null)
                    return systemVb.VariableType;

                var element = designer.GetVariableElementNode(outputId);
                if (element != null)
                {
                    var vd = element.GetOutputs()?.FirstOrDefault(r => r.Id == outputId);
                    if (vd != null)
                        return vd.VariableType;
                }
            }
            catch
            {
            }

            return null;
        }

        #endregion

        #region 自动收集

        /// <summary>
        /// 获取 DeviceReadElementNode 节点的输出项
        /// </summary>
        /// <returns> 映射集合 </returns>
        private IEnumerable<VirtualCodeMappingData> CollectDeviceReadOutputs()
        {
            return CollectOutputsByNodeType("DeviceReadElementNode", null, ["是否成功", "消息", "耗时", "结束时间"], true);
        }

        /// <summary>
        /// 获取 ImageCaptureSetting 节点的 id_ 前缀输出项
        /// </summary>
        /// <returns> 映射集合 </returns>
        private IEnumerable<VirtualCodeMappingData> CollectImageCaptureOutputs()
        {
            return CollectOutputsByNodeType("ImageCaptureSetting", "id_");
        }

        /// <summary>
        /// 自动匹配全局变量中 [工位x]虚拟码x 的项，按虚拟码序号排序
        /// </summary>
        /// <returns> 排序后的全局变量定义集合 </returns>
        private IEnumerable<VariableDefine> AutoMatchGlobalVariables()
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
            catch (System.Exception ex)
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
        private IEnumerable<VirtualCodeMappingData> CollectOutputsByNodeType(string nodeType, string outputNamePrefix = null, string[] exceptitems = null, bool onlyLast = false)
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
        /// 从节点输出中提取映射数据
        /// </summary>
        /// <param name="elementNode"> 节点对象 </param>
        /// <param name="outputNamePrefix"> 输出名称前缀过滤，为 null 时收集全部输出 </param>
        /// <returns> 映射集合 </returns>
        private static IEnumerable<VirtualCodeMappingData> CreateMappingsFromOutputs(AElementNode elementNode, string outputNamePrefix, string[] exceptitems)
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
                    NodeOutputName = output.GetDisplayName(),
                });
            }

            return mappings;
        }

        /// <summary>
        /// 填充节点输出到右列（优先填充空项，不够再新增）
        /// </summary>
        /// <param name="items"> 待填充的映射集合 </param>
        private void FillNodeOutputs(IEnumerable<VirtualCodeMappingData> items)
        {
            if (VM == null)
            {
                return;
            }

            var itemList = items.Where(r => r != null && !string.IsNullOrWhiteSpace(r.NodeOutputId)).ToList();
            if (itemList.Count == 0)
            {
                TipExtension.Error("未找到可用的节点输出");
                return;
            }

            // 过滤掉已存在的节点输出
            var existingOutputIds = new HashSet<string>(VM.Mappings.Select(m => m.NodeOutputId).Where(id => !string.IsNullOrWhiteSpace(id)));
            var newItems = itemList.Where(item => !existingOutputIds.Contains(item.NodeOutputId)).ToList();
            if (newItems.Count == 0)
            {
                return;
            }

            // 收集右列为空的行索引
            var emptyIndices = VM.Mappings
                .Select((m, i) => new { Index = i, Mapping = m })
                .Where(x => string.IsNullOrWhiteSpace(x.Mapping.NodeOutputId))
                .Select(x => x.Index)
                .ToList();

            // 优先填充空行
            var filledCount = 0;
            foreach (var idx in emptyIndices)
            {
                if (filledCount >= newItems.Count)
                    break;

                VM.Mappings[idx].NodeOutputId = newItems[filledCount].NodeOutputId;
                VM.Mappings[idx].NodeOutputName = newItems[filledCount].NodeOutputName;
                filledCount++;
            }

            // 不够的再新增
            while (filledCount < newItems.Count)
            {
                var newItem = new VirtualCodeMappingData
                {
                    NodeOutputId = newItems[filledCount].NodeOutputId,
                    NodeOutputName = newItems[filledCount].NodeOutputName,
                };
                VM.Mappings.Add(newItem);
                VM.SubscribeMapping(newItem);
                filledCount++;
            }

            if (VM.Mappings.Count > 0)
            {
                VM.SelectedMapping = VM.Mappings[0];
            }

            VM.UpdateItemLabels();
        }

        #endregion

        #region 快照与测试

        /// <summary>
        /// 验证并创建快照
        /// </summary>
        /// <param name="snapshot"> 输出快照 </param>
        /// <returns> 是否成功 </returns>
        private bool TryCreateValidSnapshot(out WinVirtualCodeSetNodeVM snapshot)
        {
            snapshot = new WinVirtualCodeSetNodeVM(VM);

            if (string.IsNullOrWhiteSpace(snapshot.NodeName))
            {
                TipExtension.Error("请输入工具名称");
                return false;
            }
            return true;
        }

        /// <summary>
        /// 保存界面快照到节点
        /// </summary>
        /// <param name="snapshot"> 当前配置快照 </param>
        private void SaveSnapshot(WinVirtualCodeSetNodeVM snapshot)
        {
            if (ElementNode is VirtualCodeSetNode node)
            {
                IsConfirmed = true;
                node.Inputs = snapshot;
                node.Name = snapshot.ToolName;
                node.Label = snapshot.Label;
            }
        }

        /// <summary>
        /// 使用当前快照测试节点执行
        /// </summary>
        /// <param name="snapshot"> 当前配置快照 </param>
        /// <returns> 是否执行成功 </returns>
        private bool TestSnapshot(WinVirtualCodeSetNodeVM snapshot)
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
            catch (System.Exception ex)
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

        #endregion

        #region 可视树辅助

        /// <summary>
        /// 向上查找指定类型的父级可视元素
        /// </summary>
        /// <typeparam name="T"> 父级元素类型 </typeparam>
        /// <param name="dependencyObject"> 起始可视元素 </param>
        /// <returns> 匹配到的父级元素 </returns>
        private static T FindVisualParent<T>(DependencyObject dependencyObject) where T : DependencyObject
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
        private static T FindVisualChild<T>(DependencyObject dependencyObject) where T : DependencyObject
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

        #endregion
    }
}

using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.SDK;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    /// <summary>
    /// 设置全局变量节点视图模型
    /// </summary>
    public class WinVirtualCodeSetNodeVM : DataModelParaBase
    {
        private IVirtualCodeSetNodeViewHost? host;

        /// <summary>
        /// 关闭窗口动作
        /// </summary>
        public Action CloseAction { get; set; }

        /// <summary>
        /// 新增映射命令
        /// </summary>
        public IRelayCommand AddMappingCommand { get; }

        /// <summary>
        /// 删除映射命令
        /// </summary>
        public IRelayCommand RemoveMappingCommand { get; }

        /// <summary>
        /// 获取寄存器命令
        /// </summary>
        public IRelayCommand AutoCollectDeviceReadCommand { get; }

        /// <summary>
        /// 获取采图任务命令
        /// </summary>
        public IRelayCommand AutoCollectImageCaptureCommand { get; }

        /// <summary>
        /// 获取虚拟码命令
        /// </summary>
        public IRelayCommand AutoMatchVariablesCommand { get; }

        /// <summary>
        /// 选择节点输出命令（左列）
        /// </summary>
        public IRelayCommand<VirtualCodeMappingData?> SelectNodeOutputCommand { get; }

        /// <summary>
        /// 选择目标变量命令（右列）
        /// </summary>
        public IRelayCommand<VirtualCodeMappingData?> SelectVariableCommand { get; }

        /// <summary>
        /// 清除目标变量引用命令
        /// </summary>
        public IRelayCommand<VirtualCodeMappingData?> ClearVariableCommand { get; }

        /// <summary>
        /// 清除节点输出引用命令
        /// </summary>
        public IRelayCommand<VirtualCodeMappingData?> ClearNodeOutputCommand { get; }

        /// <summary>
        /// 测试命令
        /// </summary>
        public IRelayCommand TestCommand { get; }

        /// <summary>
        /// 确认命令
        /// </summary>
        public IRelayCommand ConfirmCommand { get; }

        /// <summary>
        /// 关闭命令
        /// </summary>
        public IRelayCommand CloseCommand { get; }

        private string toolName = string.Empty;
        public string ToolName
        {
            get => toolName;
            set => Set(ref toolName, value);
        }

        private string label = string.Empty;
        public string Label
        {
            get => label;
            set => Set(ref label, value);
        }

        private string nodeName = string.Empty;

        /// <summary>
        /// 节点名称（兼容旧代码）
        /// </summary>
        public string NodeName
        {
            get => nodeName;
            set => Set(ref nodeName, value);
        }

        private ObservableCollection<VirtualCodeMappingData> mappings = new ObservableCollection<VirtualCodeMappingData>();

        /// <summary>
        /// 映射集合
        /// </summary>
        public ObservableCollection<VirtualCodeMappingData> Mappings
        {
            get => mappings;
            set => Set(ref mappings, value);
        }

        private VirtualCodeMappingData? selectedMapping;

        /// <summary>
        /// 当前选中的映射项
        /// </summary>
        public VirtualCodeMappingData? SelectedMapping
        {
            get => selectedMapping;
            set
            {
                Set(ref selectedMapping, value);
                RemoveMappingCommand.NotifyCanExecuteChanged();
            }
        }

        private bool isAllSelected = false;

        /// <summary>
        /// 是否全选（用于表头全选 CheckBox）
        /// </summary>
        public bool IsAllSelected
        {
            get => isAllSelected;
            set
            {
                Set(ref isAllSelected, value);
                foreach (var mapping in Mappings)
                {
                    mapping.IsSelected = value;
                }
                RemoveMappingCommand.NotifyCanExecuteChanged();
            }
        }

        /// <summary>
        /// 构造函数
        /// </summary>
        public WinVirtualCodeSetNodeVM()
        {
            TestCommand = new RelayCommand(Test);
            ConfirmCommand = new RelayCommand(Confirm);
            CloseCommand = new RelayCommand(() => CloseAction?.Invoke());
            AddMappingCommand = new RelayCommand(OnAddMapping);
            RemoveMappingCommand = new RelayCommand(OnRemoveMapping, CanRemoveMapping);
            AutoCollectDeviceReadCommand = new RelayCommand(OnAutoCollectDeviceRead);
            AutoCollectImageCaptureCommand = new RelayCommand(OnAutoCollectImageCapture);
            AutoMatchVariablesCommand = new RelayCommand(OnAutoMatchVariables);
            SelectNodeOutputCommand = new RelayCommand<VirtualCodeMappingData?>(OnSelectNodeOutput);
            SelectVariableCommand = new RelayCommand<VirtualCodeMappingData?>(OnSelectVariable);
            ClearVariableCommand = new RelayCommand<VirtualCodeMappingData?>(OnClearVariable);
            ClearNodeOutputCommand = new RelayCommand<VirtualCodeMappingData?>(OnClearNodeOutput);
        }

        /// <summary>
        /// 使用现有视图模型创建快照
        /// </summary>
        /// <param name="vm"> 源视图模型 </param>
        public WinVirtualCodeSetNodeVM(WinVirtualCodeSetNodeVM vm) : this()
        {
            if (vm == null)
            {
                return;
            }

            ToolName = vm.ToolName;
            Label = vm.Label;
            NodeName = vm.NodeName;

            Mappings = new ObservableCollection<VirtualCodeMappingData>(
                vm.Mappings.Select((r, index) => new VirtualCodeMappingData
                {
                    ItemLabel = $"{index + 1}",
                    NodeOutputId = r.NodeOutputId,
                    NodeOutputName = !string.IsNullOrEmpty(r.NodeOutputId) ? LogElementNodeHelper.ResolveVariableDisplayName(r.NodeOutputId) : string.Empty,
                    VariableType = r.VariableType,
                    VariableId = r.VariableId,
                    VariableName = !string.IsNullOrEmpty(r.VariableId) ? LogElementNodeHelper.ResolveVariableDisplayName(r.VariableId) : string.Empty,
                }));

            Order = vm.Order;
            IsShows = vm.IsShows;

            SubscribeMappings(Mappings);
            UpdateItemLabels();
        }

        /// <summary>
        /// 绑定宿主并初始化数据
        /// </summary>
        /// <param name="nodeHost"> 宿主对象 </param>
        /// <param name="name"> 节点名称 </param>
        /// <param name="snapshot"> 当前配置快照 </param>
        public void AttachHost(IVirtualCodeSetNodeViewHost nodeHost, string name, WinVirtualCodeSetNodeVM? snapshot)
        {
            host = nodeHost;
            ToolName = name;
            NodeName = name;

            if (snapshot != null)
            {
                if (!string.IsNullOrEmpty(snapshot.ToolName))
                    ToolName = snapshot.ToolName;
                Label = snapshot.Label;
            }

            if (snapshot?.Mappings != null)
            {
                Mappings = new ObservableCollection<VirtualCodeMappingData>(
                    snapshot.Mappings.Select((r, index) => new VirtualCodeMappingData
                    {
                        ItemLabel = $"{index + 1}",
                        NodeOutputId = r.NodeOutputId,
                        NodeOutputName = !string.IsNullOrEmpty(r.NodeOutputId) ? LogElementNodeHelper.ResolveVariableDisplayName(r.NodeOutputId) : string.Empty,
                        VariableType = r.VariableType,
                        VariableId = r.VariableId,
                        VariableName = !string.IsNullOrEmpty(r.VariableId) ? LogElementNodeHelper.ResolveVariableDisplayName(r.VariableId) : string.Empty
                    }));
            }
            else
            {
                Mappings = new ObservableCollection<VirtualCodeMappingData>();
            }

            SubscribeMappings(Mappings);
            UpdateItemLabels();
        }

        /// <summary>
        /// 解除宿主绑定
        /// </summary>
        public void DetachHost()
        {
            host = null;
        }

        /// <summary>
        /// 取消所有映射项的属性变化订阅，避免VM无法被GC回收
        /// </summary>
        public void CleanupSubscriptions()
        {
            if (mappings != null)
            {
                foreach (var item in mappings)
                {
                    item.PropertyChanged -= OnMappingPropertyChanged;
                }
            }
        }

        /// <summary>
        /// 新增映射项
        /// </summary>
        private void OnAddMapping()
        {
            // 新增行时重置全选状态
            IsAllSelected = false;

            var item = new VirtualCodeMappingData();
            Mappings.Add(item);
            SubscribeMapping(item);
            SelectedMapping = item;
            UpdateItemLabels();
        }

        /// <summary>
        /// 删除所有选中的映射项（IsSelected=true）
        /// </summary>
        private void OnRemoveMapping()
        {
            // 删除所有 IsSelected=true 的行
            var toRemove = Mappings.Where(m => m.IsSelected).ToList();

            if (toRemove.Count == 0)
            {
                return;
            }

            foreach (var item in toRemove)
            {
                Mappings.Remove(item);
            }

            // 删除后重置全选状态
            IsAllSelected = false;

            if (Mappings.Count == 0)
            {
                SelectedMapping = null;
            }
            else
            {
                SelectedMapping = Mappings.Last();
            }

            UpdateItemLabels();
        }

        /// <summary>
        /// 是否允许删除映射（有选中的行时允许删除）
        /// </summary>
        /// <returns> 是否允许删除 </returns>
        private bool CanRemoveMapping()
        {
            return Mappings.Any(m => m.IsSelected);
        }

        /// <summary>
        /// 获取寄存器填充右列
        /// </summary>
        private void OnAutoCollectDeviceRead()
        {
            if (host == null)
            {
                return;
            }

            FillNodeOutputs(host.CollectDeviceReadOutputs());
        }

        /// <summary>
        /// 获取采图任务填充右列
        /// </summary>
        private void OnAutoCollectImageCapture()
        {
            if (host == null)
            {
                return;
            }

            FillNodeOutputs(host.CollectImageCaptureOutputs());
        }

        /// <summary>
        /// 获取虚拟码填充左列（优先填充空项，不够再新增）
        /// </summary>
        private void OnAutoMatchVariables()
        {
            if (host == null)
            {
                return;
            }

            var variables = host.AutoMatchGlobalVariables()?.ToList();
            if (variables == null || variables.Count == 0)
            {
                TipExtension.Error("未找到匹配的虚拟码全局变量");
                return;
            }

            // 过滤掉已存在的变量
            var existingVariableIds = new HashSet<string>(Mappings.Select(m => m.VariableId).Where(id => !string.IsNullOrWhiteSpace(id)));
            var newVariables = variables.Where(v => !existingVariableIds.Contains(v.Id)).ToList();
            if (newVariables.Count == 0)
            {
                return;
            }

            // 收集左列为空的行索引
            var emptyIndices = Mappings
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

                Mappings[idx].VariableId = newVariables[filledCount].Id;
                Mappings[idx].VariableName = $"全局变量.{newVariables[filledCount].Name}";
                Mappings[idx].VariableType = newVariables[filledCount].VariableType;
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
                Mappings.Add(newItem);
                SubscribeMapping(newItem);
                filledCount++;
            }

            if (Mappings.Count > 0)
            {
                SelectedMapping = Mappings[0];
            }

            UpdateItemLabels();
        }

        /// <summary>
        /// 填充节点输出到右列（优先填充空项，不够再新增）
        /// </summary>
        /// <param name="items"> 待填充的映射集合 </param>
        private void FillNodeOutputs(IEnumerable<VirtualCodeMappingData> items)
        {
            var itemList = items.Where(r => r != null && !string.IsNullOrWhiteSpace(r.NodeOutputId)).ToList();
            if (itemList.Count == 0)
            {
                TipExtension.Error("未找到可用的节点输出");
                return;
            }

            // 过滤掉已存在的节点输出
            var existingOutputIds = new HashSet<string>(Mappings.Select(m => m.NodeOutputId).Where(id => !string.IsNullOrWhiteSpace(id)));
            var newItems = itemList.Where(item => !existingOutputIds.Contains(item.NodeOutputId)).ToList();
            if (newItems.Count == 0)
            {
                return;
            }

            // 收集右列为空的行索引
            var emptyIndices = Mappings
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

                Mappings[idx].NodeOutputId = newItems[filledCount].NodeOutputId;
                Mappings[idx].NodeOutputName = newItems[filledCount].NodeOutputName;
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
                Mappings.Add(newItem);
                SubscribeMapping(newItem);
                filledCount++;
            }

            if (Mappings.Count > 0)
            {
                SelectedMapping = Mappings[0];
            }

            UpdateItemLabels();
        }

        /// <summary>
        /// 合并映射集合并更新界面状态
        /// </summary>
        /// <param name="items"> 待合并的映射集合 </param>
        private void MergeMappings(IEnumerable<VirtualCodeMappingData> items)
        {
            VirtualCodeMappingData? lastAdded = null;
            foreach (var item in items.Where(r => r != null))
            {
                if (string.IsNullOrWhiteSpace(item.NodeOutputId) || Mappings.Any(r => r.NodeOutputId == item.NodeOutputId))
                {
                    continue;
                }

                var newItem = new VirtualCodeMappingData
                {
                    NodeOutputName = item.NodeOutputName,
                    NodeOutputId = item.NodeOutputId,
                };

                Mappings.Add(newItem);
                SubscribeMapping(newItem);
                lastAdded = newItem;
            }

            if (lastAdded != null)
            {
                SelectedMapping = lastAdded;
                UpdateItemLabels();
            }
        }

        /// <summary>
        /// 选择节点输出变量（右列）
        /// </summary>
        /// <param name="item"> 当前映射项 </param>
        private void OnSelectNodeOutput(VirtualCodeMappingData? item)
        {
            try
            {
                if (item == null)
                {
                    return;
                }

                var inputIndex = Mappings.IndexOf(item);
                if (inputIndex < 0)
                {
                    return;
                }

                if (host != null && host.TrySelectNodeOutput(inputIndex, out var name, out var key))
                {
                    item.NodeOutputName = name;
                    item.NodeOutputId = key;
                }
                else
                {
                    item.NodeOutputName = string.Empty;
                    item.NodeOutputId = string.Empty;
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error(ex.Message);
            }
        }

        /// <summary>
        /// 选择目标变量（左列）
        /// </summary>
        /// <param name="item"> 当前映射项 </param>
        private void OnSelectVariable(VirtualCodeMappingData? item)
        {
            try
            {
                if (item == null)
                {
                    return;
                }

                if (host != null && host.TrySelectVariable(out var variableType, out var name, out var key))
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
                else
                {
                    item.VariableType = EnumVariableType.Text;
                    item.VariableName = string.Empty;
                    item.VariableId = string.Empty;
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error(ex.Message);
            }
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

        /// <summary>
        /// 清除目标变量引用
        /// </summary>
        /// <param name="item"> 当前映射项 </param>
        private void OnClearVariable(VirtualCodeMappingData? item)
        {
            if (item == null)
            {
                return;
            }

            item.VariableType = EnumVariableType.Text;
            item.VariableName = string.Empty;
            item.VariableId = string.Empty;
        }

        /// <summary>
        /// 清除节点输出引用
        /// </summary>
        /// <param name="item"> 当前映射项 </param>
        private void OnClearNodeOutput(VirtualCodeMappingData? item)
        {
            if (item == null)
            {
                return;
            }

            item.NodeOutputName = string.Empty;
            item.NodeOutputId = string.Empty;
        }

        /// <summary>
        /// 确认当前配置
        /// </summary>
        private void Confirm()
        {
            if (host == null)
            {
                return;
            }

            if (!TryCreateValidSnapshot(out var snapshot))
            {
                return;
            }

            host.SaveSnapshot(snapshot);

            CloseAction?.Invoke();
        }

        /// <summary>
        /// 测试当前配置
        /// </summary>
        private void Test()
        {
            if (host == null)
            {
                return;
            }

            if (!TryCreateValidSnapshot(out var snapshot))
            {
                return;
            }

            if (host.TestSnapshot(snapshot))
            {
                TipExtension.Success("执行成功");
            }
        }

        /// <summary>
        /// 验证并创建快照
        /// </summary>
        /// <param name="snapshot"> 输出快照 </param>
        /// <returns> 是否成功 </returns>
        private bool TryCreateValidSnapshot(out WinVirtualCodeSetNodeVM snapshot)
        {
            snapshot = CreateSnapshot();

            if (string.IsNullOrWhiteSpace(snapshot.NodeName))
            {
                TipExtension.Error("请输入工具名称");
                return false;
            }
            return true;
        }

        /// <summary>
        /// 创建当前界面的快照
        /// </summary>
        /// <returns> 视图模型快照 </returns>
        private WinVirtualCodeSetNodeVM CreateSnapshot()
        {
            return new WinVirtualCodeSetNodeVM(this);
        }

        /// <summary>
        /// 订阅映射集合中的属性变化
        /// </summary>
        /// <param name="items"> 映射集合 </param>
        private void SubscribeMappings(IEnumerable<VirtualCodeMappingData> items)
        {
            foreach (var item in items)
            {
                SubscribeMapping(item);
            }
        }

        /// <summary>
        /// 订阅单个映射项的属性变化
        /// </summary>
        /// <param name="item"> 映射项 </param>
        private void SubscribeMapping(VirtualCodeMappingData item)
        {
            item.PropertyChanged -= OnMappingPropertyChanged;
            item.PropertyChanged += OnMappingPropertyChanged;
        }

        /// <summary>
        /// 处理行点击事件（Ctrl切换选中，Shift范围选中）
        /// </summary>
        /// <param name="item"> 被点击的映射项 </param>
        /// <param name="ctrlPressed"> 是否按住Ctrl </param>
        /// <param name="shiftPressed"> 是否按住Shift </param>
        public void HandleRowClick(VirtualCodeMappingData? item, bool ctrlPressed, bool shiftPressed)
        {
            if (item == null)
            {
                return;
            }

            if (shiftPressed && SelectedMapping != null)
            {
                var startIndex = Mappings.IndexOf(SelectedMapping);
                var endIndex = Mappings.IndexOf(item);
                if (startIndex < 0 || endIndex < 0)
                {
                    return;
                }

                var min = Math.Min(startIndex, endIndex);
                var max = Math.Max(startIndex, endIndex);
                for (var i = min; i <= max; i++)
                {
                    Mappings[i].IsSelected = true;
                }
            }
            else if (ctrlPressed)
            {
                item.IsSelected = !item.IsSelected;
            }
            else
            {
                foreach (var m in Mappings)
                {
                    m.IsSelected = false;
                }
                item.IsSelected = true;
            }

            SelectedMapping = item;
            RemoveMappingCommand.NotifyCanExecuteChanged();
        }

        /// <summary>
        /// 按索引刷新映射标签
        /// </summary>
        private void UpdateItemLabels()
        {
            for (int i = 0; i < Mappings.Count; i++)
            {
                Mappings[i].ItemLabel = $"{i + 1}";
            }
        }

        /// <summary>
        /// 映射属性变化时刷新输入定义和全选状态
        /// </summary>
        /// <param name="sender"> 事件源 </param>
        /// <param name="e"> 属性变化参数 </param>
        private void OnMappingPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(VirtualCodeMappingData.IsSelected))
            {
                UpdateIsAllSelected();
                RemoveMappingCommand.NotifyCanExecuteChanged();
            }
        }

        /// <summary>
        /// 更新全选状态（根据所有行的选中状态）
        /// </summary>
        private void UpdateIsAllSelected()
        {
            var allSelected = Mappings.Count > 0 && Mappings.All(m => m.IsSelected);
            if (isAllSelected != allSelected)
            {
                isAllSelected = allSelected;
                OnPropertyChanged(nameof(IsAllSelected));
            }
        }
    }
}

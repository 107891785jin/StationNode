using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Samsun.SGamma.StationNode.ViewModels
{
    /// <summary>
    /// 虚拟码设置节点视图模型（仅承载数据和基础集合操作，事件由 View 处理）
    /// </summary>
    public class WinVirtualCodeSetNodeVM : DataModelParaBase
    {
        /// <summary>
        /// 关闭窗口动作
        /// </summary>
        public Action CloseAction { get; set; }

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

        private VirtualCodeMappingData selectedMapping;

        /// <summary>
        /// 当前选中的映射项
        /// </summary>
        public VirtualCodeMappingData SelectedMapping
        {
            get => selectedMapping;
            set => Set(ref selectedMapping, value);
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
            }
        }

        /// <summary>
        /// 构造函数
        /// </summary>
        public WinVirtualCodeSetNodeVM()
        {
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
        /// 从快照初始化数据
        /// </summary>
        /// <param name="name"> 节点名称 </param>
        /// <param name="snapshot"> 当前配置快照 </param>
        public void Initialize(string name, WinVirtualCodeSetNodeVM snapshot)
        {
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
        public void AddMapping()
        {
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
        public void RemoveSelectedMappings()
        {
            var toRemove = Mappings.Where(m => m.IsSelected).ToList();

            if (toRemove.Count == 0)
            {
                return;
            }

            foreach (var item in toRemove)
            {
                item.PropertyChanged -= OnMappingPropertyChanged;
                Mappings.Remove(item);
            }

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
        /// 是否存在选中的映射项
        /// </summary>
        public bool HasSelectedMappings()
        {
            return Mappings.Any(m => m.IsSelected);
        }

        /// <summary>
        /// 处理行点击事件（Ctrl切换选中，Shift范围选中）
        /// </summary>
        /// <param name="item"> 被点击的映射项 </param>
        /// <param name="ctrlPressed"> 是否按住Ctrl </param>
        /// <param name="shiftPressed"> 是否按住Shift </param>
        public void HandleRowClick(VirtualCodeMappingData item, bool ctrlPressed, bool shiftPressed)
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
        }

        /// <summary>
        /// 按索引刷新映射标签
        /// </summary>
        public void UpdateItemLabels()
        {
            for (int i = 0; i < Mappings.Count; i++)
            {
                Mappings[i].ItemLabel = $"{i + 1}";
            }
        }

        /// <summary>
        /// 订阅映射集合中的属性变化
        /// </summary>
        /// <param name="items"> 映射集合 </param>
        public void SubscribeMappings(IEnumerable<VirtualCodeMappingData> items)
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
        public void SubscribeMapping(VirtualCodeMappingData item)
        {
            item.PropertyChanged -= OnMappingPropertyChanged;
            item.PropertyChanged += OnMappingPropertyChanged;
        }

        /// <summary>
        /// 映射属性变化时刷新全选状态
        /// </summary>
        /// <param name="sender"> 事件源 </param>
        /// <param name="e"> 属性变化参数 </param>
        private void OnMappingPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(VirtualCodeMappingData.IsSelected))
            {
                UpdateIsAllSelected();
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

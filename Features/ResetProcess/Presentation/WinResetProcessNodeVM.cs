using CommunityToolkit.Mvvm.Input;
using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.StationNode.Features.ResetProcess.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.ResetProcess.Presentation
{
    /// <summary>
    /// 复位流程节点视图模型
    /// </summary>
    public class WinResetProcessNodeVM : DataModelParaBase
    {
        private string _ToolName;
        public string ToolName
        {
            get => _ToolName;
            set => Set(ref _ToolName, value);
        }

        private string _Label;
        public string Label
        {
            get => _Label;
            set => Set(ref _Label, value);
        }

        private string _WindowTitle;
        public string WindowTitle
        {
            get => _WindowTitle;
            set => Set(ref _WindowTitle, value);
        }

        /// <summary>
        /// 已勾选的流程名称列表（#分隔，用于保存/加载）
        /// </summary>
        private string _ProcessName;
        public string ProcessName
        {
            get => _ProcessName;
            set => Set(ref _ProcessName, value);
        }

        /// <summary>
        /// 流程任务勾选列表
        /// </summary>
        public ObservableCollection<ProcessCheckItem> ProcessItems { get; set; } = new ObservableCollection<ProcessCheckItem>();

        private bool _IsAllChecked;
        /// <summary>全选状态</summary>
        public bool IsAllChecked
        {
            get => _IsAllChecked;
            set
            {
                Set(ref _IsAllChecked, value);
                foreach (var item in ProcessItems)
                    item.IsChecked = value;
            }
        }

        /// <summary>全选/取消全选命令</summary>
        public IRelayCommand ToggleAllCommand { get; }

        public WinResetProcessNodeVM()
        {
            ToggleAllCommand = new RelayCommand(() =>
            {
                IsAllChecked = !IsAllChecked;
            });
        }

        public WinResetProcessNodeVM(WinResetProcessNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            Label = vm.Label;
            WindowTitle = vm.WindowTitle;
            ProcessName = vm.ProcessName;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }

        /// <summary>
        /// 将勾选列表序列化为#分隔的字符串（保存到 ProcessName）
        /// </summary>
        public void SyncProcessNameFromItems()
        {
            ProcessName = string.Join("#", ProcessItems.Where(i => i.IsChecked).Select(i => i.TaskName));
        }

        /// <summary>
        /// 加载所有流程任务到勾选列表，默认勾选当前工位的检测流程
        /// </summary>
        public void LoadProcessItems(string currentStation)
        {
            ProcessItems.Clear();

            try
            {
                IWorkflowDesigner workflowDesigner = SdkServices.WorkflowDesigner;
                if (workflowDesigner == null)
                    return;

                // 获取所有流程任务名和ID
                var taskNameAndIds = workflowDesigner.GetTaskNameAndIds();
                if (taskNameAndIds == null || taskNameAndIds.Count == 0)
                    return;

                // 解析已保存的勾选流程名列表
                var savedNames = new HashSet<string>();
                if (!string.IsNullOrWhiteSpace(ProcessName))
                {
                    foreach (var name in ProcessName.Split('#'))
                    {
                        var trimmed = name.Trim();
                        if (!string.IsNullOrWhiteSpace(trimmed))
                            savedNames.Add(trimmed);
                    }
                }

                bool isFirstLoad = string.IsNullOrWhiteSpace(ProcessName);

                foreach (var taskNameAndId in taskNameAndIds)
                {
                    string taskName = taskNameAndId.Item1;
                    string taskId = taskNameAndId.Item2;

                    if (string.IsNullOrWhiteSpace(taskName))
                        continue;

                    bool isChecked = false;

                    if (isFirstLoad && !string.IsNullOrEmpty(currentStation))
                    {
                        // 首次加载：默认勾选当前工位的检测流程
                        var stationSegments = LogElementNodeHelper.GetStationSegments(taskName);
                        bool belongsToCurrentStation = stationSegments.Any(s => NameNormalizer.AreEquivalent(s, currentStation));
                        bool isDetectionProcess = LogElementNodeHelper.IsDetectionProcess(taskName);
                        isChecked = belongsToCurrentStation && isDetectionProcess;
                    }
                    else
                    {
                        // 非首次加载：根据已保存的勾选列表恢复
                        isChecked = savedNames.Contains(taskName);
                    }

                    ProcessItems.Add(new ProcessCheckItem
                    {
                        TaskName = taskName,
                        TaskId = taskId,
                        IsChecked = isChecked
                    });
                }
                SyncProcessNameFromItems();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"复位流程节点加载流程列表失败: {ex.Message}");
            }
        }
    }
}

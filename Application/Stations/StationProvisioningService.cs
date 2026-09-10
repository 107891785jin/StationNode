using Samsun.SGamma.Common;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Models;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 工位参数编排服务的默认实现。
    /// 职责按三个 provisioner 内聚：变量补齐（Variable）、队列补齐（Queue）、流程复制/补全（WorkflowTemplate）。
    /// 迭代中暂以三个私有方法承载子职责，避免一次性大爆炸式拆分；后续可再拆为独立类。
    /// 返回强类型 StationProvisioningResult，UI 可据此精确判断是否需要刷新流程界面。
    /// </summary>
    public sealed class StationProvisioningService : IStationProvisioningService
    {
        /// <summary>识别项目中首个"全包含 开始/结束/检测"流程的工位作为模板</summary>
        public string FindFirstFullTemplateStation()
        {
            var workflowDesigner = SdkServices.WorkflowDesigner;
            if (workflowDesigner == null)
                return null;

            var taskNameAndIds = workflowDesigner.GetTaskNameAndIds();
            if (taskNameAndIds == null)
                return null;

            var stationTypes = new Dictionary<string, HashSet<ProcessType>>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var tni in taskNameAndIds)
            {
                if (string.IsNullOrWhiteSpace(tni.Item1))
                    continue;

                var segments = LogElementNodeHelper.GetStationSegments(tni.Item1);
                if (segments.Count == 0)
                    continue;

                string station = segments[0].Trim();
                if (string.IsNullOrWhiteSpace(station))
                    continue;

                var processType = LogElementNodeHelper.GetProcessTypeByContains(tni.Item1);
                if (processType == null)
                    continue;

                if (!stationTypes.TryGetValue(station, out var types))
                {
                    types = new HashSet<ProcessType>();
                    stationTypes[station] = types;
                }
                types.Add(processType.Value);
            }

            foreach (var kvp in stationTypes)
            {
                if (kvp.Value.Contains(ProcessType.Start) &&
                    kvp.Value.Contains(ProcessType.End) &&
                    kvp.Value.Contains(ProcessType.Detect))
                {
                    return kvp.Key;
                }
            }

            return null;
        }

        /// <summary>读取配置中保存的模板工位名；未配置返回 null</summary>
        public string ReadSavedTemplateStation()
        {
            try
            {
                var config = SdkServices.Config;
                if (config == null)
                    return null;

                var saved = config.ReadConfig("工位参数", "模板工位", "");
                return string.IsNullOrWhiteSpace(saved) ? null : saved.Trim();
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"读取模板工位配置失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>保存模板工位名到配置</summary>
        public void SaveTemplateStation(string templateStationName)
        {
            try
            {
                var config = SdkServices.Config;
                if (config == null)
                    return;

                config.WriteConfig("工位参数", "模板工位", templateStationName ?? string.Empty);
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"保存模板工位配置失败: {ex.Message}");
            }
        }

        /// <summary>获取已有流程的工位名列表</summary>
        public List<string> GetStationsWithProcesses()
        {
            var result = new List<string>();
            var workflowDesigner = SdkServices.WorkflowDesigner;
            if (workflowDesigner == null)
                return result;

            var taskNameAndIds = workflowDesigner.GetTaskNameAndIds();
            if (taskNameAndIds == null)
                return result;

            var seen = new HashSet<string>();
            foreach (var tni in taskNameAndIds)
            {
                var segments = LogElementNodeHelper.GetStationSegments(tni.Item1);
                if (segments.Count == 0)
                    continue;

                var stationName = segments[0].Trim();
                if (string.IsNullOrWhiteSpace(stationName) || seen.Contains(stationName))
                    continue;

                seen.Add(stationName);
                result.Add(stationName);
            }

            return result;
        }

        /// <summary>执行工位参数编排（变量补齐 + 队列补齐 + 流程复制/补全）</summary>
        public StationProvisioningResult Apply(IReadOnlyList<StationConfig> stations, string templateStationName = null)
        {
            var outputMessage = new StringBuilder();

            if (stations == null || stations.Count == 0)
            {
                return new StationProvisioningResult
                {
                    VariablesAdded = 0,
                    QueueGroupsAdded = 0,
                    ProcessesAdded = new List<string>(),
                    Message = "工位名称为空，未执行变量增删"
                };
            }

            int variablesAdded = ProvisionVariables(stations);
            int queueGroupsAdded = ProvisionQueues(stations);

            outputMessage.Append($"工位数={stations.Count}, 变量: 新增={variablesAdded}; ");

            // 队列补齐（获取队列管理器不存在时返回 -1 以提示跳过）
            if (queueGroupsAdded < 0)
            {
                outputMessage.Append("队列组: 未获取到队列管理器,跳过");
                queueGroupsAdded = 0;
            }
            else
            {
                outputMessage.Append($"队列组: 新增={queueGroupsAdded}");
            }

            // 流程自动补全（新增工位从模板工位复制）
            List<string> addedProcesses = new List<string>();
            var workflowDesigner = SdkServices.WorkflowDesigner;
            if (workflowDesigner != null)
            {
                if (string.IsNullOrWhiteSpace(templateStationName))
                    templateStationName = ReadSavedTemplateStation() ?? FindFirstFullTemplateStation();

                addedProcesses = ProvisionProcesses(workflowDesigner, stations, templateStationName);
                if (addedProcesses.Count > 0)
                {
                    outputMessage.Append($"; 新增流程: {addedProcesses.Count}个(模板工位:{templateStationName})");
                }
            }

            if (addedProcesses.Count > 0)
                outputMessage.Append("\n流程刷新，请切回流程界面。");

            return new StationProvisioningResult
            {
                VariablesAdded = variablesAdded,
                QueueGroupsAdded = queueGroupsAdded,
                ProcessesAdded = addedProcesses,
                Message = outputMessage.ToString()
            };
        }

        #region 子职责 Provisioner

        private int ProvisionVariables(IReadOnlyList<StationConfig> stations)
        {
            var globalVariableManager = SdkServices.GlobalVariableManager;
            if (globalVariableManager == null)
                return 0;

            var existing = globalVariableManager.GlobalVariableDefines?.ToList() ?? new List<VariableDefine>();
            var existingNameSet = new HashSet<string>();
            foreach (var vd in existing)
            {
                if (!string.IsNullOrWhiteSpace(vd?.Name))
                    existingNameSet.Add(vd.Name);
            }

            var expectedVariables = GenerateExpectedVariables(stations);

            int added = 0;
            var finalList = new List<VariableDefine>(existing);
            foreach (var ev in expectedVariables)
            {
                if (existingNameSet.Contains(ev.Name))
                    continue;

                finalList.Add(CreateVariableDefine(ev.Name, ev.StationIndex, ev.ProductCount, ev.AddressBase));
                existingNameSet.Add(ev.Name);
                added++;
            }

            globalVariableManager.SetGlobalVariables(finalList.ToArray());
            return added;
        }

        private int ProvisionQueues(System.Collections.Generic.IReadOnlyList<StationConfig> stations)
        {
            var dataQueueManager = SdkServices.DataQueueManager;
            if (dataQueueManager == null)
                return -1;

            DataQueueGroup[] dataQueueGroups = dataQueueManager.GetDataQueueGroups();
            var finalGroups = dataQueueGroups != null ? dataQueueGroups.ToList() : new List<DataQueueGroup>();
            var existingGroupNames = new HashSet<string>(
                finalGroups.Where(g => g != null && !string.IsNullOrWhiteSpace(g.Name)).Select(g => g.Name));

            int groupsAdded = 0;
            foreach (var station in stations)
            {
                var groupName = $"[{station.Name}]汇总队列";
                if (existingGroupNames.Contains(groupName))
                    continue;

                var columns = new List<DataQueueColumn>();
                for (int i = 0; i < station.DetectionCount; i++)
                    columns.Add(new DataQueueColumn { Name = $"检测{i + 1}", MaxLength = 10, VariableType = EnumVariableType.Text });
                var group = new DataQueueGroup(columns) { Name = groupName };
                finalGroups.Add(group);
                existingGroupNames.Add(groupName);
                groupsAdded++;
            }

            dataQueueManager.SetDataQueueGroups(finalGroups.ToArray());
            return groupsAdded;
        }

        private List<string> ProvisionProcesses(IWorkflowDesigner workflowDesigner, IReadOnlyList<StationConfig> stations, string templateStationName)
        {
            var addedProcesses = new List<string>();
            var taskNameAndIds = workflowDesigner.GetTaskNameAndIds();
            if (taskNameAndIds == null || (taskNameAndIds.Count == 0 && false))
                return addedProcesses;

            var existingTasks = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var tni in taskNameAndIds)
            {
                if (!string.IsNullOrWhiteSpace(tni.Item1))
                    existingTasks[tni.Item1.Trim()] = tni.Item2;
            }

            if (existingTasks.Count == 0)
                return addedProcesses;

            string detectionKeyword = "检测".ToLanguage();

            // 模板工位：优先使用指定工位；为空时自动搜索首个有流程任务的工位
            var templateStationTasks = new Dictionary<string, string>();
            if (!string.IsNullOrWhiteSpace(templateStationName))
            {
                foreach (var kvp in existingTasks)
                {
                    var segments = LogElementNodeHelper.GetStationSegments(kvp.Key);
                    if (segments.Count > 0 && segments[0].Trim() == templateStationName.Trim())
                        templateStationTasks[kvp.Key] = kvp.Value;
                }
            }
            else
            {
                foreach (var kvp in existingTasks)
                {
                    var segments = LogElementNodeHelper.GetStationSegments(kvp.Key);
                    if (segments.Count == 0)
                        continue;

                    string stationName = segments[0].Trim();
                    if (templateStationName == null)
                        templateStationName = stationName;

                    if (stationName == templateStationName)
                        templateStationTasks[kvp.Key] = kvp.Value;
                }
            }

            if (templateStationTasks.Count == 0)
                return addedProcesses;

            var projectTree = workflowDesigner.GetProjectTree();

            foreach (var station in stations)
            {
                bool hasAnyTask = existingTasks.Keys.Any(name =>
                    LogElementNodeHelper.GetStationSegments(name).Any(s => s.Trim() == station.Name.Trim()));

                // 新增工位：从模板工位复制开始/结束/检测流程
                if (!hasAnyTask && templateStationName != null && templateStationName != station.Name)
                {
                    foreach (var kvp in templateStationTasks)
                    {
                        string templateTaskName = kvp.Key;
                        string templateTaskId = kvp.Value;

                        var processType = LogElementNodeHelper.GetProcessTypeByContains(templateTaskName);

                        if (processType == ProcessType.Detect)
                        {
                            var match = DetectionNumPattern.Match(templateTaskName);
                            if (!match.Success)
                                continue;
                            int templateNum = int.Parse(match.Groups[1].Value);
                            if (templateNum != 1)
                                continue;

                            var templateNode = workflowDesigner.GetElementNode(templateTaskId);
                            var templateTree = workflowDesigner.GetTaskTree(templateNode);
                            if (templateTree == null)
                                continue;

                            for (int i = 1; i <= station.DetectionCount; i++)
                            {
                                var copyTree = workflowDesigner.CopyTree(templateTree, true);
                                copyTree.Data.Name = templateTaskName
                                    .Replace($"[{templateStationName}]", $"[{station.Name}]")
                                    .Replace($"{detectionKeyword}{templateNum}", $"{detectionKeyword}{i}");
                                projectTree.AddNode(copyTree);
                                addedProcesses.Add(copyTree.Data.Name);
                            }
                        }
                        else if (processType == ProcessType.Start || processType == ProcessType.End)
                        {
                            var templateNode = workflowDesigner.GetElementNode(templateTaskId);
                            var templateTree = workflowDesigner.GetTaskTree(templateNode);
                            if (templateTree == null)
                                continue;

                            var copyTree = workflowDesigner.CopyTree(templateTree, true);
                            copyTree.Data.Name = templateTaskName.Replace($"[{templateStationName}]", $"[{station.Name}]");
                            projectTree.AddNode(copyTree);
                            addedProcesses.Add(copyTree.Data.Name);
                        }
                    }
                    continue;
                }

                // 已有工位：检测流程补全
                var existingDetectionNumbers = new HashSet<int>();
                string detectTemplateTaskId = null;
                string detectTemplateName = null;

                foreach (var kvp in existingTasks)
                {
                    string taskName = kvp.Key;
                    var stationSegments = LogElementNodeHelper.GetStationSegments(taskName);
                    if (!stationSegments.Any(s => s.Trim() == station.Name.Trim()))
                        continue;

                    var processType = LogElementNodeHelper.GetProcessTypeByContains(taskName);

                    if (processType == ProcessType.Detect)
                    {
                        var match = DetectionNumPattern.Match(taskName);
                        if (match.Success)
                        {
                            int num = int.Parse(match.Groups[1].Value);
                            existingDetectionNumbers.Add(num);

                            if (num == 1)
                            {
                                detectTemplateTaskId = kvp.Value;
                                detectTemplateName = kvp.Key;
                            }
                        }
                    }
                }

                for (int i = 1; i <= station.DetectionCount; i++)
                {
                    if (existingDetectionNumbers.Contains(i))
                        continue;

                    if (detectTemplateTaskId == null)
                        continue;

                    var templateNode = workflowDesigner.GetElementNode(detectTemplateTaskId);
                    var templateTree = workflowDesigner.GetTaskTree(templateNode);
                    if (templateTree == null)
                        continue;

                    var copyTree = workflowDesigner.CopyTree(templateTree, true);
                    copyTree.Data.Name = detectTemplateName.Replace($"{detectionKeyword}1", $"{detectionKeyword}{i}");
                    projectTree.AddNode(copyTree);

                    existingDetectionNumbers.Add(i);
                    addedProcesses.Add(copyTree.Data.Name);
                }
            }

            return addedProcesses;
        }

        #endregion

        #region 变量名生成

        private struct ExpectedVariable
        {
            public string Name;
            public int StationIndex;
            public int ProductCount;
            public int AddressBase;
        }

        private static List<ExpectedVariable> GenerateExpectedVariables(IReadOnlyList<StationConfig> stations)
        {
            var list = new List<ExpectedVariable>();

            for (int i = 0; i <= 5; i++)
                list.Add(new ExpectedVariable { Name = $"常量{i}", StationIndex = -1, ProductCount = 0, AddressBase = 0 });

            int addressBase = 0;
            for (int s = 0; s < stations.Count; s++)
            {
                var station = stations[s];
                int productCount = station.ProductCount;
                list.Add(new ExpectedVariable { Name = $"[{station.Name}]开始信号地址", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                list.Add(new ExpectedVariable { Name = $"[{station.Name}]结束信号地址", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                list.Add(new ExpectedVariable { Name = $"[{station.Name}]完成信号地址", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                for (int i = 1; i <= productCount; i++)
                    list.Add(new ExpectedVariable { Name = $"[{station.Name}]分档信号地址{i}", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                for (int i = 1; i <= productCount; i++)
                    list.Add(new ExpectedVariable { Name = $"[{station.Name}]虚拟码{i}", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });
                list.Add(new ExpectedVariable { Name = $"[{station.Name}]流程状态", StationIndex = s, ProductCount = productCount, AddressBase = addressBase });

                addressBase += 3 + productCount;
            }

            return list;
        }

        private static readonly Regex ConstantVariablePattern = new(@"^常量(\d+)$", RegexOptions.Compiled);
        private static readonly Regex VirtualCodeVariablePattern = new(@"\]虚拟码(\d+)$", RegexOptions.Compiled);
        private static readonly Regex GradeAddressVariablePattern = new(@"\]分档信号地址(\d+)$", RegexOptions.Compiled);
        private static readonly Regex DetectionNumPattern = new(@"检测(\d+)", RegexOptions.Compiled);

        private static VariableDefine CreateVariableDefine(string name, int stationIndex, int productCount, int addressBase)
        {
            VariableDefine vd;

            var constMatch = ConstantVariablePattern.Match(name);
            if (constMatch.Success)
            {
                int n = int.Parse(constMatch.Groups[1].Value);
                vd = new VariableDefine(name, EnumVariableType.Number);
                vd.DefaultValue = new SwNumberVariableValue(n);
                vd.IsPersistence = true;
                return vd;
            }

            var virtualCodeMatch = VirtualCodeVariablePattern.Match(name);
            if (virtualCodeMatch.Success)
            {
                int n = int.Parse(virtualCodeMatch.Groups[1].Value);
                vd = new VariableDefine(name, EnumVariableType.Text);
                vd.DefaultValue = new SwTextVariableValue($"-{n}");
                vd.IsPersistence = true;
                return vd;
            }

            int localIndex = -1;

            if (name.EndsWith("开始信号地址"))
                localIndex = 0;
            else if (name.EndsWith("结束信号地址"))
                localIndex = 1;
            else if (name.EndsWith("完成信号地址"))
                localIndex = 2;
            else
            {
                var gradeMatch = GradeAddressVariablePattern.Match(name);
                if (gradeMatch.Success)
                    localIndex = 2 + int.Parse(gradeMatch.Groups[1].Value);
            }

            if (localIndex >= 0 && stationIndex >= 0)
            {
                int globalIndex = addressBase + localIndex;
                int address = 1000 + 2 * globalIndex;
                vd = new VariableDefine(name, EnumVariableType.Text);
                vd.DefaultValue = new SwTextVariableValue($"{address}");
                vd.IsPersistence = true;
                return vd;
            }

            if (name.EndsWith("状态"))
            {
                vd = new VariableDefine(name, EnumVariableType.Number);
                vd.DefaultValue = new SwNumberVariableValue(0);
                vd.IsPersistence = true;
                return vd;
            }

            vd = new VariableDefine(name, EnumVariableType.Text);
            vd.DefaultValue = new SwTextVariableValue(string.Empty);
            vd.IsPersistence = true;
            return vd;
        }

        #endregion
    }
}
using Samsun.SGamma.Common;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 工位配置（去重后），携带该工位独立的产品数与检测数
    /// </summary>
    public struct StationConfig
    {
        public string Name;
        public int ProductCount;
        public int DetectionCount;
    }

    /// <summary>
    /// 工位参数服务：负责根据工位配置增删全局变量、队列组，以及流程自动补全
    /// 从 StationParameterNodeStatement 提取，供参数设置窗体直接调用
    /// </summary>
    public static class StationParameterService
    {
        /// <summary>
        /// 执行工位参数更新（新增逻辑）：不删除已有工位的全局变量与队列组，
        /// 仅对新增工位添加变量/队列，已有工位做参数补全与调整。
        /// </summary>
        /// <param name="stations">去重后的工位配置列表</param>
        /// <param name="templateStationName">新增工位复制流程的模板工位名；为空时自动搜索首个有流程的工位</param>
        /// <returns>执行结果描述</returns>
        public static (bool HasChanges, string Message) ApplyStationParameters(List<StationConfig> stations, string templateStationName = null)
        {
            if (stations == null || stations.Count == 0)
                return (false, "工位名称为空，未执行变量增删");

            var globalVariableManager = SdkServices.GlobalVariableManager;
            if (globalVariableManager == null)
                return (false, "无法获取全局变量管理器");

            var outputMessage = new StringBuilder();
            var existing = globalVariableManager.GlobalVariableDefines?.ToList() ?? new List<VariableDefine>();
            var existingNameSet = new HashSet<string>();
            foreach (var vd in existing)
            {
                if (!string.IsNullOrWhiteSpace(vd?.Name))
                    existingNameSet.Add(vd.Name);
            }

            var expectedVariables = GenerateExpectedVariables(stations);

            // 新增逻辑：保留全部已有变量（不做删除），仅为新增工位/新增参数补齐缺失变量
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

            int groupsAdded = 0;
            string queuePart;
            var dataQueueManager = SdkServices.DataQueueManager;
            if (dataQueueManager == null)
            {
                queuePart = "队列组: 未获取到队列管理器,跳过";
            }
            else
            {
                DataQueueGroup[] dataQueueGroups = dataQueueManager.GetDataQueueGroups();
                var finalGroups = dataQueueGroups != null ? dataQueueGroups.ToList() : new List<DataQueueGroup>();
                var existingGroupNames = new HashSet<string>(
                    finalGroups.Where(g => g != null && !string.IsNullOrWhiteSpace(g.Name)).Select(g => g.Name));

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
                queuePart = $"队列组: 新增={groupsAdded}";
            }

            outputMessage.Append($"工位数={stations.Count}, 变量: 新增={added}; {queuePart}");

            // 流程自动补全（新增工位从模板工位复制）
            List<string> addedProcesses = new List<string>();
            var workflowDesigner = SdkServices.WorkflowDesigner;
            if (workflowDesigner != null)
            {
                // 未指定模板工位时：优先读配置"模板工位"，否则自动识别项目中首个"全包含 开始/结束/检测"的工位作为模板
                if (string.IsNullOrWhiteSpace(templateStationName))
                    templateStationName = ReadSavedTemplateStation()
                                       ?? FindFirstFullTemplateStation();

                addedProcesses = AutoCompleteProcesses(workflowDesigner, stations, templateStationName);
                if (addedProcesses.Count > 0)
                {
                    outputMessage.Append($"; 新增流程: {addedProcesses.Count}个(模板工位:{templateStationName})");
                }
            }


            // 仅在确有变更时启动一次流程刷新，避免无变化（仅保存）时也触发运行副作用
            bool hasChanges = addedProcesses.Count > 0;

            if (hasChanges)
            {
                outputMessage.Append("\n流程刷新，请切回流程界面。");
            }

            return (hasChanges, outputMessage.ToString());
        }

        /// <summary>
        /// 识别项目中首个"全包含 开始/结束/检测"三种流程的工位作为模板。
        /// 遍历所有任务，按工位归类；某工位同时具备 Start、End、Detect 即视为完整模板，返回第一个。
        /// 找不到则返回 null（此时无模板工位，复制流程将跳过）。
        /// </summary>
        public static string FindFirstFullTemplateStation()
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

                // 同一工位可能以不同语言写法出现（工位1 / Station1），归并到首个已记录的写法
                station = NameNormalizer.FindEquivalent(station, stationTypes.Keys) ?? station;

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

        /// <summary>
        /// 读取配置中保存的模板工位名（工位参数/模板工位）；未配置返回 null
        /// </summary>
        public static string ReadSavedTemplateStation()
        {
            try
            {
                var config = SdkServices.Config;
                if (config == null)
                    return null;

                var saved = config.ReadConfig("工位参数", "模板工位", "");
                return string.IsNullOrWhiteSpace(saved) ? null : saved.Trim();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"读取模板工位配置失败: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 保存模板工位名到配置（工位参数/模板工位）
        /// </summary>
        public static void SaveTemplateStation(string templateStationName)
        {
            try
            {
                var config = SdkServices.Config;
                if (config == null)
                    return;

                config.WriteConfig("工位参数", "模板工位", templateStationName ?? string.Empty);
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"保存模板工位配置失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 获取已有流程的工位名列表（用于弹窗选择复制模板）
        /// </summary>
        public static List<string> GetStationsWithProcesses()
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

                // 等价写法（工位1 / Station1）只保留一次，避免模板下拉重复
                var duplicated = result.Any(exists => NameNormalizer.AreEquivalent(exists, stationName));
                if (duplicated)
                    continue;

                seen.Add(stationName);
                result.Add(stationName);
            }

            return result;
        }

        /// <summary>
        /// 流程自动补全：新增工位复制流程 + 已有工位检测流程补全
        /// </summary>
        /// <param name="templateStationName">新增工位复制流程的模板工位名；为空时自动搜索首个有流程的工位</param>
        private static List<string> AutoCompleteProcesses(IWorkflowDesigner workflowDesigner, List<StationConfig> stations, string templateStationName = null)
        {
            var addedProcesses = new List<string>();
            var taskNameAndIds = workflowDesigner.GetTaskNameAndIds();
            if (taskNameAndIds == null || taskNameAndIds.Count == 0)
                return addedProcesses;

            var existingTasks = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var tni in taskNameAndIds)
            {
                if (!string.IsNullOrWhiteSpace(tni.Item1))
                    existingTasks[tni.Item1.Trim()] = tni.Item2;
            }

            // 模板工位：优先使用弹窗指定的工位；为空时自动搜索首个有流程任务的工位
            // 工位名一律按名称等价比较，兼容设计态语言与当前界面语言不一致的情况
            var templateStationTasks = new Dictionary<string, string>();
            if (!string.IsNullOrWhiteSpace(templateStationName))
            {
                foreach (var kvp in existingTasks)
                {
                    var segments = LogElementNodeHelper.GetStationSegments(kvp.Key);
                    if (segments.Count > 0 && NameNormalizer.AreEquivalent(segments[0], templateStationName))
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

                    if (NameNormalizer.AreEquivalent(stationName, templateStationName))
                        templateStationTasks[kvp.Key] = kvp.Value;
                }
            }

            if (templateStationTasks.Count == 0)
                return addedProcesses;

            var projectTree = workflowDesigner.GetProjectTree();

            foreach (var station in stations)
            {
                bool hasAnyTask = existingTasks.Keys.Any(name =>
                    LogElementNodeHelper.GetStationSegments(name).Any(s => NameNormalizer.AreEquivalent(s, station.Name)));

                // 新增工位：从模板工位复制开始/结束/检测流程
                if (!hasAnyTask && templateStationName != null && !NameNormalizer.AreEquivalent(templateStationName, station.Name))
                {
                    foreach (var kvp in templateStationTasks)
                    {
                        string templateTaskName = kvp.Key;
                        string templateTaskId = kvp.Value;

                        var processType = LogElementNodeHelper.GetProcessTypeByContains(templateTaskName);

                        if (processType == ProcessType.Detect)
                        {
                            // 检测编号对全部语言写法成立（检测1 / Detection1）
                            if (!NameNormalizer.TryGetDetectionNumber(templateTaskName, out int templateNum) || templateNum != 1)
                                continue;

                            var templateNode = workflowDesigner.GetElementNode(templateTaskId);
                            var templateTree = workflowDesigner.GetTaskTree(templateNode);
                            if (templateTree == null)
                                continue;

                            for (int i = 1; i <= station.DetectionCount; i++)
                            {
                                // remap=true：复制时由 SDK 重新映射内部节点/变量 ID，避免与模板流程冲突引发“变量映射异常”
                                var copyTree = workflowDesigner.CopyTree(templateTree, true);
                                // 只替换工位段与检测编号，保留模板流程原有的语言写法与其余内容
                                string copiedName = NameNormalizer.ReplaceStationSegment(templateTaskName, station.Name);
                                copyTree.Data.Name = NameNormalizer.ReplaceDetectionNumber(copiedName, i);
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
                            copyTree.Data.Name = NameNormalizer.ReplaceStationSegment(templateTaskName, station.Name);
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
                    if (!stationSegments.Any(s => NameNormalizer.AreEquivalent(s, station.Name)))
                        continue;

                    var processType = LogElementNodeHelper.GetProcessTypeByContains(taskName);

                    if (processType == ProcessType.Detect)
                    {
                        if (NameNormalizer.TryGetDetectionNumber(taskName, out int num))
                        {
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
                    // 保留检测流程原有语言写法，仅替换编号
                    copyTree.Data.Name = NameNormalizer.ReplaceDetectionNumber(detectTemplateName, i);
                    projectTree.AddNode(copyTree);

                    existingDetectionNumbers.Add(i);
                    addedProcesses.Add(copyTree.Data.Name);
                }
            }

            return addedProcesses;
        }

        #region 变量名生成

        private struct ExpectedVariable
        {
            public string Name;
            public int StationIndex;
            public int ProductCount;
            public int AddressBase;
        }

        private static List<ExpectedVariable> GenerateExpectedVariables(List<StationConfig> stations)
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

        /// <summary>
        /// 受管工位变量命名模式：仅匹配本服务自动维护的变量（开始/结束/完成信号地址、流程状态、分档信号地址、虚拟码）
        /// 避免误删用户手工创建但名称也以 [ 开头的变量
        /// </summary>
        private static readonly Regex ManagedStationVariablePattern = new(
            @"^\[[^\]]+\](?:(?:开始信号地址|结束信号地址|完成信号地址|流程状态)|(?:分档信号地址|虚拟码)\d+)$",
            RegexOptions.Compiled);

        /// <summary>
        /// 受管工位队列组命名模式：仅匹配本服务自动维护的汇总队列/图像队列
        /// </summary>
        private static readonly Regex ManagedStationGroupPattern = new(
            @"^\[[^\]]+\](?:汇总队列|图像队列)$",
            RegexOptions.Compiled);

        /// <summary>
        /// 校验受管队列组结构：中括内为工位名，其后为汇总队列/图像队列
        /// </summary>
        private static readonly Regex ValidStationGroupPattern = new(
            @"^\[(.+)\](汇总队列|图像队列)$",
            RegexOptions.Compiled);

        /// <summary>
        /// 常量变量：常量{数字}
        /// </summary>
        private static readonly Regex ConstantVariablePattern = new(
            @"^常量(\d+)$",
            RegexOptions.Compiled);

        /// <summary>
        /// 虚拟码变量：]虚拟码{数字}
        /// </summary>
        private static readonly Regex VirtualCodeVariablePattern = new(
            @"\]虚拟码(\d+)$",
            RegexOptions.Compiled);

        /// <summary>
        /// 分档信号地址变量：]分档信号地址{数字}
        /// </summary>
        private static readonly Regex GradeAddressVariablePattern = new(
            @"\]分档信号地址(\d+)$",
            RegexOptions.Compiled);

        private static bool IsStationVariable(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;
            return ManagedStationVariablePattern.IsMatch(name);
        }

        private static bool IsStationGroupName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;
            return ManagedStationGroupPattern.IsMatch(name);
        }

        private static bool IsValidStationGroup(DataQueueGroup group, List<StationConfig> stations)
        {
            if (group == null || string.IsNullOrWhiteSpace(group.Name))
                return false;

            var match = ValidStationGroupPattern.Match(group.Name);
            if (!match.Success)
                return false;

            var stationName = match.Groups[1].Value;
            var queueType = match.Groups[2].Value;

            var stationConfig = stations.FirstOrDefault(s => NameNormalizer.AreEquivalent(s.Name, stationName));
            if (string.IsNullOrWhiteSpace(stationConfig.Name))
                return false;

            int detectionCount = stationConfig.DetectionCount;
            var columns = group.Data;
            if (columns == null || columns.Count != detectionCount)
                return false;

            var expectedType = queueType == "图像队列" ? EnumVariableType.Image : EnumVariableType.Text;

            for (int i = 0; i < detectionCount; i++)
            {
                var col = columns[i];
                if (col == null)
                    return false;
                if (col.Name != $"检测{i + 1}")
                    return false;
                if (col.VariableType != expectedType)
                    return false;
            }

            return true;
        }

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

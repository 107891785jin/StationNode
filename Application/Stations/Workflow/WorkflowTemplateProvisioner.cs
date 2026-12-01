using Samsun.SGamma.Common;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Application.Stations.Workflow
{
    /// <summary>
    /// 工位流程模板服务：识别模板工位、复制/补全 开始/结束/检测 流程、查询已有流程的工位列表。
    /// </summary>
    internal interface IWorkflowTemplateProvisioner
    {
        /// <summary>识别项目中首个"全包含 开始/结束/检测"流程的工位作为模板；找不到返回 null</summary>
        string FindFirstFullTemplateStation();

        /// <summary>获取已有流程的工位名列表</summary>
        List<string> GetStationsWithProcesses();

        /// <summary>按模板工位为新增/缺检测流程的工位复制流程，返回新增的流程任务名列表</summary>
        List<string> Apply(IWorkflowDesigner workflowDesigner, IReadOnlyList<StationConfig> stations, string templateStationName);
    }

    /// <summary>
    /// 流程复制/补全默认实现：由 <see cref="StationProvisioningService"/> 编排持有。
    /// </summary>
    internal sealed class WorkflowTemplateProvisioner : IWorkflowTemplateProvisioner
    {
        /// <summary>检测编号解析正则的超时时间，避免异常任务名造成正则回溯卡死</summary>
        private static readonly TimeSpan DetectionRegexTimeout = TimeSpan.FromMilliseconds(200);

        /// <inheritdoc/>
        public string FindFirstFullTemplateStation()
        {
            var workflowDesigner = SdkServices.WorkflowDesigner;
            if (workflowDesigner == null)
                return null;

            var taskNameAndIds = workflowDesigner.GetTaskNameAndIds();
            if (taskNameAndIds == null)
                return null;

            var stationTypes = new Dictionary<string, HashSet<ProcessType>>(StringComparer.OrdinalIgnoreCase);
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

        /// <inheritdoc/>
        public List<string> GetStationsWithProcesses()
        {
            var result = new List<string>();
            var workflowDesigner = SdkServices.WorkflowDesigner;
            if (workflowDesigner == null)
                return result;

            var taskNameAndIds = workflowDesigner.GetTaskNameAndIds();
            if (taskNameAndIds == null)
                return result;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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

        /// <inheritdoc/>
        public List<string> Apply(IWorkflowDesigner workflowDesigner, IReadOnlyList<StationConfig> stations, string templateStationName)
        {
            var addedProcesses = new List<string>();
            var taskNameAndIds = workflowDesigner.GetTaskNameAndIds();
            if (taskNameAndIds == null || taskNameAndIds.Count == 0)
                return addedProcesses;

            var existingTasks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var tni in taskNameAndIds)
            {
                if (!string.IsNullOrWhiteSpace(tni.Item1))
                    existingTasks[tni.Item1.Trim()] = tni.Item2;
            }

            if (existingTasks.Count == 0)
                return addedProcesses;

            // 模板工位：优先使用指定工位；为空时自动搜索首个有流程任务的工位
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
                if (!hasAnyTask && templateStationName != null && templateStationName != station.Name)
                {
                    foreach (var kvp in templateStationTasks)
                    {
                        string templateTaskName = kvp.Key;
                        string templateTaskId = kvp.Value;

                        var processType = LogElementNodeHelper.GetProcessTypeByContains(templateTaskName);

                        if (processType == ProcessType.Detect)
                        {
                            int templateNum = GetDetectionNumber(templateTaskName);
                            if (templateNum != 1)
                                continue;

                            var templateNode = workflowDesigner.GetElementNode(templateTaskId);
                            var templateTree = workflowDesigner.GetTaskTree(templateNode);
                            if (templateTree == null)
                                continue;

                            for (int i = 1; i <= station.DetectionCount; i++)
                            {
                                var copyTree = workflowDesigner.CopyTree(templateTree, true);
                                // 只替换工位段与检测编号，保留模板原有的关键字写法（检测/Inspection/...），避免跨语言时改名失败
                                copyTree.Data.Name = ReplaceDetectionNumber(
                                    ReplaceStationSegment(templateTaskName, station.Name), templateNum, i);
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
                            copyTree.Data.Name = ReplaceStationSegment(templateTaskName, station.Name);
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
                        int num = GetDetectionNumber(taskName);
                        if (num > 0)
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
                    copyTree.Data.Name = ReplaceDetectionNumber(detectTemplateName, 1, i);
                    projectTree.AddNode(copyTree);

                    existingDetectionNumbers.Add(i);
                    addedProcesses.Add(copyTree.Data.Name);
                }
            }

            return addedProcesses;
        }

        /// <summary>
        /// 提取检测流程的检测编号（1、2…），无法识别返回 0。
        /// 兼容「[工位1]检测1」「[工位1]&lt;检测1&gt;」「[Station1]&lt;Inspection2&gt;」等多语言写法。
        /// </summary>
        private static int GetDetectionNumber(string taskName)
        {
            if (string.IsNullOrWhiteSpace(taskName))
                return 0;

            foreach (var variant in FlowNameMatcher.GetKeywordVariants(FlowNameMatcher.DETECTION))
            {
                if (string.IsNullOrWhiteSpace(variant))
                    continue;

                try
                {
                    var match = Regex.Match(taskName, Regex.Escape(variant.Trim()) + @"(\d+)",
                        RegexOptions.IgnoreCase, DetectionRegexTimeout);

                    if (match.Success && int.TryParse(match.Groups[1].Value, out int number) && number > 0)
                        return number;
                }
                catch (RegexMatchTimeoutException ex)
                {
                    LogHelper.Debug($"检测编号解析超时: {taskName}, {ex.Message}");
                }
            }

            return 0;
        }

        /// <summary>
        /// 把任务名中的工位段替换为指定工位名。
        /// 按任务名中实际的工位段文本定位（不依赖模板工位名与段文本完全一致），保留其余段落不变。
        /// </summary>
        private static string ReplaceStationSegment(string taskName, string stationName)
        {
            if (string.IsNullOrWhiteSpace(taskName) || string.IsNullOrWhiteSpace(stationName))
                return taskName;

            string currentSegment = LogElementNodeHelper.GetStationSegments(taskName).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(currentSegment))
                return taskName;

            return taskName.Replace($"[{currentSegment}]", $"[{stationName.Trim()}]", StringComparison.Ordinal);
        }

        /// <summary>
        /// 把检测流程名中的检测编号从 sourceNumber 改为 targetNumber，保留原有的关键字写法。
        /// 例：「[工位1]&lt;Inspection1&gt;」→「[工位1]&lt;Inspection2&gt;」。
        /// </summary>
        private static string ReplaceDetectionNumber(string taskName, int sourceNumber, int targetNumber)
        {
            if (string.IsNullOrWhiteSpace(taskName) || sourceNumber <= 0)
                return taskName;

            foreach (var variant in FlowNameMatcher.GetKeywordVariants(FlowNameMatcher.DETECTION))
            {
                if (string.IsNullOrWhiteSpace(variant))
                    continue;

                string keyword = variant.Trim();
                string source = $"{keyword}{sourceNumber}";
                int index = taskName.LastIndexOf(source, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    continue;

                return taskName.Substring(0, index)
                       + keyword + targetNumber
                       + taskName.Substring(index + source.Length);
            }

            return taskName;
        }
    }
}
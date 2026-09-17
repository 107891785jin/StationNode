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
        private static readonly Regex DetectionNumPattern = new(@"检测(\d+)", RegexOptions.Compiled);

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
    }
}
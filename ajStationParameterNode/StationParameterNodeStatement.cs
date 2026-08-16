using Samsun.SGamma.Common;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.StationNode.Core
{
    internal class StationParameterNodeStatement : BaseStatement
    {
        private StationParameterNode AlgElementNode { get; set; }
        private StringBuilder outputMessage = new StringBuilder();
        private IGlobalVariableManager _globalVariableManager;
        private IDataQueueManager _dataQueueManager;
        private IWorkflowDesigner _workflowDesigner;

        public StationParameterNodeStatement(StationParameterNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _dataQueueManager = ContainerBuilderHelper.Resolve<IDataQueueManager>();
        }

        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

        /// <summary>
        /// 执行入口，根据内部执行结果设置节点状态
        /// </summary>
        public override ExecutionResult Run()
        {
            var re = InnerRun();
            try
            {
                if (re.IsSuccess())
                    SetResultOK();
                else
                    SetResultNG();
            }
            catch (System.Exception ex)
            {
                SetResultNG($"执行异常: {ex.Message}");
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
            return re;
        }

        /// <summary>
        /// 核心执行逻辑
        /// </summary>
        internal ExecutionResult InnerRun()
        {
            try
            {
                if (AlgElementNode.Inputs == null)
                {
                    LogHelper.Debug("全局变量设置节点参数为空");
                    return ExecutionResult.Error;
                }

                var inputs = AlgElementNode.Inputs;

                // 清空输出缓存
                outputMessage.Clear();

                if (!inputs.IsUpdated)
                {
                    outputMessage.Append("未点击更新按钮，跳过工位参数执行逻辑");
                    Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Success;
                }
                var stations = inputs.ParseStationConfigs();

                if (stations.Count == 0)
                {
                    outputMessage.Append("工位名称为空，未执行变量增删");
                    Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Success;
                }

                if (_globalVariableManager == null)
                {
                    outputMessage.Append("无法获取全局变量管理器");
                    Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                var existing = _globalVariableManager.GlobalVariableDefines?.ToList() ?? new List<VariableDefine>();
                var expectedVariables = GenerateExpectedVariables(stations);
                var expectedNameSet = new HashSet<string>(expectedVariables.Select(v => v.Name));

                int added = 0, removed = 0, kept = 0;
                var finalList = new List<VariableDefine>();

                foreach (var vd in existing)
                {
                    if (string.IsNullOrWhiteSpace(vd.Name))
                        continue;

                    if (expectedNameSet.Contains(vd.Name))
                    {
                        finalList.Add(vd);
                        expectedNameSet.Remove(vd.Name);
                        kept++;
                    }
                    else if (IsStationVariable(vd.Name))
                    {
                        removed++;
                    }
                    else
                    {
                        finalList.Add(vd);
                    }
                }

                foreach (var ev in expectedVariables)
                {
                    if (expectedNameSet.Contains(ev.Name))
                    {
                        finalList.Add(CreateVariableDefine(ev.Name, ev.StationIndex, ev.ProductCount, ev.AddressBase));
                        added++;
                    }
                }

                _globalVariableManager.SetGlobalVariables(finalList.ToArray());

                int groupsRemoved = 0, groupsAdded = 0, groupsKept = 0;
                string queuePart;
                if (_dataQueueManager == null)
                {
                    queuePart = "队列组: 未获取到队列管理器,跳过";
                }
                else
                {
                    DataQueueGroup[] dataQueueGroups = _dataQueueManager.GetDataQueueGroups();
                    var finalGroups = new List<DataQueueGroup>();
                    var existingStationGroups = new HashSet<string>();

                    if (dataQueueGroups != null)
                    {
                        foreach (var g in dataQueueGroups)
                        {
                            if (g == null) continue;
                            if (IsStationGroupName(g.Name))
                            {
                                // 检查是否满足当前格式要求
                                if (IsValidStationGroup(g, stations))
                                {
                                    finalGroups.Add(g);
                                    existingStationGroups.Add(g.Name);
                                    groupsKept++;
                                }
                                else
                                {
                                    groupsRemoved++;
                                }
                            }
                            else
                            {
                                finalGroups.Add(g);
                            }
                        }
                    }

                    foreach (var station in stations)
                    {
                        var groupName = $"[{station.Name}]汇总队列";
                        if (!existingStationGroups.Contains(groupName))
                        {
                            var columns = new List<DataQueueColumn>();
                            for (int i = 0; i < station.DetectionCount; i++)
                                columns.Add(new DataQueueColumn { Name = $"检测{i + 1}", MaxLength = 10, VariableType = EnumVariableType.Text });
                            var group = new DataQueueGroup(columns) { Name = groupName };
                            finalGroups.Add(group);
                            groupsAdded++;
                        }

                        // 图像队列：列为检测1、检测2...，类型为图像，缓存数量为30
                        var imageGroupName = $"[{station.Name}]图像队列";
                        if (!existingStationGroups.Contains(imageGroupName))
                        {
                            var imageColumns = new List<DataQueueColumn>();
                            for (int i = 0; i < station.DetectionCount; i++)
                                imageColumns.Add(new DataQueueColumn { Name = $"检测{i + 1}", MaxLength = 30, VariableType = EnumVariableType.Image });
                            var imageGroup = new DataQueueGroup(imageColumns) { Name = imageGroupName };
                            finalGroups.Add(imageGroup);
                            groupsAdded++;
                        }
                    }

                    _dataQueueManager.SetDataQueueGroups(finalGroups.ToArray());
                    queuePart = $"队列组: 保留={groupsKept}, 新增={groupsAdded}, 删除={groupsRemoved}";
                }

                outputMessage.Append($"工位数={stations.Count}, 变量: 保留={kept}, 新增={added}, 删除={removed}; {queuePart}");

                //var taskNameAndIds = _workflowDesigner.GetTaskNameAndIds();
                //var taskNode = _workflowDesigner.GetElementNode(taskNameAndIds[5].Item2);
                //_workflowDesigner.CopyedAElementNode = taskNode;
                //var projectTree = _workflowDesigner.GetProjectTree();

                //_workflowDesigner.PasteNode(projectTree.Data);

                // 流程自动补全：新增工位复制流程 + 已有工位检测流程补全
                if (_workflowDesigner != null)
                {
                    var taskNameAndIds = _workflowDesigner.GetTaskNameAndIds();
                    if (taskNameAndIds != null && taskNameAndIds.Count > 0)
                    {
                        // 构建当前所有任务名到任务ID的映射
                        var existingTasks = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
                        foreach (var tni in taskNameAndIds)
                        {
                            if (!string.IsNullOrWhiteSpace(tni.Item1))
                                existingTasks[tni.Item1.Trim()] = tni.Item2;
                        }

                        var addedProcesses = new List<string>();
                        string detectionKeyword = "检测".ToLanguage();
                        string collectionKeyword = "采集".ToLanguage();
                        var detectionNumRegex = new System.Text.RegularExpressions.Regex($@"{detectionKeyword}(\d+)");
                        var collectionNumRegex = new System.Text.RegularExpressions.Regex($@"{collectionKeyword}(\d+)");

                        // 搜索首个有流程任务的工位作为模板工位
                        string templateStationName = null;
                        var templateStationTasks = new Dictionary<string, string>(); // 任务名 -> 任务ID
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

                        var projectTree = _workflowDesigner.GetProjectTree();

                        foreach (var station in stations)
                        {
                            // 检查该工位是否有任何流程任务
                            bool hasAnyTask = existingTasks.Keys.Any(name =>
                                LogElementNodeHelper.GetStationSegments(name).Any(s => s.Trim() == station.Name.Trim()));

                            // 新增工位：从模板工位复制开始/结束/采集/检测流程
                            if (!hasAnyTask && templateStationName != null && templateStationName != station.Name)
                            {
                                foreach (var kvp in templateStationTasks)
                                {
                                    string templateTaskName = kvp.Key;
                                    string templateTaskId = kvp.Value;

                                    var processType = LogElementNodeHelper.GetProcessTypeByContains(templateTaskName);

                                    // 采集流程：只取采集1作为模板，按 DetectionCount 生成
                                    if (processType == ProcessType.Collection)
                                    {
                                        var match = collectionNumRegex.Match(templateTaskName);
                                        if (!match.Success)
                                            continue;
                                        int templateNum = int.Parse(match.Groups[1].Value);
                                        if (templateNum != 1)
                                            continue;

                                        var templateNode = _workflowDesigner.GetElementNode(templateTaskId);
                                        var templateTree = _workflowDesigner.GetTaskTree(templateNode);
                                        if (templateTree == null)
                                            continue;

                                        for (int i = 1; i <= station.DetectionCount; i++)
                                        {
                                            var copyTree = _workflowDesigner.CopyTree(templateTree, false);
                                            copyTree.Data.Name = templateTaskName
                                                .Replace($"[{templateStationName}]", $"[{station.Name}]")
                                                .Replace($"{collectionKeyword}{templateNum}", $"{collectionKeyword}{i}");
                                            projectTree.AddNode(copyTree);
                                            addedProcesses.Add(copyTree.Data.Name);
                                        }
                                    }
                                    // 检测流程：只取检测1作为模板，按 DetectionCount 生成
                                    else if (processType == ProcessType.Detect)
                                    {
                                        var match = detectionNumRegex.Match(templateTaskName);
                                        if (!match.Success)
                                            continue;
                                        int templateNum = int.Parse(match.Groups[1].Value);
                                        if (templateNum != 1)
                                            continue;

                                        var templateNode = _workflowDesigner.GetElementNode(templateTaskId);
                                        var templateTree = _workflowDesigner.GetTaskTree(templateNode);
                                        if (templateTree == null)
                                            continue;

                                        for (int i = 1; i <= station.DetectionCount; i++)
                                        {
                                            var copyTree = _workflowDesigner.CopyTree(templateTree, false);
                                            copyTree.Data.Name = templateTaskName
                                                .Replace($"[{templateStationName}]", $"[{station.Name}]")
                                                .Replace($"{detectionKeyword}{templateNum}", $"{detectionKeyword}{i}");
                                            projectTree.AddNode(copyTree);
                                            addedProcesses.Add(copyTree.Data.Name);
                                        }
                                    }
                                    else if (processType == ProcessType.Start || processType == ProcessType.End)
                                    {
                                        // 开始/结束流程：复制并替换工位名
                                        var templateNode = _workflowDesigner.GetElementNode(templateTaskId);
                                        var templateTree = _workflowDesigner.GetTaskTree(templateNode);
                                        if (templateTree == null)
                                            continue;

                                        var copyTree = _workflowDesigner.CopyTree(templateTree, false);
                                        copyTree.Data.Name = templateTaskName.Replace($"[{templateStationName}]", $"[{station.Name}]");
                                        projectTree.AddNode(copyTree);
                                        addedProcesses.Add(copyTree.Data.Name);
                                    }
                                }
                                continue; // 新增工位已处理完，跳过补全
                            }

                            // 已有工位：采集/检测流程补全（当检测数量有变化时）
                            var existingDetectionNumbers = new HashSet<int>();
                            string detectTemplateTaskId = null;
                            string detectTemplateName = null;
                            var existingCollectionNumbers = new HashSet<int>();
                            string collectionTemplateTaskId = null;
                            string collectionTemplateName = null;

                            foreach (var kvp in existingTasks)
                            {
                                string taskName = kvp.Key;

                                var stationSegments = LogElementNodeHelper.GetStationSegments(taskName);
                                if (!stationSegments.Any(s => s.Trim() == station.Name.Trim()))
                                    continue;

                                var processType = LogElementNodeHelper.GetProcessTypeByContains(taskName);

                                // 检测流程
                                if (processType == ProcessType.Detect)
                                {
                                    var match = detectionNumRegex.Match(taskName);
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
                                // 采集流程
                                else if (processType == ProcessType.Collection)
                                {
                                    var match = collectionNumRegex.Match(taskName);
                                    if (match.Success)
                                    {
                                        int num = int.Parse(match.Groups[1].Value);
                                        existingCollectionNumbers.Add(num);

                                        if (num == 1)
                                        {
                                            collectionTemplateTaskId = kvp.Value;
                                            collectionTemplateName = kvp.Key;
                                        }
                                    }
                                }
                            }

                            // 补全缺失的采集流程
                            for (int i = 1; i <= station.DetectionCount; i++)
                            {
                                if (existingCollectionNumbers.Contains(i))
                                    continue;

                                if (collectionTemplateTaskId == null)
                                    continue;

                                var templateNode = _workflowDesigner.GetElementNode(collectionTemplateTaskId);
                                var templateTree = _workflowDesigner.GetTaskTree(templateNode);
                                if (templateTree == null)
                                    continue;

                                var copyTree = _workflowDesigner.CopyTree(templateTree, false);
                                copyTree.Data.Name = collectionTemplateName.Replace($"{collectionKeyword}1", $"{collectionKeyword}{i}");
                                projectTree.AddNode(copyTree);

                                existingCollectionNumbers.Add(i);
                                addedProcesses.Add(copyTree.Data.Name);
                            }

                            // 补全缺失的检测流程
                            for (int i = 1; i <= station.DetectionCount; i++)
                            {
                                if (existingDetectionNumbers.Contains(i))
                                    continue;

                                if (detectTemplateTaskId == null)
                                    continue;

                                var templateNode = _workflowDesigner.GetElementNode(detectTemplateTaskId);
                                var templateTree = _workflowDesigner.GetTaskTree(templateNode);
                                if (templateTree == null)
                                    continue;

                                var copyTree = _workflowDesigner.CopyTree(templateTree, false);
                                copyTree.Data.Name = detectTemplateName.Replace($"{detectionKeyword}1", $"{detectionKeyword}{i}");
                                projectTree.AddNode(copyTree);

                                existingDetectionNumbers.Add(i);
                                addedProcesses.Add(copyTree.Data.Name);
                            }

                        }

                        if (addedProcesses.Count > 0)
                            outputMessage.Append($"; 新增流程: {addedProcesses.Count}个");
                    }
                }

                Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                return ExecutionResult.Success;
            }
            catch (System.Exception ex)
            {
                LogHelper.Error("全局变量设置节点执行异常", ex);
                SetResultNG($"执行异常: {ex.Message}");
                return ExecutionResult.Error;
            }
            finally
            {
                //重置更新参数
                AlgElementNode.Inputs.IsUpdated = false;
            }
        }

        #region 变量名生成

        private struct ExpectedVariable
        {
            public string Name;
            public int StationIndex;
            public int ProductCount;
            /// <summary>该工位信号在全局地址空间中的起始偏移（基于前面所有工位信号数累加）</summary>
            public int AddressBase;
        }

        /// <summary>
        /// 按工位独立的产品数生成期望变量列表。
        /// 地址分配：各工位信号数累加，保证不同产品数的工位地址不重叠。
        /// </summary>
        private List<ExpectedVariable> GenerateExpectedVariables(List<StationConfig> stations)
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

                // 累加该工位信号数（开始/结束/完成 + productCount 个分档信号），虚拟码与流程状态不占用信号地址
                addressBase += 3 + productCount;
            }

            return list;
        }

        private bool IsStationVariable(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            return System.Text.RegularExpressions.Regex.IsMatch(name, @"^\[.+\]");
        }

        private bool IsStationGroupName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return false;

            return System.Text.RegularExpressions.Regex.IsMatch(name, @"^\[.+\]");
        }

        private bool IsValidStationGroup(DataQueueGroup group, List<StationConfig> stations)
        {
            if (group == null || string.IsNullOrWhiteSpace(group.Name))
                return false;

            // 检查名称格式是否为 [工位名]汇总队列 或 [工位名]图像队列
            var match = System.Text.RegularExpressions.Regex.Match(group.Name, @"^\[(.+)\](汇总队列|图像队列)$");
            if (!match.Success)
                return false;

            var stationName = match.Groups[1].Value;
            var queueType = match.Groups[2].Value;

            // 检查工位名是否在当前工位列表中
            var stationConfig = stations.Find(s => s.Name == stationName);
            if (stationConfig.Name == null)
                return false;

            int detectionCount = stationConfig.DetectionCount;

            // 检查列数是否等于该工位的检测数
            var columns = group.Data;
            if (columns == null || columns.Count != detectionCount)
                return false;

            // 图像队列列类型为 Image，汇总队列列类型为 Text
            var expectedType = queueType == "图像队列" ? EnumVariableType.Image : EnumVariableType.Text;

            // 检查每列的名称和属性
            for (int i = 0; i < detectionCount; i++)
            {
                var col = columns[i];
                if (col == null)
                    return false;

                // 检查列名是否为 检测1, 检测2, ...
                if (col.Name != $"检测{i + 1}")
                    return false;

                // 检查列类型是否匹配
                if (col.VariableType != expectedType)
                    return false;
            }

            return true;
        }

        private VariableDefine CreateVariableDefine(string name, int stationIndex, int productCount, int addressBase)
        {
            VariableDefine vd;

            var constMatch = System.Text.RegularExpressions.Regex.Match(name, @"^常量(\d+)$");
            if (constMatch.Success)
            {
                int n = int.Parse(constMatch.Groups[1].Value);
                vd = new VariableDefine(name, EnumVariableType.Number);
                vd.DefaultValue = new SwNumberVariableValue(n);
                vd.IsPersistence = true;
                return vd;
            }

            var virtualCodeMatch = System.Text.RegularExpressions.Regex.Match(name, @"\]虚拟码(\d+)$");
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
                var gradeMatch = System.Text.RegularExpressions.Regex.Match(name, @"\]分档信号地址(\d+)$");
                if (gradeMatch.Success)
                    localIndex = 2 + int.Parse(gradeMatch.Groups[1].Value);
            }

            if (localIndex >= 0 && stationIndex >= 0)
            {
                // 基于前面所有工位信号数累加的 addressBase，保证不同产品数的工位地址不重叠
                int globalIndex = addressBase + localIndex;
                int address = 1000 + 2 * globalIndex;
                vd = new VariableDefine(name, EnumVariableType.Number);
                vd.DefaultValue = new SwNumberVariableValue(address);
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
using Samsun.SGamma.Common;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    internal class StationParameterNodeStatement : BaseStatement
    {
        private StationParameterNode AlgElementNode { get; set; }
        private StringBuilder outputMessage = new StringBuilder();

        public StationParameterNodeStatement(StationParameterNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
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
                int productCount = inputs.ProductCount < 1 ? 1 : inputs.ProductCount;
                int detectionCount = inputs.DetectionCount < 1 ? 1 : inputs.DetectionCount;
                var stations = inputs.ParseStationNames();

                if (stations.Count == 0)
                {
                    outputMessage.Append("工位名称为空，未执行变量增删");
                    Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Success;
                }

                var globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                if (globalVariableManager == null)
                {
                    outputMessage.Append("无法获取全局变量管理器");
                    Assign(1, new SwTextVariableValue(outputMessage.ToString()));
                    return ExecutionResult.Error;
                }

                var existing = globalVariableManager.GlobalVariableDefines?.ToList() ?? new List<VariableDefine>();
                var expectedVariables = GenerateExpectedVariables(stations, productCount);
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
                        finalList.Add(CreateVariableDefine(ev.Name, ev.StationIndex, productCount));
                        added++;
                    }
                }

                globalVariableManager.SetGlobalVariables(finalList.ToArray());

                int groupsRemoved = 0, groupsAdded = 0, groupsKept = 0;
                string queuePart;
                IDataQueueManager queueManager = ContainerBuilderHelper.Resolve<IDataQueueManager>();
                if (queueManager == null)
                {
                    queuePart = "队列组: 未获取到队列管理器,跳过";
                }
                else
                {
                    DataQueueGroup[] dataQueueGroups = queueManager.GetDataQueueGroups();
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
                                if (IsValidStationGroup(g, stations, detectionCount))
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
                        var groupName = $"[{station}]汇总队列";
                        if (!existingStationGroups.Contains(groupName))
                        {
                            var columns = new List<DataQueueColumn>();
                            for (int i = 0; i < detectionCount; i++)
                                columns.Add(new DataQueueColumn { Name = $"检测{i + 1}", MaxLength = 10, VariableType = EnumVariableType.Text });
                            var group = new DataQueueGroup(columns) { Name = groupName };
                            finalGroups.Add(group);
                            groupsAdded++;
                        }
                    }

                    queueManager.SetDataQueueGroups(finalGroups.ToArray());
                    queuePart = $"队列组: 保留={groupsKept}, 新增={groupsAdded}, 删除={groupsRemoved}";
                }

                outputMessage.Append($"产品数={productCount}, 检测数={detectionCount}, 工位数={stations.Count}, 变量: 保留={kept}, 新增={added}, 删除={removed}; {queuePart}");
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
        }

        private List<ExpectedVariable> GenerateExpectedVariables(List<string> stations, int productCount)
        {
            var list = new List<ExpectedVariable>();

            for (int i = 0; i <= 5; i++)
                list.Add(new ExpectedVariable { Name = $"常量{i}", StationIndex = -1 });

            for (int s = 0; s < stations.Count; s++)
            {
                var station = stations[s];
                list.Add(new ExpectedVariable { Name = $"[{station}]开始信号地址", StationIndex = s });
                list.Add(new ExpectedVariable { Name = $"[{station}]结束信号地址", StationIndex = s });
                list.Add(new ExpectedVariable { Name = $"[{station}]完成信号地址", StationIndex = s });
                for (int i = 1; i <= productCount; i++)
                    list.Add(new ExpectedVariable { Name = $"[{station}]分档信号地址{i}", StationIndex = s });
                for (int i = 1; i <= productCount; i++)
                    list.Add(new ExpectedVariable { Name = $"[{station}]虚拟码{i}", StationIndex = s });
                list.Add(new ExpectedVariable { Name = $"[{station}]状态", StationIndex = s });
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

        private bool IsValidStationGroup(DataQueueGroup group, List<string> stations, int detectionCount)
        {
            if (group == null || string.IsNullOrWhiteSpace(group.Name))
                return false;

            // 检查名称格式是否为 [工位名]汇总队列
            var match = System.Text.RegularExpressions.Regex.Match(group.Name, @"^\[(.+)\]汇总队列$");
            if (!match.Success)
                return false;

            var stationName = match.Groups[1].Value;
            
            // 检查工位名是否在当前工位列表中
            if (!stations.Contains(stationName))
                return false;

            // 检查列数是否等于检测数
            var columns = group.Data;
            if (columns == null || columns.Count != detectionCount)
                return false;

            // 检查每列的名称和属性
            for (int i = 0; i < detectionCount; i++)
            {
                var col = columns[i];
                if (col == null)
                    return false;
                
                // 检查列名是否为 检测1, 检测2, ...
                if (col.Name != $"检测{i + 1}")
                    return false;
            }

            return true;
        }

        private VariableDefine CreateVariableDefine(string name, int stationIndex, int productCount)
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

            int signalsPerStation = 3 + productCount;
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
                int globalIndex = stationIndex * signalsPerStation + localIndex;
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
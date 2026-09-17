using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Features.TimingLog.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.TimingLog
{
    /// <summary>
    /// 耗时日志节点执行语句，负责记录流程中耗时节点间的时间差并写入耗时日志。
    /// 执行流程：解析上下文 → 缓存节点执行时间 → 写入耗时日志 → 分配输出
    /// </summary>
    internal class TimingLogNodeStatement : BaseStatement
    {
        private TimingLogNode AlgElementNode { get; set; }
        private StringBuilder outputMessage = new StringBuilder();
        private IWorkflowDesigner _workflowDesigner;
        private TimingContext _cachedContext;

        /// <summary>与上一个耗时节点的时间差（毫秒）；首节点或没有上一节点时为 null</summary>
        private double? _prevNodeDiffMs;
        /// <summary>上一个耗时节点名称</summary>
        private string _prevNodeName;

        /// <summary>该流程共享的耗时参数（构造时一次性解析），避免每次写入重复读取</summary>
        private FlowTimingParam _sharedParam;

        public TimingLogNodeStatement(TimingLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（流程名、工位名、节点索引、总数等），避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                BoTree<AElementNode> dynamicTree = taskTree;
                string taskTreeName = dynamicTree?.Data?.Name ?? string.Empty;

                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault() ?? "默认工位";
                string flowName = string.IsNullOrWhiteSpace(taskTreeName) ? "默认流程" : taskTreeName.Replace("<", "《").Replace(">", "》");

                var indexResult = CalculateIndexAndTotal(dynamicTree);

                _cachedContext = new TimingContext
                {
                    FlowName = flowName,
                    StationName = stationName,
                    CacheKey = flowName,
                    Index = indexResult.Index,
                    Total = indexResult.Total
                };

                // 一次性读取该流程共享的耗时参数（按稳定TaskId区分，流程改名不影响）
                _sharedParam = TimingParamStore.Get(TimingParamStore.ResolveKey(ElementNode));
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"耗时日志节点解析上下文失败: {ex.Message}");
            }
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
                {
                    SetResultOK();
                    Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                }
                else
                {
                    SetResultNG();
                    Assign(1, new SwTextVariableValue("错误：执行失败！".ToLanguage()));
                }
            }
            catch (Exception ex)
            {
                SetResultNG($"执行异常: " + ex.Message);
                Assign(1, new SwTextVariableValue("错误：执行异常！" + ex.Message));
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
            return re;
        }

        /// <summary>
        /// 核心执行逻辑：解析上下文 → 缓存节点时间 → 写入耗时日志 → 分配输出
        /// </summary>
        internal ExecutionResult InnerRun()
        {
            try
            {

                // 检查是否启用耗时日志打印
                if (StartUp.ParamModel != null && !StartUp.ParamModel.TimingLogEnabled)
                {
                    LogHelper.Debug($"耗时日志打印已禁用，跳过写入");
                    return ExecutionResult.Success;
                }

                // 1. 校验输入
                if (AlgElementNode.Inputs == null)
                {
                    LogHelper.Debug("耗时日志节点参数为空");
                    return ExecutionResult.Error;
                }

                // 清空输出缓存
                outputMessage.Clear();
                _prevNodeDiffMs = null;
                _prevNodeName = null;

                // 2. 使用构造时缓存的耗时上下文
                var ctx = _cachedContext;
                if (ctx == null)
                    return ExecutionResult.Error;

                // 4. 记录当前节点执行时间
                var now = DateTime.Now;
                LogWriteManager.Instance.CacheTimingNode(ctx.CacheKey, AlgElementNode.Name, now);

                // 5. 写入耗时日志
                WriteTimingLogEntries(ctx, now);

                // 6. 分配输出
                AssignOutputs(ctx);

                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                SetResultNG($"执行异常: " + ex.Message);
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 耗时日志写入

        /// <summary>
        /// 写入耗时日志：按流程名分组，首节点输出Start，末节点输出End和统计信息
        /// </summary>
        private void WriteTimingLogEntries(TimingContext ctx, DateTime now)
        {
            var entries = new List<LogEntry>();
            var sharedParam = _sharedParam ?? TimingParamStore.Get(ctx.CacheKey);
            int thresholdMs = sharedParam.ThresholdMs;
            int statsInterval = sharedParam.StatisticsInterval;
            if (statsInterval <= 0) statsInterval = 100;

            // 第一个节点：写入 Start
            if (ctx.Index == 0)
            {
                entries.Add(new LogEntry
                {
                    TimeValue = now,
                    Content = "\n\n\n-----Start",
                    SkipTimeStamp = false
                });

                // 只有一个节点时：直接输出 End
                if (ctx.Total == 1)
                {
                    entries.Add(new LogEntry
                    {
                        TimeValue = now,
                        Content = "-----End",
                        SkipTimeStamp = false
                    });
                }
            }
            else
            {
                // 后续节点：输出与上一个节点的时间差
                var prevNode = LogWriteManager.Instance.GetPreviousTimingNode(ctx.CacheKey);
                if (prevNode.HasValue)
                {
                    var diff = (now - prevNode.Value.Time).TotalMilliseconds;

                    // 缓存与上一耗时节点的间隔，供输出文本使用
                    _prevNodeDiffMs = diff;
                    _prevNodeName = prevNode.Value.NodeName;

                    // 记录统计
                    LogWriteManager.Instance.RecordTimingSegment(ctx.CacheKey, ctx.Index - 1,
                        prevNode.Value.NodeName, AlgElementNode.Name, diff);

                    // 阈值过滤：-1代表全打印，否则只打印大于阈值的
                    bool shouldPrint = thresholdMs < 0 || diff > thresholdMs;
                    if (shouldPrint)
                    {
                        entries.Add(new LogEntry
                        {
                            TimeValue = now,
                            Content = $"{{{prevNode.Value.NodeName}}} → {{{AlgElementNode.Name}}}：{diff:F1} 毫秒",
                            SkipTimeStamp = false
                        });
                    }
                }

                // 最后一个节点：写入 End + 统计
                if (ctx.Index == ctx.Total - 1)
                {
                    entries.Add(new LogEntry
                    {
                        TimeValue = now,
                        Content = "-----End",
                        SkipTimeStamp = false
                    });

                    // 递增执行计数并输出统计
                    int execCount = LogWriteManager.Instance.IncrementTimingExecutionCount(ctx.CacheKey);
                    if (execCount % statsInterval == 0)
                    {
                        WriteStatisticsEntries(entries, ctx, execCount);
                    }
                }
            }

            // 最后一个节点：清理节点缓存
            if (ctx.Index == ctx.Total - 1)
            {
                LogWriteManager.Instance.ClearTimingNodes(ctx.CacheKey);
            }

            // 提交日志写入
            if (entries.Count > 0)
            {
                var request = new LogWriteRequest
                {
                    OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                    StationName = "耗时",
                    LogType = LogTypeNames.TimingLog,
                    DetectionName = ctx.FlowName,
                    Entries = entries
                };
                LogWriteManager.Instance.EnqueueTextLogWrite(request);
            }
        }

        /// <summary>
        /// 写入统计日志条目（最小值/最大值/平均值）
        /// </summary>
        private void WriteStatisticsEntries(List<LogEntry> entries, TimingContext ctx, int execCount)
        {
            var stats = LogWriteManager.Instance.GetTimingStats(ctx.CacheKey);
            if (stats == null || stats.Segments.Count == 0)
                return;

            entries.Add(new LogEntry
            {
                TimeValue = DateTime.Now,
                Content = "\n-----统计Start",
                SkipTimeStamp = false
            });

            // 最小值
            entries.Add(new LogEntry
            {
                TimeValue = DateTime.Now,
                Content = $"执行{execCount}次后的最小值",
                SkipTimeStamp = false
            });
            foreach (var seg in stats.Segments.OrderBy(s => s.Key))
            {
                entries.Add(new LogEntry
                {
                    TimeValue = DateTime.Now,
                    Content = $"\t\t{{{seg.Value.FromNode}}} → {{{seg.Value.ToNode}}}：{seg.Value.Min:F1} 毫秒",
                    SkipTimeStamp = true
                });
            }

            // 最大值
            entries.Add(new LogEntry
            {
                TimeValue = DateTime.Now,
                Content = $"执行{execCount}次后的最大值",
                SkipTimeStamp = false
            });
            foreach (var seg in stats.Segments.OrderBy(s => s.Key))
            {
                entries.Add(new LogEntry
                {
                    TimeValue = DateTime.Now,
                    Content = $"\t\t{{{seg.Value.FromNode}}} → {{{seg.Value.ToNode}}}：{seg.Value.Max:F1} 毫秒",
                    SkipTimeStamp = true
                });
            }

            // 平均值
            entries.Add(new LogEntry
            {
                TimeValue = DateTime.Now,
                Content = $"执行{execCount}次后的平均值",
                SkipTimeStamp = false
            });
            foreach (var seg in stats.Segments.OrderBy(s => s.Key))
            {
                double avg = seg.Value.Count > 0 ? seg.Value.Sum / seg.Value.Count : 0;
                entries.Add(new LogEntry
                {
                    TimeValue = DateTime.Now,
                    Content = $"\t\t{{{seg.Value.FromNode}}} → {{{seg.Value.ToNode}}}：{avg:F1} 毫秒",
                    SkipTimeStamp = true
                });
            }

            entries.Add(new LogEntry
            {
                TimeValue = DateTime.Now,
                Content = "-----统计End",
                SkipTimeStamp = false
            });
        }

        #endregion

        #region 上下文解析

        /// <summary>
        /// 前序遍历任务树，统计同流程的 TimingLogNode 节点，返回当前节点的次序索引与总节点数。
        /// </summary>
        private (int Index, int Total) CalculateIndexAndTotal(BoTree<AElementNode> taskTree)
        {
            int foundIndex = -1;
            int count = 0;
            var currentNode = ElementNode;

            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (!string.IsNullOrWhiteSpace(AlgElementNode.NodeType) && r.NodeType == AlgElementNode.NodeType)
                {
                    if (r is TimingLogNode)
                    {
                        if (ReferenceEquals(r, currentNode))
                            foundIndex = count;
                        count++;
                    }
                }

                return true;
            }));

            int index = foundIndex >= 0 ? foundIndex : 0;
            LogHelper.Debug($"耗时日志节点: 同流程节点数量={count}, 当前节点索引={index}");
            return (index, count);
        }

        #endregion

        #region 输出分配

        /// <summary>
        /// 分配节点输出变量：输出文本（节点位置描述）
        /// </summary>
        private void AssignOutputs(TimingContext ctx)
        {
            var desc = $"耗时节点 {ctx.Index + 1}/{ctx.Total}";
            if (ctx.Index == 0)
                desc += "（首节点）";
            else if (ctx.Index == ctx.Total - 1)
                desc += "（末节点）";

            // 追加与上一个耗时节点的耗时
            if (_prevNodeDiffMs.HasValue && !string.IsNullOrWhiteSpace(_prevNodeName))
                desc += $"，与 {_prevNodeName} 间隔 {_prevNodeDiffMs:F1} 毫秒";

            outputMessage.Append(desc);
            Assign(2, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

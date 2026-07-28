using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 耗时日志节点执行语句，负责记录流程中耗时节点间的时间差并写入耗时日志。
    /// 执行流程：解析上下文 → 缓存节点执行时间 → 写入耗时日志 → 分配输出
    /// </summary>
    internal class TimingLogNodeStatement : BaseStatement
    {
        private TimingLogNode AlgElementNode { get; set; }
        private CancellationTokenSource cancellation = new CancellationTokenSource();
        private StringBuilder outputMessage = new StringBuilder();

        public TimingLogNodeStatement(TimingLogNode elementNode) : base(elementNode)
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

                // 2. 获取执行依赖
                var workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var taskTree = workflowDesigner.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return ExecutionResult.Error;

                // 3. 解析上下文
                var ctx = BuildTimingContext(taskTree);
                if (ctx == null)
                    return ExecutionResult.Error;

                // 4. 记录当前节点执行时间
                var now = System.DateTime.Now;
                LogWriteManager.Instance.CacheTimingNode(ctx.CacheKey, AlgElementNode.Name, now);

                // 5. 写入耗时日志
                WriteTimingLogEntries(ctx, now);

                // 6. 分配输出
                AssignOutputs(ctx);

                return ExecutionResult.Success;
            }
            catch (System.Exception ex)
            {
                SetResultNG($"执行异常: {ex.Message}");
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 耗时日志写入

        /// <summary>
        /// 写入耗时日志：每个分类有Start/End，第一个节点不输出时间差，后续节点输出与上一个的间隔
        /// 只有一个节点时只打印执行时间
        /// </summary>
        private void WriteTimingLogEntries(TimingContext ctx, System.DateTime now)
        {
            var entries = new List<LogEntry>();
            var detectionName = $"{ctx.FlowName} {{{ctx.Category}}}";

            // 第一个节点：写入 Start，拼接虚拟码
            if (ctx.Index == 0)
            {
                // 从全局变量读取当前工位的虚拟码
                var virtualCodes = LogElementNodeHelper.ExtractVirtualCodesFromGlobalVariables(ctx.StationName);
                var virtualCodeStr = virtualCodes.Count > 0 ? string.Join(",", virtualCodes) : "";
                var startContent = string.IsNullOrEmpty(virtualCodeStr)
                    ? "-----Start"
                    : $"-----Start（虚拟码：{virtualCodeStr}）";

                entries.Add(new LogEntry
                {
                    TimeValue = now,
                    Content = $"\n\n\n{startContent}",
                    SkipTimeStamp = false
                });

                // 只有一个节点时：打印执行时间 + End
                if (ctx.Total == 1)
                {
                    entries.Add(new LogEntry
                    {
                        TimeValue = now,
                        Content = $"{{{AlgElementNode.Name}}}",
                        SkipTimeStamp = false
                    });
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
                    entries.Add(new LogEntry
                    {
                        TimeValue = now,
                        Content = $"{{{prevNode.Value.NodeName}}}→{{{AlgElementNode.Name}}}耗时：{diff:F1}毫秒",
                        SkipTimeStamp = false
                    });
                }

                // 最后一个节点：写入 End
                if (ctx.Index == ctx.Total - 1)
                {
                    entries.Add(new LogEntry
                    {
                        TimeValue = now,
                        Content = "-----End",
                        SkipTimeStamp = false
                    });
                }
            }

            // 最后一个节点：清理缓存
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
                    LogType = "耗时日志",
                    DetectionName = detectionName,
                    Entries = entries
                };
                LogWriteManager.Instance.EnqueueTextLogWrite(request);
            }
        }

        #endregion

        #region 上下文解析

        /// <summary>
        /// 从任务树中解析耗时上下文：流程名、分类、节点索引、总数
        /// </summary>
        private TimingContext BuildTimingContext(object taskTreeObj)
        {
            dynamic taskTree = taskTreeObj;
            string taskTreeName = taskTree?.Data?.Name ?? string.Empty;

            // 提取工位名和检测名
            string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault() ?? "默认工位";
            string detectionName = LogElementNodeHelper.GetCameraInfo(taskTreeName) ?? "默认检测";
            
            // 提取流程名（任务树名称）
            string flowName = string.IsNullOrWhiteSpace(taskTreeName) ? "默认流程" : taskTreeName.Replace("<", "《").Replace(">", "》");
            
            // 提取分类（从节点输入参数获取）
            string category = AlgElementNode.Inputs?.Category;
            if (string.IsNullOrWhiteSpace(category))
                category = "默认分类";

            // 计算同分类节点索引与总数
            var indexResult = CalculateIndexAndTotal((object)taskTree, category);
            int index = indexResult.Index;
            int total = indexResult.Total;

            // 缓存键：流程名 + 分类，确保同一流程同一分类的节点配对
            string cacheKey = $"{flowName}_{category}";

            return new TimingContext
            {
                FlowName = flowName,
                StationName = stationName,
                DetectionName = detectionName,
                Category = category,
                CacheKey = cacheKey,
                Index = index,
                Total = total
            };
        }

        /// <summary>
        /// 前序遍历任务树，统计同分类的 TimingLogNode 节点，返回当前节点的次序索引与总节点数。
        /// 使用引用比较在遍历时直接追踪位置，避免 IndexOf 找不到节点的问题。
        /// </summary>
        private (int Index, int Total) CalculateIndexAndTotal(dynamic taskTree, string category)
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
                    if (r is TimingLogNode timingNode)
                    {
                        string nodeCategory = timingNode.Inputs?.Category;
                        if (string.IsNullOrWhiteSpace(nodeCategory))
                            nodeCategory = "默认分类";

                        if (nodeCategory == category)
                        {
                            if (ReferenceEquals(r, currentNode))
                                foundIndex = count;
                            count++;
                        }
                    }
                }

                return true;
            }));

            int index = foundIndex >= 0 ? foundIndex : 0;
            LogHelper.Debug($"耗时日志节点: 分类={category}, 同分类节点数量={count}, 当前节点索引={index}");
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

            outputMessage.Append(desc);
            Assign(1, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }

    /// <summary>
    /// 耗时节点执行上下文
    /// </summary>
    internal class TimingContext
    {
        /// <summary>流程名</summary>
        public string FlowName { get; set; } = string.Empty;

        /// <summary>工位名</summary>
        public string StationName { get; set; } = string.Empty;

        /// <summary>检测名</summary>
        public string DetectionName { get; set; } = string.Empty;

        /// <summary>分类</summary>
        public string Category { get; set; } = string.Empty;

        /// <summary>缓存键</summary>
        public string CacheKey { get; set; } = string.Empty;

        /// <summary>当前节点索引（从0开始）</summary>
        public int Index { get; set; }

        /// <summary>同类型节点总数</summary>
        public int Total { get; set; }
    }
}

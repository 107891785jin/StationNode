using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Extensions;
using Samsun.SGamma.StationNode.Features.DebugLog.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.DebugLog
{
    /// <summary>
    /// 调试日志节点执行语句，负责调试日志的生成与写入。
    /// 执行流程：解析上下文 → 读取文本变量 → 构建日志内容 → 写入调试日志 → 分配输出
    /// 多个调试节点按流程名分组，首节点输出Start，末节点输出End
    /// </summary>
    internal class DebugLogNodeStatement : BaseStatement
    {
        private DebugLogNode AlgElementNode { get; set; }
        private StringBuilder outputMessage = new StringBuilder();
        private IWorkflowDesigner _workflowDesigner;

        /// <summary>缓存的执行上下文</summary>
        private DebugContext _cachedContext;

        public DebugLogNodeStatement(DebugLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            ResolveCachedContext();
        }

        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

        /// <summary>
        /// 执行入口
        /// </summary>
        public override ExecutionResult Run()
        {
            var re = InnerRun();
            try
            {
                if (re.IsSuccess())
                {
                    SetResultOK();
                    Assign(1, new SwTextVariableValue("成功！"));
                }
                else
                {
                    SetResultNG();
                    Assign(1, new SwTextVariableValue("错误：执行失败！"));
                }
            }
            catch (Exception ex)
            {
                SetResultNG();
                Assign(1, new SwTextVariableValue("错误：执行异常！" + ex.Message));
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
                    LogHelper.Debug("调试日志节点参数为空");
                    return ExecutionResult.Error;
                }

                // 检查是否启用调试日志打印
                if (StartUp.ParamModel != null && !StartUp.ParamModel.DebugLogEnabled)
                {
                    outputMessage.Clear();
                    AssignOutputs(string.Empty);
                    return ExecutionResult.Success;
                }

                var ctx = _cachedContext ?? new DebugContext { FlowName = "默认流程", CacheKey = "默认流程", Index = 0, Total = 1 };
                var now = DateTime.Now;

                // 读取引用的文本变量内容
                string textContent = ResolveTextContent();

                // 构建日志条目
                var entries = BuildLogEntries(ctx, textContent, now);

                // 提交日志写入（根据节点的异步写入参数选择写入方式）
                bool asyncWrite = AlgElementNode.Inputs?.IsAsync ?? true;
                SubmitLogWrite(ctx, entries, asyncWrite);

                // 分配输出
                AssignOutputs(textContent);

                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                SetResultNG($"执行异常: " + ex.Message);
                Assign(1, new SwTextVariableValue("错误：执行异常！" + ex.Message));
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 上下文解析

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（流程名、节点索引、总数等）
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
                string flowName = string.IsNullOrWhiteSpace(taskTreeName) ? "默认流程" : taskTreeName.Replace("<", "《").Replace(">", "》");

                var indexResult = CalculateIndexAndTotal(dynamicTree);

                _cachedContext = new DebugContext
                {
                    FlowName = flowName,
                    CacheKey = flowName,
                    Index = indexResult.Index,
                    Total = indexResult.Total
                };
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"调试日志节点解析上下文失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 前序遍历任务树，统计同流程的 DebugLogNode 节点，返回当前节点的次序索引与总节点数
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
                    if (r is DebugLogNode)
                    {
                        if (ReferenceEquals(r, currentNode))
                            foundIndex = count;
                        count++;
                    }
                }

                return true;
            }));

            int index = foundIndex >= 0 ? foundIndex : 0;
            return (index, count);
        }

        /// <summary>
        /// 读取已选文本类型变量的值作为日志内容
        /// </summary>
        private string ResolveTextContent()
        {
            var input = AlgElementNode.InputDefines[0];
            var textKey = input.RefId;
            // 未引用变量时，回退到直接输入的默认值
            if (string.IsNullOrEmpty(textKey))
                return input.DefaultValue?.ToString() ?? string.Empty;
            return VariableHelper.ResolveTextVariableValue(textKey, Cancellation, "调试日志读取文本变量失败");
        }

        #endregion

        #region 日志内容构建

        /// <summary>
        /// 构建调试日志条目：首节点输出Start，每个节点输出名称+引用内容，末节点输出End
        /// </summary>
        private List<LogEntry> BuildLogEntries(DebugContext ctx, string textContent, DateTime now)
        {
            var entries = new List<LogEntry>();

            // 第一个节点：输出 Start
            if (ctx.Index == 0)
            {
                entries.Add(new LogEntry
                {
                    TimeValue = now,
                    Content = "\n\n\n-----Start",
                    SkipTimeStamp = false
                });
            }

            // 当前节点：输出节点名称 + 引用内容
            string nodeName = AlgElementNode.Name ?? string.Empty;
            string nodeContent = string.IsNullOrWhiteSpace(textContent)
                ? $"{{{nodeName}}}"
                : $"{{{nodeName}}}（{textContent}）";

            entries.Add(new LogEntry
            {
                TimeValue = now,
                Content = nodeContent,
                SkipTimeStamp = false
            });

            // 最后一个节点：输出 End
            if (ctx.Index == ctx.Total - 1)
            {
                entries.Add(new LogEntry
                {
                    TimeValue = now,
                    Content = "-----End",
                    SkipTimeStamp = false
                });
            }

            return entries;
        }

        #endregion

        #region 日志写入与输出分配

        /// <summary>
        /// 提交调试日志写入请求（根据异步选项选择写入方式）
        /// </summary>
        private void SubmitLogWrite(DebugContext ctx, List<LogEntry> entries, bool asyncWrite)
        {
            if (entries.Count == 0)
                return;

            var request = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = "调试",
                LogType = LogTypeNames.DebugLog,
                DetectionName = ctx.FlowName,
                Entries = entries
            };

            if (asyncWrite)
            {
                LogWriteManager.Instance.EnqueueTextLogWrite(request);
            }
            else
            {
                // 同步写入：直接执行写入任务，避免崩溃时日志丢失
                LogWriteManager.Instance.WriteTextLogSync(request);
            }
        }

        /// <summary>
        /// 分配节点输出变量：执行状态、返回信息
        /// </summary>
        private void AssignOutputs(string logContent)
        {
            outputMessage.Clear();
            outputMessage.Append(logContent);
            Assign(2, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

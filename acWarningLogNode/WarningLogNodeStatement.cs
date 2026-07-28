using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Extensions;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 警告日志节点执行语句，负责警告日志的生成与写入。
    /// 执行流程：解析上下文 → 读取文本变量 → 构建日志内容 → 写入警告日志 → 分配输出
    /// 日志类型：警告日志
    /// 模板：触发异常
    /// </summary>
    internal class WarningLogNodeStatement : BaseStatement
    {
        private WarningLogNode AlgElementNode { get; set; }
        private CancellationTokenSource cancellation = new CancellationTokenSource();
        private StringBuilder outputMessage = new StringBuilder();

        public WarningLogNodeStatement(WarningLogNode elementNode) : base(elementNode)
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
        /// 核心执行逻辑：解析工位 → 读取文本变量 → 构建日志内容 → 写入警告日志
        /// </summary>
        internal ExecutionResult InnerRun()
        {
            try
            {
                // 1. 校验输入
                if (AlgElementNode.Inputs == null)
                {
                    LogHelper.Debug("警告日志节点参数为空");
                    return ExecutionResult.Error;
                }

                // 2. 解析工位名称
                var (stationName, _) = ResolveStationAndTaskTreeName();

                // 清空输出缓存
                outputMessage.Clear();

                // 3. 读取文本变量内容
                string textContent = ResolveTextContent();

                // 4. 构建日志内容
                string logContent = BuildLogContent(textContent);

                // 5. 提交日志写入
                SubmitLogWrite(stationName, logContent);

                // 6. 分配输出
                AssignOutputs(logContent);

                return ExecutionResult.Success;
            }
            catch (System.Exception ex)
            {
                SetResultNG($"执行异常: {ex.Message}");
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 上下文解析

        /// <summary>
        /// 从任务树中解析工位名称
        /// </summary>
        private (string stationName, string taskTreeName) ResolveStationAndTaskTreeName()
        {
            try
            {
                var workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                dynamic taskTree = workflowDesigner.GetTaskTree(ElementNode);
                string taskTreeName = taskTree?.Data?.Name ?? string.Empty;

                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault() ?? "默认工位";

                return (stationName, taskTreeName);
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"警告日志解析工位失败: {ex.Message}");
                return ("默认工位", string.Empty);
            }
        }

        /// <summary>
        /// 读取已选文本类型变量的值作为日志内容
        /// 支持：全局变量、系统变量、节点输出变量
        /// </summary>
        private string ResolveTextContent()
        {
            var textKey = AlgElementNode.Inputs?.Textkey;
            if (string.IsNullOrEmpty(textKey))
                return string.Empty;

            try
            {
                IVariableScope variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
                
                // 1. 尝试全局变量
                var globalVbManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var globalVb = globalVbManager.Get(textKey);
                if (globalVb != null)
                {
                    var value = variableScope.WaitVariable(globalVb).ToString();
                    return  value ?? string.Empty ;
                }

                // 2. 尝试系统变量
                var systemVbManager = ContainerBuilderHelper.Resolve<ISystemVariableManager>();
                var systemVb = systemVbManager.GetVariableDefineById(textKey);
                if (systemVb != null)
                {
                    var value = variableScope.WaitVariable(systemVb).ToString();
                    return value ?? string.Empty;
                }

                // 3. 尝试节点输出变量
                var designer = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
                var elementNode = designer.GetVariableElementNode(textKey);
                if (elementNode != null)
                {
                    var outputs = elementNode.GetOutputs();
                    var targetOutput = outputs?.FirstOrDefault(o => o.Id == textKey);
                    if (targetOutput != null)
                    {
                        var textValue = (variableScope.WaitVariable(cancellation, targetOutput, 50) as SwTextVariableValue)?.Result;
                        return textValue ?? string.Empty;
                    }
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Warning($"警告日志读取文本变量失败: Key={textKey}, {ex.Message}");
            }

            return string.Empty;
        }

        #endregion

        #region 日志内容构建

        /// <summary>
        /// 构建警告日志内容：
        /// 未引用文本变量时默认打印「触发异常」
        /// 引用文本变量时打印文本内容本身
        /// </summary>
        private string BuildLogContent(string textContent)
        {
            var sequence = LogElementNodeHelper.GetWarningLogTemplateSequence();
            string defaultContent = sequence[0].GetChineseName();

            // 引用了文本变量且内容非空时，打印文本内容；否则打印默认模板
            string logContent = !string.IsNullOrWhiteSpace(textContent) ? textContent : defaultContent;

            // 同步节点名称
            //if (AlgElementNode.Name != logContent)
            //    AlgElementNode.Name = logContent;

            return logContent;
        }

        #endregion

        #region 日志写入与输出分配

        /// <summary>
        /// 提交警告日志写入请求
        /// </summary>
        private void SubmitLogWrite(string stationName, string logContent)
        {
            LogHelper.Debug($"写入警告日志内容: {logContent}");

            var logTime = System.DateTime.Now;
            var entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = logTime, Content = $"\n{logContent}" }
            };

            var logRequest = new LogWriteRequest
            {
                OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                StationName = stationName,
                LogType = "警告日志",
                Entries = entries
            };
            LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
        }

        /// <summary>
        /// 分配节点输出变量：执行状态、输出文本
        /// </summary>
        private void AssignOutputs(string logContent)
        {
            outputMessage.Append(logContent);
            Assign(1, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

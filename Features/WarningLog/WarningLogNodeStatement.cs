using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Extensions;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using Samsun.SGamma.Language;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.WarningLog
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
        private StringBuilder outputMessage = new StringBuilder();
        private string taskTreeName = "默认流程";

        public WarningLogNodeStatement(WarningLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            var workflowDesigner = SdkServices.WorkflowDesigner;
            BoTree<AElementNode> taskTree = workflowDesigner.GetTaskTree(ElementNode);
            taskTreeName = taskTree?.Data?.Name ?? string.Empty;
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
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
                Assign(1, new SwTextVariableValue("错误：执行异常！".ToLanguage() + ex.Message));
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
            catch (Exception ex)
            {
                SetResultNG("执行异常:".ToLanguage() + ex.Message);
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
                string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault() ?? "默认工位";

                return (stationName, taskTreeName);
            }
            catch (Exception ex)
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
            var input = AlgElementNode.InputDefines[0];
            var textKey = input.RefId;
            // 未引用变量时，回退到直接输入的默认值
            if (string.IsNullOrEmpty(textKey))
                return input.DefaultValue?.ToString() ?? string.Empty;
            return VariableHelper.ResolveTextVariableValue(textKey, Cancellation, "警告日志读取文本变量失败");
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
            // 引用了文本变量且内容非空时，打印文本内容；否则打印默认模板
            string logContent = !string.IsNullOrWhiteSpace(textContent) ? textContent : string.Empty;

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

            var logTime = DateTime.Now;
            var entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = logTime, Content = $"\n{logContent}" }
            };

            var logRequest = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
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
            Assign(2, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

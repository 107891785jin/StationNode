using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Extensions;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Common;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HandyControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.ExceptionLog
{
    /// <summary>
    /// 异常日志节点执行语句，负责异常日志的生成与写入。
    /// 执行流程：解析上下文 → 计算节点次序 → 选择模板 → 构建打印内容 → 写入异常日志 → 分配输出
    /// 日志类型：异常日志
    /// 模板序列：（开始信号3）→（开始信号4）→（虚拟码异常）→（结束信号3）→（结束信号4）→（连续触发异常）→（触发异常）→（汇总异常）→（Mes异常）→（分档异常）→（输出异常）
    /// 触发异常/连续触发异常/汇总异常/Mes异常/分档异常/输出异常 模板会追加引用的异常信息文本
    /// </summary>
    internal class ExceptionLogNodeStatement : BaseStatement
    {
        private ExceptionLogNode AlgElementNode { get; set; }
        private StringBuilder outputMessage = new StringBuilder();
        private IWorkflowDesigner _workflowDesigner;
        private string _cachedStationName;

        public ExceptionLogNodeStatement(ExceptionLogNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（工位名、流程类型、节点次序等），避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                BoTree<AElementNode> taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                var ident = NodeIdentifier.Resolve(taskTree, ElementNode);
                if (ident == null)
                    return;

                _cachedStationName = ident.StationName ?? "默认工位";
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"异常日志节点解析上下文失败: {ex.Message}");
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
                SetResultNG();
                Assign(1, new SwTextVariableValue("执行异常:".ToLanguage() + ex.Message));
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
                // 1. 校验输入
                if (AlgElementNode.Inputs == null)
                {
                    LogHelper.Debug("异常日志节点参数为空");
                    return ExecutionResult.Error;
                }

                // 清空输出缓存
                outputMessage.Clear();

                // 2. 使用构造时缓存的工位名与流程类型
                string stationName = _cachedStationName ?? "默认工位";

                // 3. 构建日志内容
                string logContent = BuildLogContent();

                TipExtension.Error($"{logContent}");

                // 4. 提交日志写入
                SubmitLogWrite(stationName, logContent);

                // 5. 分配输出
                AssignOutputs(logContent);

                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                SetResultNG();
                Assign(1, new SwTextVariableValue("执行异常:".ToLanguage() + ex.Message));
                LogHelper.Error($"节点[{AlgElementNode?.Name}]执行失败", ex);
                return ExecutionResult.Error;
            }
        }

        #region 日志内容构建

        /// <summary>
        /// 构建异常日志内容
        ///    引用文本变量时，将文本内容以中文括号包裹追加到基础内容后
        /// </summary>
        private string BuildLogContent()
        {
            string logContent;

            string exceptionInfo = ResolveExceptionInfo();
            logContent = string.IsNullOrWhiteSpace(exceptionInfo)
                ? string.Empty
                : exceptionInfo;

            return logContent;
        }

        /// <summary>
        /// 读取已选文本类型变量的值作为异常信息
        /// 支持：全局变量、系统变量、节点输出变量
        /// </summary>
        private string ResolveExceptionInfo()
        {
            var infoKey = AlgElementNode.InputDefines[0].RefId;
            if (string.IsNullOrEmpty(infoKey))
            {
                return AlgElementNode.InputDefines[0].DefaultValue.ToString();
            }
            return VariableHelper.ResolveTextVariableValue(infoKey, Cancellation, "异常日志读取异常信息变量失败");
        }

        #endregion

        #region 日志写入与输出分配

        /// <summary>
        /// 提交异常日志写入请求
        /// </summary>
        private void SubmitLogWrite(string stationName, string logContent)
        {
            LogHelper.Debug($"写入异常日志内容: {logContent}");

            var logTime = DateTime.Now;
            var entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = logTime, Content = $"\n{logContent}" }
            };

            var logRequest = new LogWriteRequest
            {
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                StationName = stationName,
                LogType = "异常日志",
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
            Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
            Assign(2, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

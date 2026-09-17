using Samsun.SGamma.Common;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using System;
using System.ComponentModel.Design;
using System.Text;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.ResetProcess
{
    /// <summary>
    /// 复位流程节点执行语句。
    /// 根据填写的流程名称（#分隔），对匹配的流程执行 SkipOnce（漏触发或多触发复位）。
    /// </summary>
    internal class ResetProcessNodeStatement : BaseStatement
    {
        private ResetProcessNode AlgElementNode { get; set; }

        private IWorkflowDesigner _workflowDesigner;
        private IRunner _runner;
        private List<(string, string)> _taskNameAndIds;

        public ResetProcessNodeStatement(ResetProcessNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _runner = SdkServices.Runner;
            AlgElementNode.Inputs.LoadProcessItems(VariableHelper.GetCurrentStationName(AlgElementNode));
            _taskNameAndIds = _workflowDesigner?.GetTaskNameAndIds();
        }

        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

        public override ExecutionResult Run()
        {
            var outputMessage = new StringBuilder();

            try
            {
                if (_workflowDesigner == null || _runner == null)
                {
                    SetResultNG("无法获取工作流引擎".ToLanguage());
                    Assign(1, new SwTextVariableValue("错误：无法获取工作流引擎！".ToLanguage()));
                    return ExecutionResult.Error;
                }

                var vm = AlgElementNode.Inputs;
                if (vm == null || string.IsNullOrWhiteSpace(vm.ProcessName))
                {
                    SetResultNG("未填写要复位的流程".ToLanguage());
                    Assign(1, new SwTextVariableValue("错误：未填写要复位的流程！".ToLanguage()));
                    return ExecutionResult.Error;
                }

                string[] processnames = vm.ProcessName.Split('#');

                var resetList = new StringBuilder();

                foreach (var processname in processnames)
                {
                    if (string.IsNullOrWhiteSpace(processname))
                        continue;

                    string trimmedName = processname.Trim();
                    resetList.Append(trimmedName).Append("   ");

                    bool isFindTask = false;
                    foreach (var tasknameandid in _taskNameAndIds)
                    {
                        if (tasknameandid.Item1 == trimmedName)
                        {
                            _runner.SkipOnce(tasknameandid.Item2, "漏触发或多触发".ToLanguage());

                            SubmitLogWrite(LogElementNodeHelper.GetStationSegments(tasknameandid.Item2).FirstOrDefault(), $"复位流程: {trimmedName}");

                            isFindTask = true;
                        }
                    }

                    if (!isFindTask)
                    {
                        LogHelper.Warning($"复位流程节点未找到流程: {trimmedName}");
                    }
                }

                LogHelper.Debug($"复位流程节点已复位流程: {resetList}");

                // 输出：返回信息=索引1(成功"成功！")、复位的流程=索引2
                Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                Assign(2, new SwTextVariableValue(resetList.ToString()));
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("复位流程节点执行异常", ex);
                SetResultNG($"执行异常: ".ToLanguage()+ ex.Message);
                Assign(1, new SwTextVariableValue($"错误：执行异常: {ex.Message}！"));
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 提交警告日志写入请求
        /// </summary>
        private void SubmitLogWrite(string stationName, string logContent)
        {
            LogHelper.Debug($"写入警告日志内容: {logContent}");

            var logTime = DateTime.Now;
            var entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = logTime, Content = $"{logContent}" }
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

    }
}

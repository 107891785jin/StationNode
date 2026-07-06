using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using Samsun.SGamma.FlowTools.LogElementNode.Extensions;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 流程日志节点执行语句，负责流程日志的生成与写入。
    /// 执行流程：解析上下文 → 构建日志内容 → 处理流程特定逻辑 → 写入日志 → 分配输出
    /// </summary>
    internal class PorcessLogNodeStatement : BaseStatement
    {
        private PorcessLogNode AlgElementNode { get; set; }
        private CancellationTokenSource cancellation = new CancellationTokenSource();
        private StringBuilder outputMessage = new StringBuilder();
        private int triggeredState;

        public PorcessLogNodeStatement(PorcessLogNode elementNode) : base(elementNode)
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
            catch (Exception)
            {
                return ExecutionResult.Error;
            }
            return re;
        }

        /// <summary>
        /// 核心执行逻辑，按步骤协调各子模块完成日志生成与写入
        /// </summary>
        internal ExecutionResult InnerRun()
        {
            try
            {
                // 1. 初始化与校验
                ResetState();
                if (!TryValidateInputs(out var variableScope, out var taskTree, out var config))
                    return ExecutionResult.Error;

                // 2. 解析流程上下文
                var context = BuildProcessContext(taskTree);
                if (context == null)
                    return ExecutionResult.Error;

                // 3. 处理流程特定逻辑（设置触发状态、追加多触发/漏触发信息）
                ProcessFlowSpecificLogic(context, variableScope, taskTree);

                // 4. 构建日志内容与时间
                var logContent = BuildLogContent(context, config);
                var logTime = DetermineLogTime(context);

                // 5. 提交日志写入并分配输出（检测流程序列为空时跳过）
                if (!string.IsNullOrWhiteSpace(logContent))
                {
                    SubmitLogWrite(context, logContent, logTime, config);
                }
                AssignOutputs();

                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("日志节点执行异常", ex);
                return ExecutionResult.Error;
            }
        }

        #region 初始化与校验

        /// <summary>
        /// 重置输出状态，每次执行前调用
        /// </summary>
        private void ResetState()
        {
            outputMessage.Clear();
            triggeredState = 1;
        }

        /// <summary>
        /// 校验输入参数并获取执行依赖（变量作用域、任务树）
        /// </summary>
        /// <returns>校验通过返回 true，否则返回 false</returns>
        private bool TryValidateInputs(out IVariableScope variableScope, out object taskTree, out IConfig config)
        {
            variableScope = null;
            taskTree = null;
            config = null;

            if (AlgElementNode.Inputs == null)
            {
                LogHelper.Debug("参数为空");
                return false;
            }

            variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
            var workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            taskTree = workflowDesigner.GetTaskTree(ElementNode);
            config = ContainerBuilderHelper.Resolve<IConfig>();

            return taskTree != null;
        }

        #endregion

        #region 流程上下文

        /// <summary>
        /// 流程上下文，封装流程执行过程中解析出的共享信息
        /// </summary>
        private class ProcessContext
        {
            /// <summary>工位名称</summary>
            public string StationName { get; set; }

            /// <summary>相机信息（如 "相机1"），仅检测流程有值</summary>
            public string CameraInfo { get; set; }

            /// <summary>流程类型</summary>
            public ProcessType ProcessType { get; set; }

            /// <summary>当前节点在同类型节点中的次序索引</summary>
            public int CurrentIndex { get; set; }

            /// <summary>任务树名称</summary>
            public string TaskTreeName { get; set; }
        }

        /// <summary>
        /// 从任务树中解析流程上下文：工位名称、相机信息、流程类型、节点次序
        /// </summary>
        private ProcessContext BuildProcessContext(object taskTreeObj)
        {
            // 使用动态方式访问 taskTree.Data.Name 和 taskTree.Preorder
            // 由于 taskTree 类型来自 SDK，这里通过反射或 dynamic 简化访问
            dynamic taskTree = taskTreeObj;
            string taskTreeName = taskTree.Data.Name;

            // 提取工位名称：[xxx工位]流程名
            string stationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();

            // 提取相机信息：<相机x> 仅检测流程存在
            string cameraInfo = LogElementNodeHelper.GetCameraInfo(taskTreeName);

            // 识别流程类型
            var processType = LogElementNodeHelper.GetProcessTypeByContains(taskTreeName);
            if (processType == null)
            {
                LogHelper.Debug($"无法识别的流程类型: {taskTreeName}");
                return null;
            }
            LogHelper.Debug($"识别到流程类型: {processType.Value}, 任务树名称: {taskTreeName}");

            // 计算当前节点在同类型节点中的次序
            int currentIndex = CalculateCurrentIndex(taskTree);

            return new ProcessContext
            {
                StationName = stationName,
                CameraInfo = cameraInfo,
                ProcessType = processType.Value,
                CurrentIndex = currentIndex,
                TaskTreeName = taskTreeName
            };
        }

        /// <summary>
        /// 前序遍历任务树，统计同类型节点数量并确定当前节点的次序索引
        /// </summary>
        private int CalculateCurrentIndex(dynamic taskTree)
        {
            var sameTypeNodes = new List<AElementNode>();
            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (!string.IsNullOrWhiteSpace(AlgElementNode.NodeType) && r.NodeType == AlgElementNode.NodeType)
                    sameTypeNodes.Add(r);

                return true;
            }));

            int index = sameTypeNodes.IndexOf(ElementNode);
            if (index < 0)
                index = 0;

            LogHelper.Debug($"同类型节点数量: {sameTypeNodes.Count}, 当前节点索引: {index}");
            return index;
        }

        #endregion

        #region 日志内容构建

        /// <summary>
        /// 根据流程类型和节点次序构建日志内容，包括模板选取、相机信息替换、虚拟码追加
        /// </summary>
        private string BuildLogContent(ProcessContext context, IConfig config)
        {
            var sequence = LogElementNodeHelper.GetLogTemplateSequence(context.ProcessType);
            LogHelper.Debug($"流程模板序列长度: {sequence.Count}, 当前索引: {context.CurrentIndex}");

            if (sequence.Count == 0)
                return string.Empty;

            int index = context.CurrentIndex;
            if (index >= sequence.Count)
                index = sequence.Count - 1;

            var logContent = sequence[index].GetChineseName();

            // 同步节点名称
            if (AlgElementNode.Name != logContent)
                AlgElementNode.Name = logContent.Trim();

            // 开始流程第3步：追加虚拟码信息
            if (context.ProcessType == ProcessType.Start && index == 2)
            {
                var virtualCodes = LogElementNodeHelper.ExtractVirtualCodesFromGlobalVariables(context.StationName);
                if (virtualCodes.Any())
                {
                    logContent += $"（虚拟码：{string.Join("、", virtualCodes)}）";
                }
            }

            // 结束流程第2步：追加触发状态（triggeredState 已在 ProcessFlowSpecificLogic 中确定）
            if (context.ProcessType == ProcessType.End && index == 1)
            {
                string stateDesc = triggeredState switch
                {
                    1 => "正常",
                    2 => "多触发",
                    3 => "漏触发",
                    _ => "未知状态"
                };
                logContent += $"（触发状态：{stateDesc}）";
                outputMessage.Append(logContent);
            }
            else
            {
                //构建输出消息（触发异常输出消息在ProcessFlowSpecificLogic已构建）
                outputMessage.Append(logContent);
            }

            return logContent;
        }

        /// <summary>
        /// 确定日志写入时间，检测流程的触发时间已由检测日志节点独立采集，此处统一取当前时间
        /// </summary>
        private DateTime DetermineLogTime(ProcessContext context)
        {
            return DateTime.Now;
        }

        private DateTime CollectNearestImageReceiveTime(IVariableScope variableScope, dynamic taskTree)
        {
            // 查找 AlgElementNode 前面第一个图像采集节点
            var firstSourceNode = taskTree.FindPreorder(new Func<AElementNode, bool>(node =>
            {
                // 走到目标节点，停止查找
                if (ReferenceEquals(node, AlgElementNode))
                    return false;
                // 匹配图像节点则返回当前节点
                return (node.NodeType == "ReceiveImageElementNode" || node.NodeType == "CameraElementNode") && node.IsEnable;
            }));

            if (firstSourceNode != null)
            {
                var outputs = firstSourceNode.GetOutputs();
                DateTime currentTime = (variableScope.WaitVariable(cancellation, outputs.LastOrDefault(), 50) as SwDatetimeValue)?.Result ?? DateTime.Now;
                return currentTime;
            }
            return DateTime.MaxValue;
        }

        #endregion

        #region 输出消息构建

        /// <summary>
        /// 处理流程特定逻辑：
        /// - 结束流程：遍历图像取消节点，统计多触发/漏触发数量及触发状态
        /// </summary>
        private void ProcessFlowSpecificLogic(ProcessContext context, IVariableScope variableScope, dynamic taskTree)
        {
            if (context.ProcessType == ProcessType.End && context.CurrentIndex == 1)
            {
                ProcessEndFlowImageCapture(variableScope, taskTree);
            }
        }

        /// <summary>
        /// 结束流程处理：遍历图像取消节点，统计多触发/漏触发数量及触发状态
        /// </summary>
        private void ProcessEndFlowImageCapture(IVariableScope variableScope, dynamic taskTree)
        {
            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (ReferenceEquals(r, AlgElementNode))
                    return false;

                if (r.NodeType == "ImageCaptureCancel" && r.IsEnable)
                {
                    var outputs = r.GetOutputs();
                    var name = r.Name;

                    var cancelNum = (variableScope.WaitVariable(cancellation, outputs[1], 50) as SwNumberVariableValue)?.Result ?? -9999; // 取消拍照数量
                    var cacheNum = (variableScope.WaitVariable(cancellation, outputs[2], 50) as SwNumberVariableValue)?.Result ?? -9999;  // 相机缓存数量
                    var imageStatus = (variableScope.WaitVariable(cancellation, outputs[3], 50) as SwNumberVariableValue)?.Result ?? -9999; // 触发状态 1正常 2多触发 3漏触发

                    triggeredState = (int)imageStatus;

                    if (cancelNum > 0)
                        outputMessage.Append($"{name}多触发数量：{cancelNum}）");

                    if (cacheNum > 0)
                        outputMessage.Append($"{name}漏触发数量：{cacheNum}）");
                }
                return true;
            }));
        }

        #endregion

        #region 日志写入与输出分配

        /// <summary>
        /// 构建日志写入请求并提交到后台写入管理器
        /// 特殊模式（量测/调试/复位）从全局变量获取所有工位，单独写入每个工位
        /// </summary>
        private void SubmitLogWrite(ProcessContext context, string logContent, DateTime logTime, IConfig config)
        {
            LogHelper.Debug($"写入日志内容: {logContent}");

            // 量测/调试/复位模式：从全局变量获取所有工位单独写入
            var isSpecialMode = context.ProcessType == ProcessType.MeasurementMode ||
                                context.ProcessType == ProcessType.DebuggingMode ||
                                context.ProcessType == ProcessType.Reset;

            var entries = new List<LogEntry>();

            // 开始流程第1步（StartMark）：追加SG保存和Ai保存信息（不带时间戳）
            if (context.ProcessType == ProcessType.Start && context.CurrentIndex == 0)
            {
                entries.Add(new LogEntry { TimeValue = logTime, Content = logContent });

                var enableOriginalImageSave = config != null && !config.ReadConfig<bool>("数据保存", "禁用图像(原图)保存");
                var enableScreenshotSave = config != null && !config.ReadConfig<bool>("数据保存", "禁用图像(截图)保存");
                var enable3DImageSave = config != null && config.ReadConfig<bool>("数据保存", "启用3D图像保存");
                var enableAIOriginalImageSave = config != null && config.ReadConfig<bool>("数据保存", "AI 原图存图");
                var enableAIResultImageSave = config != null && config.ReadConfig<bool>("数据保存", "AI 结果存图");
                var enableDefectSave = config != null && config.ReadConfig<bool>("数据保存", "缺陷存储");

                entries.Add(new LogEntry
                {
                    TimeValue = logTime,
                    Content = $"\t\tSG保存：\t原图{(enableOriginalImageSave ? "√" : "×")}\t截图{(enableScreenshotSave ? "√" : "×")}\t3D图像{(enable3DImageSave ? "√" : "×")}",
                    SkipTimeStamp = true
                });
                entries.Add(new LogEntry
                {
                    TimeValue = logTime,
                    Content = $"\t\tAi保存：\t原图{(enableAIOriginalImageSave ? "√" : "×")}\t结果图{(enableAIResultImageSave ? "√" : "×")}\t缺陷信息{(enableDefectSave ? "√" : "×")}",
                    SkipTimeStamp = true
                });
            }
            else
            {
                entries.Add(new LogEntry { TimeValue = logTime, Content = logContent });
            }

            if (isSpecialMode)
            {
                // 特殊模式：从全局变量获取所有工位，单独写入每个工位
                var stationNames = LogElementNodeHelper.GetAllStationNamesFromGlobalVariables();
                foreach (var station in stationNames)
                {
                    var logRequest = new LogWriteRequest
                    {
                        OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                        StationName = station,
                        LogType = "流程日志",
                        Entries = entries
                    };
                    LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
                }
            }
            else
            {
                var logRequest = new LogWriteRequest
                {
                    OutputRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志",
                    StationName = context.StationName ?? "默认工位",
                    LogType = "流程日志",
                    Entries = entries
                };
                LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
            }
        }

        /// <summary>
        /// 分配节点输出变量：执行状态、触发状态、输出文本
        /// </summary>
        private void AssignOutputs()
        {
            Assign(1, new SwBooleanVariableValue(triggeredState == 1 ? true : false));
            Assign(2, new SwTextVariableValue(outputMessage.ToString()));
        }

        #endregion
    }
}

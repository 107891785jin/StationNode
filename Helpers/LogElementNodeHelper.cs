using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Samsun.SGamma.FlowTools.LogElementNode.Helpers
{
    /// <summary>
    /// 日志元素节点辅助方法，提供流程命名解析、流程类型识别、模板序列获取等能力
    /// </summary>
    public static class LogElementNodeHelper
    {
        #region 流程命名解析

        /// <summary>
        /// 从文本中提取中括号内的工位名称
        /// 命名规范：[xxx工位] 流程日志 10时.txt
        /// </summary>
        /// <param name="source">原始字符串，如任务树名称</param>
        /// <returns>中括号内的工位名称列表，未找到返回空列表</returns>
        public static List<string> GetStationSegments(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return new List<string>();

            var matches = Regex.Matches(source, @"\[([^\]]+)\]");
            if (matches.Count == 0)
                return new List<string>();

            var results = new List<string>();

            if (matches.Count == 1)
            {
                // 仅一个中括号：直接取内容
                var content = matches[0].Groups[1].Value.Trim();
                if (!string.IsNullOrWhiteSpace(content))
                    results.Add(content);
            }
            else
            {
                // 多个中括号：优先取包含"工位"关键字的内容
                foreach (Match match in matches)
                {
                    var content = match.Groups[1].Value.Trim();
                    if (!string.IsNullOrWhiteSpace(content) && content.Contains("工位"))
                    {
                        results.Add(content);
                        break;
                    }
                }
            }

            return results;
        }

        /// <summary>
        /// 从文本中提取尖括号内的相机信息
        /// 命名规范：[xxx工位]<相机1>检测
        /// </summary>
        /// <param name="source">原始字符串，如任务树名称</param>
        /// <returns>相机信息（如 "相机1"），未找到返回 null</returns>
        public static string? GetCameraInfo(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return null;

            var match = Regex.Match(source, @"<([^>]+)>");
            return match.Success ? match.Groups[1].Value.Trim() : null;
        }

        /// <summary>
        /// 从任务树名称提取检测名称（尖括号内容）
        /// 命名规范：[xxx工位]&lt;检测1&gt; → "检测1"
        /// 用于检测日志节点的子目录命名与事件归集
        /// </summary>
        /// <param name="taskTreeName">任务树名称</param>
        /// <returns>检测名称，未找到返回空字符串</returns>
        public static string GetDetectionName(string taskTreeName)
        {
            return GetCameraInfo(taskTreeName) ?? string.Empty;
        }

        /// <summary>
        /// 判断任务树是否为检测流程（名称包含"检测"关键字）
        /// </summary>
        public static bool IsDetectionProcess(string taskTreeName)
        {
            if (string.IsNullOrWhiteSpace(taskTreeName))
                return false;

            return taskTreeName.Contains("检测".ToLanguage());
        }

        /// <summary>
        /// 按非中文/字母/数字分割文本
        /// </summary>
        public static List<string> SplitByNonWord(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return new List<string>();

            string[] parts = Regex.Split(source, @"[^\u4e00-\u9fa5a-zA-Z0-9]");
            return parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        }

        #endregion

        #region 流程类型识别

        /// <summary>
        /// 从任务树名称中识别流程类型，按优先级匹配第一个命中的类型
        /// </summary>
        /// <param name="taskTreeName">任务树名称</param>
        /// <returns>匹配的流程类型，无匹配返回 null</returns>
        public static ProcessType? GetProcessTypeByContains(string taskTreeName)
        {
            if (string.IsNullOrWhiteSpace(taskTreeName))
                return null;

            var lowerName = taskTreeName.ToLower();

            if (lowerName.Contains("开始信号".ToLanguage()))
                return ProcessType.Start;
            if (lowerName.Contains("检测".ToLanguage()))
                return ProcessType.Detect;
            if (lowerName.Contains("结束信号".ToLanguage()))
                return ProcessType.End;
            if (lowerName.Contains("初始化".ToLanguage()))
                return ProcessType.MeasurementMode;
            if (lowerName.Contains("结束".ToLanguage()))
                return ProcessType.DebuggingMode;
            if (lowerName.Contains("复位".ToLanguage()))
                return ProcessType.Reset;

            return null;
        }

        #endregion

        #region 日志模板序列

        /// <summary>
        /// 根据流程类型获取对应的日志模板内容顺序列表
        /// 列表顺序对应同类型节点在任务树中的前序遍历次序
        /// </summary>
        public static List<LogTemplateContent> GetLogTemplateSequence(ProcessType processType)
        {
            return processType switch
            {
                ProcessType.Start => new List<LogTemplateContent>
                {
                    LogTemplateContent.StartMark,
                    LogTemplateContent.ReceiveStartSignal,
                    LogTemplateContent.ResetStartSignal,
                },
                ProcessType.End => new List<LogTemplateContent>
                {
                    LogTemplateContent.ReceiveEndSignal,
                    LogTemplateContent.ResetEndSignal,
                    LogTemplateContent.SummaryStart,
                    LogTemplateContent.SummaryEnd,
                    LogTemplateContent.MesStart,
                    LogTemplateContent.MesEnd,
                    LogTemplateContent.GradeStart,
                    LogTemplateContent.GradeEnd,
                    LogTemplateContent.EndMark,
                },
                ProcessType.Detect => new List<LogTemplateContent>(),
                ProcessType.MeasurementMode => new List<LogTemplateContent>
                {
                    LogTemplateContent.MeasurementMode,
                },
                ProcessType.DebuggingMode => new List<LogTemplateContent>
                {
                    LogTemplateContent.DebuggingMode,
                },
                ProcessType.Reset => new List<LogTemplateContent>
                {
                    LogTemplateContent.Reset,
                },
                _ => new List<LogTemplateContent>(),
            };
        }

        #endregion

        #region 警告/异常日志模板序列

        /// <summary>
        /// 获取警告日志模板序列（仅一项：触发异常）
        /// </summary>
        public static List<WarningLogTemplateContent> GetWarningLogTemplateSequence()
        {
            return new List<WarningLogTemplateContent>
            {
                WarningLogTemplateContent.TriggerException,
            };
        }

        /// <summary>
        /// 获取异常日志模板序列（全量，按顺序）
        /// 顺序：开始信号3 → 开始信号4 → 结束信号3 → 结束信号4 → 触发异常 → 汇总异常 → Mes异常 → 分档异常
        /// </summary>
        public static List<ExceptionLogTemplateContent> GetExceptionLogTemplateSequence()
        {
            return new List<ExceptionLogTemplateContent>
            {
                ExceptionLogTemplateContent.StartSignal3,
                ExceptionLogTemplateContent.StartSignal4,
                ExceptionLogTemplateContent.EndSignal3,
                ExceptionLogTemplateContent.EndSignal4,
                ExceptionLogTemplateContent.TriggerException,
                ExceptionLogTemplateContent.SummaryException,
                ExceptionLogTemplateContent.MesException,
                ExceptionLogTemplateContent.GradeException,
            };
        }

        /// <summary>
        /// 根据流程类型获取对应的异常日志模板子序列
        /// 开始流程：开始信号3 → 开始信号4
        /// 结束流程：结束信号3 → 结束信号4 → 触发异常 → 汇总异常 → Mes异常 → 分档异常
        /// </summary>
        public static List<ExceptionLogTemplateContent> GetExceptionLogTemplateSequenceByProcessType(ProcessType processType)
        {
            return processType switch
            {
                ProcessType.Start => new List<ExceptionLogTemplateContent>
                {
                    ExceptionLogTemplateContent.StartSignal3,
                    ExceptionLogTemplateContent.StartSignal4,
                },
                ProcessType.End => new List<ExceptionLogTemplateContent>
                {
                    ExceptionLogTemplateContent.EndSignal3,
                    ExceptionLogTemplateContent.EndSignal4,
                    ExceptionLogTemplateContent.TriggerException,
                    ExceptionLogTemplateContent.SummaryException,
                    ExceptionLogTemplateContent.MesException,
                    ExceptionLogTemplateContent.GradeException,
                },
                _ => GetExceptionLogTemplateSequence(),
            };
        }

        /// <summary>
        /// 获取异常日志模板对应的基础打印内容
        /// </summary>
        /// <param name="template">异常模板</param>
        /// <returns>基础打印内容（不含异常信息）</returns>
        public static string GetExceptionLogBaseContent(ExceptionLogTemplateContent template)
        {
            return template switch
            {
                ExceptionLogTemplateContent.StartSignal3 => "错误：重复收到开始信号！",
                ExceptionLogTemplateContent.StartSignal4 => "错误：上一轮还没完毕（仅运行到结束信号），无法执行开始信号！",
                ExceptionLogTemplateContent.EndSignal3 => "错误：本轮没有收到开始信号，无法执行结束信号！",
                ExceptionLogTemplateContent.EndSignal4 => "错误：重复收到结束信号！",
                ExceptionLogTemplateContent.TriggerException => "异常：触发异常！！！",
                ExceptionLogTemplateContent.SummaryException => "错误：汇总异常！",
                ExceptionLogTemplateContent.MesException => "错误：Mes异常！",
                ExceptionLogTemplateContent.GradeException => "错误：分档异常！",
                _ => string.Empty,
            };
        }

        /// <summary>
        /// 获取流程日志模板对应的基础打印内容
        /// </summary>
        /// <param name="template"></param>
        /// <returns></returns>
        public static string GetProcessLogBaseContent(LogTemplateContent template)
        {
            return template switch
            {
                LogTemplateContent.StartMark => "\n\n\n-----Start",
                LogTemplateContent.ReceiveStartSignal => "1 收到开始信号",
                LogTemplateContent.ResetStartSignal => "2 重置开始信号",
                LogTemplateContent.ReceiveEndSignal => "1 收到结束信号",
                LogTemplateContent.ResetEndSignal => "2 重置结束信号",
                LogTemplateContent.SummaryStart => "3 汇总开始",
                LogTemplateContent.SummaryEnd => "4 汇总结束",
                LogTemplateContent.MesStart => "5 Mes开始",
                LogTemplateContent.MesEnd => "6 Mes结束",
                LogTemplateContent.GradeStart => "7 分档开始",
                LogTemplateContent.GradeEnd => "8 分档结束",
                LogTemplateContent.EndMark => "-----End",
                LogTemplateContent.MeasurementMode => "\n\n\n------量测",
                LogTemplateContent.DebuggingMode => "\n\n\n------调试",
                LogTemplateContent.Reset => "\n\n\n------复位",
            };
        }

        /// <summary>
        /// 判断指定异常模板是否需要追加异常信息
        /// </summary>
        public static bool NeedAppendExceptionInfo(ExceptionLogTemplateContent template)
        {
            return true;
            return template == ExceptionLogTemplateContent.TriggerException ||
                   template == ExceptionLogTemplateContent.SummaryException ||
                   template == ExceptionLogTemplateContent.MesException ||
                   template == ExceptionLogTemplateContent.GradeException;
        }

        #endregion

        #region 全局变量提取

        /// <summary>
        /// 从全局变量中提取指定工位的虚拟码，并按虚拟码编号升序排列
        /// </summary>
        /// <param name="stationName">指定工位名称</param>
        /// <returns>当前工位按编号升序后的虚拟码值列表</returns>
        public static List<string> ExtractVirtualCodesFromGlobalVariables(string stationName)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return new List<string>();

            var tempList = new List<(int Num, string Value)>();

            try
            {
                IGlobalVariableManager globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var allGlobalVars = globalVariableManager.GlobalVariableDefines;
                IVariableScope variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();

                foreach (var item in allGlobalVars)
                {
                    if (string.IsNullOrWhiteSpace(item.Name))
                        continue;

                    // 过滤：当前变量不包含目标工位则跳过
                    var stationSegments = GetStationSegments(item.Name);
                    if (!stationSegments.Any(s => s.Trim() == stationName.Trim()))
                        continue;

                    var virtualCodeValue = variableScope.WaitVariable(item).ToString();

                    // 提取虚拟码编号
                    var match = Regex.Match(item.Name, @"虚拟码(\d+)");
                    if (!match.Success || !int.TryParse(match.Groups[1].Value, out int codeNum))
                        continue;

                    tempList.Add((codeNum, virtualCodeValue));
                }

                // 按虚拟码编号升序并提取值
                return tempList.OrderBy(x => x.Num).Select(x => x.Value).ToList();
            }
            catch
            {
            }

            return new List<string>();
        }

        /// <summary>
        /// 从所有全局变量中提取全部工位名称，自动去重
        /// </summary>
        /// <returns>所有不重复的工位名称列表</returns>
        public static List<string> GetAllStationNamesFromGlobalVariables()
        {
            HashSet<string> stationSet = new HashSet<string>();

            try
            {
                IGlobalVariableManager globalVariableManager = ContainerBuilderHelper.Resolve<IGlobalVariableManager>();
                var allGlobalVars = globalVariableManager.GlobalVariableDefines;

                foreach (var item in allGlobalVars)
                {
                    if (string.IsNullOrWhiteSpace(item.Name))
                        continue;

                    var stationSegments = GetStationSegments(item.Name);
                    foreach (var seg in stationSegments)
                    {
                        string station = seg.Trim();
                        if (!string.IsNullOrWhiteSpace(station))
                            stationSet.Add(station);
                    }
                }

                return stationSet.ToList();
            }
            catch
            {
            }

            return new List<string>();
        }

        #endregion
    }
}

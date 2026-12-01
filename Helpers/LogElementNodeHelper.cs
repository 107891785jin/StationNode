using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Samsun.SGamma.SDK.Extensions;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// 日志元素节点辅助方法，提供流程命名解析、流程类型识别、模板序列获取等能力
    /// </summary>
    public static class LogElementNodeHelper
    {
        #region 正则缓存

        private static readonly Regex BracketSegmentPattern = new(@"\[([^\]]+)\]", RegexOptions.Compiled);
        private static readonly Regex AngleBracketPattern = new(@"<([^>]+)>", RegexOptions.Compiled);
        private static readonly Regex NonWordSplitPattern = new(@"[^\u4e00-\u9fa5a-zA-Z0-9]", RegexOptions.Compiled);

        #endregion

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

            var matches = BracketSegmentPattern.Matches(source);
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
                // 多个中括号：优先取包含"工位"关键字的内容（任意语言写法），
                // 全部未命中时回退第一段，避免英文/泰语工位名被直接丢弃
                foreach (Match match in matches)
                {
                    var content = match.Groups[1].Value.Trim();
                    if (!string.IsNullOrWhiteSpace(content) &&
                        FlowNameMatcher.ContainsKeyword(content, FlowNameMatcher.StationKeyword))
                    {
                        results.Add(content);
                        break;
                    }
                }

                if (results.Count == 0)
                {
                    foreach (Match match in matches)
                    {
                        var content = match.Groups[1].Value.Trim();
                        if (!string.IsNullOrWhiteSpace(content))
                        {
                            results.Add(content);
                            break;
                        }
                    }
                }
            }

            return results;
        }

        /// <summary>
        /// 从文本中提取尖括号内的相机信息
        /// 命名规范：[xxx工位]&lt;相机1&gt;检测
        /// 返回值统一归一为“检测N”（不受设计态语言影响），与检测日志文件名《检测N》、
        /// 汇总队列列名保持一致。
        /// </summary>
        /// <param name="source">原始字符串，如任务树名称</param>
        /// <returns>相机信息（如 "检测1"），未找到返回 null</returns>
        public static string? GetCameraInfo(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return null;

            var match = AngleBracketPattern.Match(source);
            if (!match.Success)
                return null;

            return NameNormalizer.NormalizeDetectionName(match.Groups[1].Value);
        }

        /// <summary>
        /// 判断任务树是否为检测流程（名称包含"检测"关键字，支持多语言写法）
        /// </summary>
        public static bool IsDetectionProcess(string taskTreeName)
        {
            return FlowNameMatcher.TaskNameContains(taskTreeName, FlowNameMatcher.DetectKeyword);
        }

        /// <summary>
        /// 按非中文/字母/数字分割文本
        /// </summary>
        public static List<string> SplitByNonWord(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return new List<string>();

            string[] parts = NonWordSplitPattern.Split(source);
            return parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        }

        /// <summary>
        /// 查找工位对应的队列组：先按 [工位名]队列类型 精确匹配，
        /// 未命中再按工位名等价匹配（工位1 / Station1 视为同一工位），
        /// 避免设计态语言与运行期界面语言不一致时找不到队列组。
        /// </summary>
        /// <param name="groups">全部队列组</param>
        /// <param name="stationName">当前工位名（取自任务名）</param>
        /// <param name="queueTypeSuffix">队列类型后缀，如"汇总队列"</param>
        /// <returns>匹配到的队列组，未找到返回 null</returns>
        public static DataQueueGroup FindStationQueueGroup(IEnumerable<DataQueueGroup> groups, string stationName, string queueTypeSuffix)
        {
            if (groups == null || string.IsNullOrWhiteSpace(stationName) || string.IsNullOrWhiteSpace(queueTypeSuffix))
                return null;

            string expectedName = $"[{stationName.Trim()}]{queueTypeSuffix}";
            DataQueueGroup equivalentGroup = null;

            foreach (var group in groups)
            {
                if (group == null || string.IsNullOrWhiteSpace(group.Name))
                    continue;

                if (string.Equals(group.Name.Trim(), expectedName, StringComparison.OrdinalIgnoreCase))
                    return group;

                if (equivalentGroup == null &&
                    group.Name.Trim().EndsWith(queueTypeSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    var segments = GetStationSegments(group.Name);
                    if (segments.Count > 0 && NameNormalizer.AreEquivalent(segments[0], stationName))
                        equivalentGroup = group;
                }
            }

            return equivalentGroup;
        }

        #endregion

        #region 流程类型识别

        /// <summary>
        /// 从任务树名称中识别流程类型，按优先级匹配第一个命中的类型。
        /// 匹配对全部语言写法成立（设计态语言与运行期界面语言可以不同）。
        /// </summary>
        /// <param name="taskTreeName">任务树名称</param>
        /// <returns>匹配的流程类型，无匹配返回 null</returns>
        public static ProcessType? GetProcessTypeByContains(string taskTreeName)
        {
            if (string.IsNullOrWhiteSpace(taskTreeName))
                return null;

            string trimmedName = taskTreeName.Trim();

            // 1. 整名精确：结束/初始化/复位（这三类流程名不含其它关键字）
            if (FlowNameMatcher.IsKeyword(trimmedName, FlowNameMatcher.EndKeyword))
                return ProcessType.DebuggingMode;
            if (FlowNameMatcher.IsKeyword(trimmedName, FlowNameMatcher.InitKeyword))
                return ProcessType.MeasurementMode;
            if (FlowNameMatcher.IsKeyword(trimmedName, FlowNameMatcher.ResetKeyword))
                return ProcessType.Reset;

            // 2. 识别范围优先级：尖括号段（检测1）→ 去工位段后的名称 → 原始名称
            string scope = ExtractBracketContent(trimmedName);
            if (string.IsNullOrWhiteSpace(scope))
                scope = FlowNameMatcher.StripStationSegments(trimmedName);
            if (string.IsNullOrWhiteSpace(scope))
                scope = trimmedName;

            if (TryMatchProcessType(scope, out var processType))
                return processType;

            // 3. 尖括号段未命中时，再用完整名称（去工位段）兜底，兼容 <相机1>检测1 的命名
            if (!string.Equals(scope, trimmedName, StringComparison.Ordinal))
            {
                string fallbackScope = FlowNameMatcher.StripStationSegments(trimmedName);
                if (!string.IsNullOrWhiteSpace(fallbackScope) && TryMatchProcessType(fallbackScope, out processType))
                    return processType;
            }

            return null;
        }

        /// <summary>
        /// 在指定文本范围内按固定优先级匹配流程类型
        /// </summary>
        private static bool TryMatchProcessType(string scope, out ProcessType processType)
        {
            if (FlowNameMatcher.ContainsKeyword(scope, FlowNameMatcher.StartKeyword))
            {
                processType = ProcessType.Start;
                return true;
            }

            if (FlowNameMatcher.ContainsKeyword(scope, FlowNameMatcher.CollectKeyword))
            {
                processType = ProcessType.Collection;
                return true;
            }

            if (FlowNameMatcher.ContainsKeyword(scope, FlowNameMatcher.DetectKeyword))
            {
                processType = ProcessType.Detect;
                return true;
            }

            if (FlowNameMatcher.ContainsKeyword(scope, FlowNameMatcher.EndKeyword))
            {
                processType = ProcessType.End;
                return true;
            }

            // 带工位前缀的初始化/复位流程（[工位1]初始化）：精确匹配未命中时按包含兜底，
            // 顺序放在开始/采集/检测/结束之后，不改变既有优先级
            if (FlowNameMatcher.ContainsKeyword(scope, FlowNameMatcher.InitKeyword))
            {
                processType = ProcessType.MeasurementMode;
                return true;
            }

            if (FlowNameMatcher.ContainsKeyword(scope, FlowNameMatcher.ResetKeyword))
            {
                processType = ProcessType.Reset;
                return true;
            }

            processType = default;
            return false;
        }

        private static string ExtractBracketContent(string input)
        {
            int startIndex = input.IndexOf('<');
            int endIndex = input.IndexOf('>');
            if (startIndex >= 0 && endIndex > startIndex)
                return input.Substring(startIndex + 1, endIndex - startIndex - 1);
            return string.Empty;
        }

        #endregion

        #region 日志模板序列

        /// <summary>
        /// 获取流程日志模板序列（全量，按顺序）
        /// </summary>
        /// <returns></returns>
        public static List<ProcessLogTemplateContent> GetProcessLogTemplateSequence()
        {
            return new List<ProcessLogTemplateContent>
            {
                ProcessLogTemplateContent.StartMark,
                ProcessLogTemplateContent.ReceiveStartSignal,
                ProcessLogTemplateContent.ResetStartSignal,
                ProcessLogTemplateContent.ReceiveEndSignal,
                ProcessLogTemplateContent.ResetEndSignal,
                ProcessLogTemplateContent.SummaryStart,
                ProcessLogTemplateContent.SummaryEnd,
                ProcessLogTemplateContent.MesStart,
                ProcessLogTemplateContent.MesEnd,
                ProcessLogTemplateContent.GradeStart,
                ProcessLogTemplateContent.GradeEnd,
                ProcessLogTemplateContent.OutputStart,
                ProcessLogTemplateContent.OutputEnd,
                ProcessLogTemplateContent.EndMark,
                ProcessLogTemplateContent.MeasurementMode,
                ProcessLogTemplateContent.DebuggingMode,
                ProcessLogTemplateContent.Reset
            };
        }

        /// <summary>
        /// 根据流程类型获取对应的日志模板内容顺序列表
        /// 列表顺序对应同类型节点在任务树中的前序遍历次序
        /// </summary>
        public static List<ProcessLogTemplateContent> GetProcessLogTemplateSequenceByProcessType(ProcessType processType)
        {
            return processType switch
            {
                ProcessType.Start => new List<ProcessLogTemplateContent>
                {
                    ProcessLogTemplateContent.StartMark,
                    ProcessLogTemplateContent.ReceiveStartSignal,
                    ProcessLogTemplateContent.ResetStartSignal,
                },
                ProcessType.End => new List<ProcessLogTemplateContent>
                {
                    ProcessLogTemplateContent.ReceiveEndSignal,
                    ProcessLogTemplateContent.ResetEndSignal,
                    ProcessLogTemplateContent.SummaryStart,
                    ProcessLogTemplateContent.SummaryEnd,
                    ProcessLogTemplateContent.MesStart,
                    ProcessLogTemplateContent.MesEnd,
                    ProcessLogTemplateContent.GradeStart,
                    ProcessLogTemplateContent.GradeEnd,
                    ProcessLogTemplateContent.OutputStart,
                    ProcessLogTemplateContent.OutputEnd,
                    ProcessLogTemplateContent.EndMark,
                },
                ProcessType.Detect => new List<ProcessLogTemplateContent>(),
                ProcessType.MeasurementMode => new List<ProcessLogTemplateContent>
                {
                    ProcessLogTemplateContent.MeasurementMode,
                },
                ProcessType.DebuggingMode => new List<ProcessLogTemplateContent>
                {
                    ProcessLogTemplateContent.DebuggingMode,
                },
                ProcessType.Reset => new List<ProcessLogTemplateContent>
                {
                    ProcessLogTemplateContent.Reset,
                },
                _ => new List<ProcessLogTemplateContent>(),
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
        /// 顺序：开始信号3 → 开始信号4 → 虚拟码异常 → 结束信号3 → 结束信号4 → 触发异常 → 连续触发异常 → 汇总异常 → Mes异常 → 分档异常 → 输出异常
        /// </summary>
        public static List<ExceptionLogTemplateContent> GetExceptionLogTemplateSequence()
        {
            return new List<ExceptionLogTemplateContent>
            {
                ExceptionLogTemplateContent.StartSignal3,
                ExceptionLogTemplateContent.StartSignal4,
                ExceptionLogTemplateContent.VirtualCodeException,
                ExceptionLogTemplateContent.EndSignal3,
                ExceptionLogTemplateContent.EndSignal4,
                ExceptionLogTemplateContent.TriggerException,
                ExceptionLogTemplateContent.ContinuousTriggerException,
                ExceptionLogTemplateContent.SummaryException,
                ExceptionLogTemplateContent.MesException,
                ExceptionLogTemplateContent.GradeException,
                ExceptionLogTemplateContent.OutputException,
            };
        }

        /// <summary>
        /// 根据流程类型获取对应的异常日志模板子序列
        /// 开始流程：开始信号3 → 开始信号4 → 虚拟码异常
        /// 结束流程：结束信号3 → 结束信号4 → 触发异常 → 连续触发异常 → 汇总异常 → Mes异常 → 分档异常 → 输出异常
        /// </summary>
        public static List<ExceptionLogTemplateContent> GetExceptionLogTemplateSequenceByProcessType(ProcessType processType)
        {
            return processType switch
            {
                ProcessType.Start => new List<ExceptionLogTemplateContent>
                {
                    ExceptionLogTemplateContent.StartSignal3,
                    ExceptionLogTemplateContent.StartSignal4,
                    ExceptionLogTemplateContent.VirtualCodeException,
                },
                ProcessType.End => new List<ExceptionLogTemplateContent>
                {
                    ExceptionLogTemplateContent.EndSignal3,
                    ExceptionLogTemplateContent.EndSignal4,
                    ExceptionLogTemplateContent.TriggerException,
                    ExceptionLogTemplateContent.ContinuousTriggerException,
                    ExceptionLogTemplateContent.SummaryException,
                    ExceptionLogTemplateContent.MesException,
                    ExceptionLogTemplateContent.GradeException,
                    ExceptionLogTemplateContent.OutputException,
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
                ExceptionLogTemplateContent.VirtualCodeException => "错误：虚拟码异常！",
                ExceptionLogTemplateContent.EndSignal3 => "错误：本轮没有收到开始信号，无法执行结束信号！",
                ExceptionLogTemplateContent.EndSignal4 => "错误：重复收到结束信号！",
                ExceptionLogTemplateContent.ContinuousTriggerException => $"异常：连续触发异常！(最近{StartUp.ParamModel.TriggerMonitorTotalRounds}轮出现{StartUp.ParamModel.TriggerMonitorExceptionThreshold}轮)",
                ExceptionLogTemplateContent.TriggerException => "异常：触发异常！",
                ExceptionLogTemplateContent.SummaryException => "异常：汇总异常！",
                ExceptionLogTemplateContent.MesException => "异常：Mes异常！",
                ExceptionLogTemplateContent.GradeException => "异常：分档异常！",
                ExceptionLogTemplateContent.OutputException => "异常：输出异常！",
                _ => string.Empty,

            };
        }

        /// <summary>
        /// 获取流程日志模板对应的基础打印内容
        /// </summary>
        /// <param name="template"></param>
        /// <returns></returns>
        public static string GetProcessLogBaseContent(ProcessLogTemplateContent template)
        {
            return template switch
            {
                ProcessLogTemplateContent.StartMark => $"\n\n\n-----Start",
                ProcessLogTemplateContent.ReceiveStartSignal => "1 收到开始信号",
                ProcessLogTemplateContent.ResetStartSignal => "2 重置开始信号",
                ProcessLogTemplateContent.ReceiveEndSignal => "3 收到结束信号",
                ProcessLogTemplateContent.ResetEndSignal => "4 重置结束信号",
                ProcessLogTemplateContent.SummaryStart => "5 汇总开始",
                ProcessLogTemplateContent.SummaryEnd => "6 汇总结束",
                ProcessLogTemplateContent.MesStart => "7 Mes开始",
                ProcessLogTemplateContent.MesEnd => "8 Mes结束",
                ProcessLogTemplateContent.GradeStart => "9 分档开始",
                ProcessLogTemplateContent.GradeEnd => "10 分档结束",
                ProcessLogTemplateContent.OutputStart => "11 输出开始",
                ProcessLogTemplateContent.OutputEnd => "12 输出结束",
                ProcessLogTemplateContent.EndMark => $"-----End",
                ProcessLogTemplateContent.MeasurementMode => "\n\n\n------量测",
                ProcessLogTemplateContent.DebuggingMode => "\n\n\n------调试",
                ProcessLogTemplateContent.Reset => "\n\n\n------复位",
                _ => string.Empty
            };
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

            try
            {
                // 使用 VariableHelper 查找虚拟码变量（关键字对全部语言写法成立）
                var virtualCodeVars = VariableHelper.FindGlobalVariables(stationName, FlowNameMatcher.VirtualCodeKeyword);
                if (virtualCodeVars.Length == 0)
                    return new List<string>();

                IVariableScope variableScope = SdkServices.VariableScope;
                var tempList = new List<(int Num, string Value)>();

                foreach (var varDef in virtualCodeVars)
                {
                    // 提取虚拟码编号（虚拟码3 / VirtualCode3 均可识别）
                    int codeNum = VariableHelper.ExtractNumberSuffix(varDef.Name, FlowNameMatcher.VirtualCodeKeyword);
                    if (codeNum <= 0)
                        continue;

                    var virtualCodeValue = variableScope.WaitVariable(varDef).ToString();
                    tempList.Add((codeNum, virtualCodeValue));
                }

                // 按虚拟码编号升序并提取值
                return tempList.OrderBy(x => x.Num).Select(x => x.Value).ToList();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"提取虚拟码失败: 工位={stationName}, {ex.Message}");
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
                IGlobalVariableManager globalVariableManager = SdkServices.GlobalVariableManager;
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
            catch (Exception ex)
            {
                LogHelper.Warning($"提取工位名称列表失败: {ex.Message}");
            }

            return new List<string>();
        }

        #endregion

        #region 公共工具方法

        /// <summary>
        /// 日志根目录常量
        /// </summary>
        public const string LogRootDirectory = @"D:\SAMSUN-Log\SGamma标准日志";

        /// <summary>
        /// 在资源管理器中打开日志目录
        /// </summary>
        public static void OpenLogDirectory()
        {
            string todayDir = Path.Combine(LogRootDirectory, DateTime.Now.ToString("yyyy年MM月dd日"));
            try
            {
                Directory.CreateDirectory(todayDir);
                Process.Start(new ProcessStartInfo("explorer.exe", todayDir)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                LogHelper.Error($"打开日志目录失败: {todayDir}", ex);
            }
        }

        /// <summary>
        /// 根据变量引用 ID 解析显示名称
        /// 依次查询全局变量、系统变量、节点输出变量、数据队列
        /// </summary>
        public static string ResolveVariableDisplayName(string refId)
        {
            string tmpstr = "";
            try
            {
                if (!string.IsNullOrEmpty(refId))
                {
                    var globalVbManager = SdkServices.GlobalVariableManager;
                    var globalVb = globalVbManager.Get(refId);
                    if (globalVb != null)
                    {
                        tmpstr = globalVb.GetDisplayName();
                    }
                    else
                    {
                        var systemVbManager = SdkServices.SystemVariableManager;
                        var systemVb = systemVbManager.GetVariableDefineById(refId);
                        if (systemVb != null)
                        {
                            tmpstr = systemVb.GetDisplayName();
                        }
                        else
                        {
                            var designer = SdkServices.WorkflowDesigner;
                            var vd = designer.GetVariableDefine(refId);
                            if (vd != null)
                            {
                                tmpstr = vd.GetDisplayName();
                            }
                            else
                            {
                                var queneManager = SdkServices.VariableScope;
                                if (queneManager != null)
                                {
                                    var qu = queneManager.Variables?.Where(r => r.KeyId == refId).FirstOrDefault();
                                    if (qu != null) tmpstr = $"数据队列.{qu.Name}";
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("解析变量显示名称失败", ex);
                return string.Empty;
            }
            return tmpstr;
        }

        /// <summary>
        /// 选择变量并解析显示名称和引用键
        /// </summary>
        /// <param name="vb">变量定义</param>
        /// <param name="elementNode">当前节点</param>
        /// <param name="displayName">输出显示名称</param>
        /// <param name="refKey">输出引用键</param>
        /// <returns>是否选择成功</returns>
        public static bool GetInputValues(VariableDefine vb, AElementNode elementNode, ref string displayName, ref string refKey)
        {
            displayName = string.Empty;
            refKey = string.Empty;

            var designer = SdkServices.WorkflowDesigner;
            designer.VariableSelector(vb, elementNode);
            if (vb.RefId == null)
                return false;

            var globalVbManager = SdkServices.GlobalVariableManager;
            var globalVb = globalVbManager.Get(vb.RefId);
            if (globalVb != null)
            {
                displayName = globalVb.GetDisplayName();
                refKey = vb.RefId;
                return true;
            }

            var systemVbManager = SdkServices.SystemVariableManager;
            var systemVb = systemVbManager.GetVariableDefineById(vb.RefId);
            if (systemVb != null)
            {
                displayName = systemVb.GetDisplayName();
                refKey = vb.RefId;
                return true;
            }

            var element = designer.GetVariableElementNode(vb.RefId);
            if (element != null)
            {
                var vd = element.GetOutputs()?.FirstOrDefault(r => r.Id == vb.RefId);
                if (vd != null)
                {
                    var taskName = SdkServices.WorkflowDesigner.GetTask(element).Name;
                    displayName = $"{taskName}.{element.Name}.{vd.Name}";
                    refKey = vb.RefId;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 获取最近分档结果
        /// </summary>
        /// <param name="elementNode">节点对象</param>
        /// <returns>最近分档结果，格式：分档结果：1、2、3</returns>
        public static string GetRecentBinResult(AElementNode elementNode)
        {
            var workflowDesigner = SdkServices.WorkflowDesigner;
            var taskTree = workflowDesigner.GetTaskTree(elementNode);
            if (taskTree == null)
                return null;
            string result = string.Empty;
            taskTree.Preorder(r =>
            {
                if (r == null)
                    return true;

                if (r.Equals(elementNode))
                    return false;

                if (r.NodeType == "SendBinSignalNode")
                {
                    result = r.GetOutputs()
                     .Where(d => FlowNameMatcher.IsKeyword(d?.Name, FlowNameMatcher.BinResultKeyword))
                     .Select(d => d.GetValue().ValueToString().result)
                     .FirstOrDefault();

                    return true;
                }

                return true;
            });

            return result;
        }

        /// <summary>
        /// 获取最近分档结果的原始数值列表
        /// </summary>
        /// <param name="elementNode">节点对象</param>
        /// <returns>分档结果数值列表（double），无结果返回空列表</returns>
        public static List<double> GetRecentBinValues(AElementNode elementNode)
        {
            var workflowDesigner = SdkServices.WorkflowDesigner;
            var taskTree = workflowDesigner?.GetTaskTree(elementNode);
            if (taskTree == null)
                return new List<double>();

            var binValues = new List<double>();

            taskTree.Preorder(r =>
            {
                if (r == null)
                    return true;

                if (r.Equals(elementNode))
                    return false;

                if (r.NodeType == "CompositeBinningNode")
                {
                    binValues.Clear();
                    binValues.AddRange(
                        r.GetOutputs()
                         .Where(d => FlowNameMatcher.ContainsKeyword(d?.Name, FlowNameMatcher.BinKeyword) &&
                                     d.VariableType == EnumVariableType.Number)
                         .Select(d =>
                         {
                             var value = d.GetValue();
                             if (value == null)
                             {
                                 throw new System.InvalidOperationException($"节点[{r.Name}]的输出变量[{d.Name}]未产生有效分档值，请确认上游分档节点已执行成功。");
                             }

                             return (double)value.ToDecimal();
                         })
                    );
                    return true;
                }
                return true;
            });

            return binValues;
        }
        #endregion
    }
}

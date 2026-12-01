using Samsun.SGamma.Common;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;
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
using Samsun.SGamma.StationNode.Compatibility;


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
        /// <remarks>
        /// 任务名是创建时写入的原始文本，不随界面语言变化，因此"工位"关键字按
        /// <see cref="FlowNameMatcher"/> 的多语言变体识别（英文/泰语界面下录入的 [Station1] 同样可取到）。
        /// 多个中括号且都不含工位关键字时回退第一个中括号，避免整段取不到导致工位名丢失。
        /// </remarks>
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

                return results;
            }

            // 多个中括号：优先取包含"工位"关键字的内容
            foreach (Match match in matches)
            {
                var content = match.Groups[1].Value.Trim();
                if (!string.IsNullOrWhiteSpace(content) && FlowNameMatcher.ContainsKeyword(content, FlowNameMatcher.STATION))
                {
                    results.Add(content);
                    return results;
                }
            }

            // 兜底：各段都不含工位关键字时取第一段（旧实现直接返回空，会退化为"默认工位"）
            var first = matches[0].Groups[1].Value.Trim();
            if (!string.IsNullOrWhiteSpace(first))
                results.Add(first);

            return results;
        }

        /// <summary>
        /// 取得任务名对应的工位名（已归一化为持久化原始名）
        /// </summary>
        /// <remarks>
        /// 任务名中的工位段可能是译文（英文/泰语界面下创建的流程），
        /// 归一化后可直接用于工位配置键、全局变量名、队列组名的精确拼装。
        /// </remarks>
        /// <param name="source">原始字符串，如任务树名称</param>
        /// <returns>归一化后的工位名；未找到返回 null</returns>
        public static string? GetStationName(string source)
        {
            var segment = GetStationSegments(source).FirstOrDefault();
            return NameNormalizer.ToCanonicalStationName(segment);
        }

        /// <summary>
        /// 从文本中提取尖括号内的检测（相机）名称
        /// 命名规范：[xxx工位]&lt;相机1&gt;检测
        /// </summary>
        /// <remarks>
        /// 队列列名与检测日志文件名固定使用中文原始名「检测N」（见 StationQueueProvisioner），
        /// 因此这里按末尾编号归一为「检测N」，使 &lt;相机1&gt; / &lt;Camera1&gt; / &lt;采集1&gt; 命中同一列、同一日志文件；
        /// 无编号时仅做"采集→检测"同义归一，保留其余文本。
        /// </remarks>
        /// <param name="source">原始字符串，如任务树名称</param>
        /// <returns>检测名称（如 "检测1"），未找到返回 null</returns>
        public static string? GetCameraInfo(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return null;

            var match = AngleBracketPattern.Match(source);
            if (!match.Success)
                return null;

            string content = match.Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(content))
                return null;

            int number = NameNormalizer.ExtractTrailingNumber(content);
            if (number > 0)
                return $"{FlowNameMatcher.DETECTION}{number}";

            // 无编号：把各语言写法下的"采集"统一为"检测"，其余文本保持原样
            foreach (var variant in FlowNameMatcher.GetKeywordVariants(FlowNameMatcher.COLLECTION))
            {
                if (string.IsNullOrWhiteSpace(variant) || content.IndexOf(variant, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                content = content.Replace(variant, FlowNameMatcher.DETECTION, StringComparison.OrdinalIgnoreCase);
            }

            return content;
        }

        /// <summary>
        /// 判断任务树是否为检测流程（名称包含"检测"关键字）
        /// </summary>
        /// <remarks>工位段不参与判断，避免"检测工位"之类的工位名把全部流程误判为检测流程。</remarks>
        public static bool IsDetectionProcess(string taskTreeName)
        {
            return FlowNameMatcher.TaskNameContains(taskTreeName, FlowNameMatcher.DETECTION);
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

        #endregion

        #region 流程类型识别

        /// <summary>
        /// 从任务树名称中识别流程类型，按优先级匹配第一个命中的类型
        /// </summary>
        /// <remarks>
        /// 任务名不随界面语言变化，但可能在英文/泰语界面下录入（如 began、initialization），
        /// 故关键字统一走 <see cref="FlowNameMatcher"/> 的多语言识别，与当前界面语言无关。
        /// 识别顺序：整名精确匹配 → 尖括号段（相机/流程段）→ 去掉工位段后的任务名 → 原任务名。
        /// </remarks>
        /// <param name="taskTreeName">任务树名称</param>
        /// <returns>匹配的流程类型，无匹配返回 null</returns>
        public static ProcessType? GetProcessTypeByContains(string taskTreeName)
        {
            if (string.IsNullOrWhiteSpace(taskTreeName))
                return null;

            if (FlowNameMatcher.IsKeyword(taskTreeName, FlowNameMatcher.END))
                return ProcessType.DebuggingMode;
            if (FlowNameMatcher.IsKeyword(taskTreeName, FlowNameMatcher.INIT))
                return ProcessType.MeasurementMode;
            if (FlowNameMatcher.IsKeyword(taskTreeName, FlowNameMatcher.RESET))
                return ProcessType.Reset;

            var bracketContent = ExtractBracketContent(taskTreeName);
            if (string.IsNullOrWhiteSpace(bracketContent))
                bracketContent = FlowNameMatcher.StripStationSegments(taskTreeName);
            if (string.IsNullOrWhiteSpace(bracketContent))
                bracketContent = taskTreeName;

            if (FlowNameMatcher.ContainsKeyword(bracketContent, FlowNameMatcher.START))
                return ProcessType.Start;
            if (FlowNameMatcher.ContainsKeyword(bracketContent, FlowNameMatcher.COLLECTION))
                return ProcessType.Collection;
            if (FlowNameMatcher.ContainsKeyword(bracketContent, FlowNameMatcher.DETECTION))
                return ProcessType.Detect;
            if (FlowNameMatcher.ContainsKeyword(bracketContent, FlowNameMatcher.END))
                return ProcessType.End;

            return null;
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
        /// <param name="stationName">指定工位名称（允许为译文，内部按原始名归一化后查找）</param>
        /// <returns>当前工位按编号升序后的虚拟码值列表</returns>
        public static List<string> ExtractVirtualCodesFromGlobalVariables(string stationName)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return new List<string>();

            string canonicalStation = NameNormalizer.ToCanonicalStationName(stationName);

            try
            {
                // 使用 VariableHelper 查找虚拟码变量（工位与关键字均按多语言等价匹配）
                var virtualCodeVars = VariableHelper.FindGlobalVariables(canonicalStation, FlowNameMatcher.VIRTUAL_CODE_VARIABLE);
                if (virtualCodeVars.Length == 0)
                    return new List<string>();

                IVariableScope variableScope = SdkServices.VariableScope;
                var tempList = new List<(int Num, string Value)>();

                foreach (var varDef in virtualCodeVars)
                {
                    // 提取虚拟码编号
                    int codeNum = VariableHelper.ExtractNumberSuffix(varDef.Name, FlowNameMatcher.VIRTUAL_CODE_VARIABLE);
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
                LogHelper.Warning($"提取虚拟码失败: 工位={canonicalStation}, {ex.Message}");
            }

            return new List<string>();
        }

        /// <summary>
        /// 从所有全局变量中提取全部工位名称，自动去重
        /// </summary>
        /// <remarks>变量名中的工位段可能是译文，统一归一化为持久化原始名后再去重，避免同一工位出现多条。</remarks>
        /// <returns>所有不重复的工位名称列表（原始名）</returns>
        public static List<string> GetAllStationNamesFromGlobalVariables()
        {
            HashSet<string> stationSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                IGlobalVariableManager globalVariableManager = SdkServices.GlobalVariableManager;
                var allGlobalVars = globalVariableManager.GlobalVariableDefines;

                foreach (var item in allGlobalVars)
                {
                    if (string.IsNullOrWhiteSpace(item.Name))
                        continue;

                    foreach (var seg in GetStationSegments(item.Name))
                    {
                        string station = NameNormalizer.ToCanonicalStationName(seg);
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
            var taskTree = workflowDesigner?.GetTaskTree(elementNode);
            if (taskTree == null)
                return null;

            // 1. 优先在当前节点自身子树内查找（分档信号发送节点已作为分档阶段的子节点）
            var selfTree = ReferenceEquals(taskTree.Data, elementNode)
                ? taskTree
                : taskTree.FindPostorder(node => ReferenceEquals(node, elementNode));

            if (selfTree != null)
            {
                string inside = FindBinResult(selfTree, null);
                if (!string.IsNullOrEmpty(inside))
                    return inside;
            }

            // 2. 兼容旧布局：当前节点之前最近的发送分档信号节点
            return FindBinResult(taskTree, elementNode);
        }

        /// <summary>
        /// 在指定子树内查找发送分档信号节点的"分档结果"输出；stopAt 不为空时遍历到该节点即停止（取节点之前的部分）。
        /// </summary>
        private static string FindBinResult(BoTree<AElementNode> root, AElementNode stopAt)
        {
            string result = string.Empty;

            root.Preorder(r =>
            {
                if (r == null)
                    return true;

                if (stopAt != null && r.Equals(stopAt))
                    return false;

                if (r.NodeType == "SendBinSignalNode")
                {
                    result = r.GetOutputs()
                     .Where(d => d.Name == "分档结果")
                     .Select(d => d.GetValue().ValueToString().result)
                     .FirstOrDefault();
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

            // 1. 优先在当前节点自身子树内查找（分档相关节点可能配置在阶段内部）
            var selfTree = ReferenceEquals(taskTree.Data, elementNode)
                ? taskTree
                : taskTree.FindPostorder(node => ReferenceEquals(node, elementNode));

            if (selfTree != null)
            {
                var inside = FindBinValues(selfTree, null);
                if (inside.Count > 0)
                    return inside;
            }

            // 2. 兼容旧布局：当前节点之前最近的复合分档节点
            return FindBinValues(taskTree, elementNode);
        }

        /// <summary>
        /// 在指定子树内查找复合分档节点的分档数值；stopAt 不为空时遍历到该节点即停止（取节点之前的部分）。
        /// </summary>
        private static List<double> FindBinValues(BoTree<AElementNode> root, AElementNode stopAt)
        {
            var binValues = new List<double>();

            root.Preorder(r =>
            {
                if (r == null)
                    return true;

                if (stopAt != null && r.Equals(stopAt))
                    return false;

                if (r.NodeType == "CompositeBinningNode")
                {
                    binValues.Clear();
                    binValues.AddRange(
                        r.GetOutputs()
                         .Where(d => d.Name.Contains("分档") && d.VariableType == EnumVariableType.Number)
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
                }

                return true;
            });

            return binValues;
        }
        #endregion
    }
}

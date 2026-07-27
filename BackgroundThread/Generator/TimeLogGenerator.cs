using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread
{
    /// <summary>
    /// 时间日志生成器：从缓存的流程日志条目中提取各阶段时间点，计算时间差并生成时间日志内容
    /// 区分「收到信号」与「重置信号」时间
    /// </summary>
    public class TimeLogGenerator
    {
        #region 缓存条目

        /// <summary>
        /// 缓存的流程日志条目（时间 + 内容）
        /// </summary>
        public class CachedLogEntry
        {
            public DateTime Time { get; set; }
            public string Content { get; set; } = string.Empty;
        }

        #endregion

        #region 生成入口

        /// <summary>
        /// 从流程日志条目中提取时间点并生成时间日志条目
        /// 含防错机制：日志缺失时自动跳过对应计算项，显示 N/A
        /// </summary>
        public static List<LogEntry> Generate(List<CachedLogEntry> entries, string stationName, Dictionary<string, List<DateTime>> cameraTriggers)
        {
            if (entries == null || entries.Count == 0)
                return new List<LogEntry>();

            var start = DateTime.Now;
            var tp = ExtractTimePoints(entries);
            var startContent = BuildStartContent(entries);
            var triggerIntervals = CalcTriggerIntervals(cameraTriggers ?? new Dictionary<string, List<DateTime>>());

            return BuildTimeLogContent(tp, startContent, start, triggerIntervals);
        }

        #endregion

        #region 时间点提取

        /// <summary>
        /// 从流程日志条目中提取各阶段时间点，区分收到信号与重置信号
        /// 检测流程的触发First/Last、检测Last、汇总结束由DetectionLogNode写入后正则提取
        /// </summary>
        private static TimePointCollection ExtractTimePoints(List<CachedLogEntry> entries)
        {
            var collection = new TimePointCollection();

            foreach (var entry in entries)
            {
                var content = entry.Content ?? string.Empty;

                // 收到开始信号（排除"重置"和"结束"）
                if (content.Contains("收到开始信号") && !content.Contains("结束") && !content.Contains("重置"))
                    collection.ReceiveStartSignalTime = entry.Time;

                // 重置开始信号
                if (content.Contains("重置开始信号"))
                    collection.ResetStartSignalTime = entry.Time;

                // 收到结束信号（排除"重置"）
                if (content.Contains("收到结束信号") && !content.Contains("重置"))
                    collection.ReceiveEndSignalTime = entry.Time;

                // 重置结束信号
                if (content.Contains("重置结束信号"))
                    collection.ResetEndSignalTime = entry.Time;

                // 汇总开始（排除"结束"）
                if (content.Contains("汇总开始") && !content.Contains("结束"))
                    collection.SummaryStartTime = entry.Time;

                // 汇总结束（排除"开始"）
                if (content.Contains("汇总结束") && !content.Contains("开始"))
                    collection.SummaryEndTime = entry.Time;

                // Mes开始（排除"结束"）
                if (content.Contains("Mes开始") && !content.Contains("结束"))
                    collection.MesStartTime = entry.Time;

                // Mes结束（排除"开始"）
                if (content.Contains("Mes结束") && !content.Contains("开始"))
                    collection.MesEndTime = entry.Time;

                // 分档开始（排除"结束"）
                if (content.Contains("分档开始") && !content.Contains("结束"))
                    collection.GradeStartTime = entry.Time;

                // 分档结束（排除"开始"）
                if (content.Contains("分档结束") && !content.Contains("开始"))
                    collection.GradeEndTime = entry.Time;

                // -----End
                if (content.Contains("-----End"))
                    collection.End = entry.Time;

                // <相机x>触发first
                var match = Regex.Match(content, @"<([^>]+)>触发first");
                if (match.Success)
                    collection.CameraTriggerFirst[match.Groups[1].Value] = entry.Time;

                // <相机x>触发last
                match = Regex.Match(content, @"<([^>]+)>触发last");
                if (match.Success)
                    collection.CameraTriggerLast[match.Groups[1].Value] = entry.Time;

                // <相机x>检测last
                match = Regex.Match(content, @"<([^>]+)>检测last");
                if (match.Success)
                    collection.CameraDetectLast[match.Groups[1].Value] = entry.Time;

                // <相机x>汇总队列（用于检测流程的汇总队列时间）
                match = Regex.Match(content, @"<([^>]+)>汇总队列");
                if (match.Success)
                {
                    var camera = match.Groups[1].Value;
                    if (!collection.CameraSummaryQueueTime.ContainsKey(camera))
                        collection.CameraSummaryQueueTime[camera] = entry.Time;

                }
            }

            // 触发开始 = 所有相机触发First的Min
            if (collection.CameraTriggerFirst.Count > 0)
                collection.TriggerStartTime = collection.CameraTriggerFirst.Values.Min();

            // 触发结束 = 所有相机触发Last的Max
            if (collection.CameraTriggerLast.Count > 0)
                collection.TriggerEndTime = collection.CameraTriggerLast.Values.Max();

            // 量测结束 = 所有相机检测Last的Max
            if (collection.CameraDetectLast.Count > 0)
                collection.MeasureEndTime = collection.CameraDetectLast.Values.Max();

            return collection;
        }

        #endregion

        #region Start 内容构建

        /// <summary>
        /// 构建 -----Start 行，从"重置开始信号"条目中提取虚拟码
        /// </summary>
        private static string BuildStartContent(List<CachedLogEntry> entries)
        {
            var resetEntry = entries.FirstOrDefault(e =>
                e.Content?.Contains("重置开始信号") == true && !e.Content.Contains("结束"));

            var virtualCodePart = string.Empty;
            if (resetEntry != null)
            {
                var match = Regex.Match(resetEntry.Content ?? string.Empty, @"（虚拟码：[^）]*）");
                if (match.Success)
                    virtualCodePart = match.Value;
            }

            return string.IsNullOrEmpty(virtualCodePart)
                ? "-----Start"
                : $"-----Start{virtualCodePart}";
        }

        #endregion

        #region 触发间隔计算

        /// <summary>
        /// 从当前周期各相机的触发时间列表计算触发间隔（毫秒）
        /// </summary>
        private static Dictionary<string, List<double>> CalcTriggerIntervals(Dictionary<string, List<DateTime>> cameraTriggers)
        {
            var result = new Dictionary<string, List<double>>();

            foreach (var kvp in cameraTriggers)
            {
                var times = kvp.Value.OrderBy(t => t).ToList();
                if (times.Count < 2)
                    continue;

                var intervals = new List<double>();
                for (int i = 1; i < times.Count; i++)
                    intervals.Add((times[i] - times[i - 1]).TotalMilliseconds);

                result[kvp.Key] = intervals;
            }
            return result;
        }

        #endregion

        #region 时间日志内容构建

        /// <summary>
        /// 根据提取的时间点计算并构建时间日志内容
        /// 【机构】CT / 【软件】耗时 / 【检测】CT
        /// </summary>
        private const int LeftColumnWidth = 48;

        private static List<LogEntry> BuildTimeLogContent(TimePointCollection tp, string startContent, DateTime time, Dictionary<string, List<double>> triggerIntervals)
        {
            var logs = new List<LogEntry>();

            logs.Add(new LogEntry { TimeValue = time, Content = $"\n\n\n{startContent}" });

            logs.Add(new LogEntry { TimeValue = time, Content = "\n【机构】", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"1 重置开始信号 → 触发开始：{FormatInterval(tp.ResetStartSignalTime, tp.TriggerStartTime)}", "等待触发CT"), SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"2 触发开始 → 触发结束：{FormatInterval(tp.TriggerStartTime, tp.TriggerEndTime)}", "触发CT"), SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"3 重置开始信号 → 收到结束信号：{FormatInterval(tp.ResetStartSignalTime, tp.ReceiveEndSignalTime)}", "运动CT"), SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"4 收到结束信号 → 完成信号：{FormatInterval(tp.ReceiveEndSignalTime, tp.End)}", "等待CT"), SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"5 重置开始信号 → 完成信号：{FormatInterval(tp.ResetStartSignalTime, tp.End)}", "总CT：运动CT+等待CT"), SkipTimeStamp = true });

            var triggerToEndSignal = CalcInterval(tp.TriggerEndTime, tp.ReceiveEndSignalTime);
            var measureToEndSignal = CalcInterval(tp.MeasureEndTime, tp.ReceiveEndSignalTime);
            if (triggerToEndSignal.HasValue && triggerToEndSignal.Value < 0)
            {
                logs.Add(new LogEntry { TimeValue = time, Content = "6 结束信号的时机错误：触发还没结束就收到结束信号，导致误判为漏触发！", SkipTimeStamp = true });
            }
            else if (measureToEndSignal.HasValue && measureToEndSignal.Value > 0)
            {
                logs.Add(new LogEntry { TimeValue = time, Content = $"6 结束信号的时机错误：量测结束后才收到结束信号，导致浪费CT：{FormatInterval(tp.MeasureEndTime, tp.ReceiveEndSignalTime)}！", SkipTimeStamp = true });
            }
            else
            {
                logs.Add(new LogEntry { TimeValue = time, Content = "6 结束信号的时机正确！", SkipTimeStamp = true });
            }

            logs.Add(new LogEntry { TimeValue = time, Content = "\n【软件】", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"1 开始信号耗时：{FormatInterval(tp.ReceiveStartSignalTime, tp.ResetStartSignalTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"2 结束信号耗时：{FormatInterval(tp.ReceiveEndSignalTime, tp.ResetEndSignalTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"3 汇总耗时：{FormatInterval(tp.SummaryStartTime, tp.SummaryEndTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"4 Mes耗时：{FormatInterval(tp.MesStartTime, tp.MesEndTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"5 分档耗时：{FormatInterval(tp.GradeStartTime, tp.GradeEndTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"6 触发开始 → 完成信号：{FormatInterval(tp.TriggerStartTime, tp.End)}", "软件CT"), SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"7 触发结束 → 完成信号：{FormatInterval(tp.TriggerEndTime, tp.End)}", "软件耽误机构CT"), SkipTimeStamp = true });

            if (tp.CameraDetectLast.Count > 0)
            {
                logs.Add(new LogEntry { TimeValue = time, Content = "\n【检测】", SkipTimeStamp = true });

                foreach (var camera in tp.CameraDetectLast.Keys)
                {
                    var interval = "N/A";
                    if (tp.CameraTriggerFirst.TryGetValue(camera, out var triggerFirst)
                        && tp.CameraSummaryQueueTime.TryGetValue(camera, out var summaryQueueTime))
                    {
                        interval = FormatIntervalValue(CalcInterval(triggerFirst, summaryQueueTime));
                    }
                    logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"<{camera}> 触发开始 → 汇总队列：{interval}", "检测CT"), SkipTimeStamp = true });
                }

                logs.Add(new LogEntry { TimeValue = time, Content = "\n", SkipTimeStamp = true });

                foreach (var camera in tp.CameraDetectLast.Keys)
                {
                    var interval = "N/A";
                    if (tp.CameraTriggerLast.TryGetValue(camera, out var triggerLast)
                        && tp.CameraSummaryQueueTime.TryGetValue(camera, out var summaryQueueTime))
                    {
                        interval = FormatIntervalValue(CalcInterval(triggerLast, summaryQueueTime));
                    }
                    logs.Add(new LogEntry { TimeValue = time, Content = AlignPipe($"<{camera}> 触发结束 → 汇总队列：{interval}", "检测耽误机构CT"), SkipTimeStamp = true });
                }
            }

            logs.Add(new LogEntry { TimeValue = time, Content = "\n【总】", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"Start → End：{FormatInterval(tp.ReceiveStartSignalTime, tp.End)}", SkipTimeStamp = true });

            logs.Add(new LogEntry { TimeValue = DateTime.Now, Content = "\n-----End" });

            return logs;
        }

        private static int GetDisplayWidth(string str)
        {
            int width = 0;
            foreach (char c in str)
            {
                if (IsDoubleWidthChar(c))
                    width += 2;
                else
                    width += 1;
            }
            return width;
        }

        private static bool IsDoubleWidthChar(char c)
        {
            return c >= '\u4e00' && c <= '\u9fff' ||
                   c >= '\u3040' && c <= '\u30ff' ||
                   c >= '\uac00' && c <= '\ud7af' ||
                   c >= '\uff00' && c <= '\uffef';
        }

        private static string AlignPipe(string leftContent, string rightLabel)
        {
            int currentWidth = GetDisplayWidth(leftContent);
            int paddingCount = LeftColumnWidth - currentWidth;
            if (paddingCount < 0)
                paddingCount = 0;
            return leftContent + new string(' ', paddingCount) + "| " + rightLabel;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 计算两个时间点的间隔（毫秒），任一缺失返回 null
        /// </summary>
        private static double? CalcInterval(DateTime? start, DateTime? end)
        {
            if (!start.HasValue || !end.HasValue)
                return null;
            return (end.Value - start.Value).TotalMilliseconds;
        }

        /// <summary>
        /// 格式化时间间隔，无法计算时返回"N/A"
        /// </summary>
        private static string FormatInterval(DateTime? start, DateTime? end)
        {
            return FormatIntervalValue(CalcInterval(start, end));
        }

        /// <summary>
        /// 格式化时间间隔值
        /// </summary>
        private static string FormatIntervalValue(double? intervalMs)
        {
            return intervalMs.HasValue ? $"{intervalMs:F1}毫秒" : "N/A";
        }

        /// <summary>
        /// 格式化绝对时间点，无法获取时返回"N/A"
        /// </summary>
        private static string FormatTime(DateTime? time)
        {
            return time.HasValue ? time.Value.ToString("HH时mm分ss秒fff毫秒") : "N/A";
        }

        #endregion

        #region 时间点集合

        /// <summary>
        /// 流程各阶段时间点集合
        /// </summary>
        private class TimePointCollection
        {
            /// <summary>收到开始信号时间</summary>
            public DateTime? ReceiveStartSignalTime { get; set; }

            /// <summary>重置开始信号时间</summary>
            public DateTime? ResetStartSignalTime { get; set; }

            /// <summary>收到结束信号时间</summary>
            public DateTime? ReceiveEndSignalTime { get; set; }

            /// <summary>重置结束信号时间</summary>
            public DateTime? ResetEndSignalTime { get; set; }

            /// <summary>汇总开始时间</summary>
            public DateTime? SummaryStartTime { get; set; }

            /// <summary>汇总结束时间</summary>
            public DateTime? SummaryEndTime { get; set; }

            /// <summary>Mes开始时间</summary>
            public DateTime? MesStartTime { get; set; }

            /// <summary>Mes结束时间</summary>
            public DateTime? MesEndTime { get; set; }

            /// <summary>分档开始时间</summary>
            public DateTime? GradeStartTime { get; set; }

            /// <summary>分档结束时间（完成信号）</summary>
            public DateTime? GradeEndTime { get; set; }

            /// <summary>流程结束时间（-----End）</summary>
            public DateTime? End { get; set; }

            /// <summary>触发开始时间（所有相机触发First的Min）</summary>
            public DateTime? TriggerStartTime { get; set; }

            /// <summary>触发结束时间（所有相机触发Last的Max）</summary>
            public DateTime? TriggerEndTime { get; set; }

            /// <summary>量测结束时间（所有相机检测Last的Max）</summary>
            public DateTime? MeasureEndTime { get; set; }

            /// <summary>各相机触发First时间</summary>
            public Dictionary<string, DateTime> CameraTriggerFirst { get; } = [];

            /// <summary>各相机触发Last时间</summary>
            public Dictionary<string, DateTime> CameraTriggerLast { get; } = [];

            /// <summary>各相机检测Last时间（汇总队列）</summary>
            public Dictionary<string, DateTime> CameraDetectLast { get; } = [];

            /// <summary>各相机汇总队列时间</summary>
            public Dictionary<string, DateTime> CameraSummaryQueueTime { get; } = [];
        }

        #endregion
    }
}

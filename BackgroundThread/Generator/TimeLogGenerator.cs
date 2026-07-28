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
        /// 检测流程的触发开始/结束、算法阶段结束、汇总结束由DetectionLogNode写入后正则提取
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

                // <相机x>触发开始
                var match = Regex.Match(content, @"<([^>]+)>触发开始");
                if (match.Success)
                    collection.CameraTriggerStart[match.Groups[1].Value] = entry.Time;

                // <相机x>触发结束
                match = Regex.Match(content, @"<([^>]+)>触发结束");
                if (match.Success)
                    collection.CameraTriggerEnd[match.Groups[1].Value] = entry.Time;

                // <相机x>算法阶段结束
                match = Regex.Match(content, @"<([^>]+)>算法阶段结束");
                if (match.Success)
                    collection.CameraAlgorithmEnd[match.Groups[1].Value] = entry.Time;

                // <相机x>结果阶段结束（用于检测流程的结果阶段结束时间）
                match = Regex.Match(content, @"<([^>]+)>结果阶段结束");
                if (match.Success)
                {
                    var camera = match.Groups[1].Value;
                    if (!collection.CameraResultEnd.ContainsKey(camera))
                        collection.CameraResultEnd[camera] = entry.Time;
                }
            }

            // 触发开始 = 所有相机触发开始的最早时间
            if (collection.CameraTriggerStart.Count > 0)
                collection.TriggerStartTime = collection.CameraTriggerStart.Values.Min();

            // 触发结束 = 所有相机触发结束的最晚时间
            if (collection.CameraTriggerEnd.Count > 0)
                collection.TriggerEndTime = collection.CameraTriggerEnd.Values.Max();

            // 量测结束 = 所有相机算法阶段结束的最晚时间
            if (collection.CameraAlgorithmEnd.Count > 0)
                collection.MeasureEndTime = collection.CameraAlgorithmEnd.Values.Max();

            // 结果阶段结束 = 所有相机结果阶段结束的最晚时间
            if (collection.CameraResultEnd.Count > 0)
                collection.ResultEndTime = collection.CameraResultEnd.Values.Max();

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
        private static List<LogEntry> BuildTimeLogContent(TimePointCollection tp, string startContent, DateTime time, Dictionary<string, List<double>> triggerIntervals)
        {
            var logs = new List<LogEntry>();

            // -----Start（前导三行空行）
            logs.Add(new LogEntry { TimeValue = time, Content = $"\n\n\n{startContent}" });

            // ===================== 【机构】=====================
            logs.Add(new LogEntry { TimeValue = time, Content = "\n【机构】", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"1 等待触发CT（重置开始信号 → 触发开始）：{FormatInterval(tp.ResetStartSignalTime, tp.TriggerStartTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"2 触发CT（触发开始 → 触发结束）：{FormatInterval(tp.TriggerStartTime, tp.TriggerEndTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"3 运动CT（重置开始信号 → 收到结束信号）：{FormatInterval(tp.ResetStartSignalTime, tp.ReceiveEndSignalTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"4 等待CT（收到结束信号 → 完成信号）：{FormatInterval(tp.ReceiveEndSignalTime, tp.End)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"5 总CT（重置开始信号 → 完成信号）：{FormatInterval(tp.ResetStartSignalTime, tp.End)}", SkipTimeStamp = true });

            // 结束信号时机判断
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

            // ===================== 【软件】=====================
            logs.Add(new LogEntry { TimeValue = time, Content = "\n【软件】", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"1 开始信号CT：{FormatInterval(tp.ReceiveStartSignalTime, tp.ResetStartSignalTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"2 结束信号CT：{FormatInterval(tp.ReceiveEndSignalTime, tp.ResetEndSignalTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"3 汇总CT：{FormatInterval(tp.SummaryStartTime, tp.SummaryEndTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"4 Mes CT：{FormatInterval(tp.MesStartTime, tp.MesEndTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"5 分档CT：{FormatInterval(tp.GradeStartTime, tp.GradeEndTime)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"6 软件CT（触发开始 → 完成信号）：{FormatInterval(tp.TriggerStartTime, tp.End)}", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"7 软件耽误机构CT（触发结束 → 完成信号）：{FormatInterval(tp.TriggerEndTime, tp.End)}", SkipTimeStamp = true });

            // ===================== 【检测】=====================
            if (tp.CameraAlgorithmEnd.Count > 0)
            {
                logs.Add(new LogEntry { TimeValue = time, Content = "\n【检测】", SkipTimeStamp = true });

                // 按相机名称中的数字序号排序（检测1、检测2、检测3...）
                var sortedCameras = tp.CameraAlgorithmEnd.Keys
                    .OrderBy(cam =>
                    {
                        // 提取名称中的数字，提取失败则默认0
                        var match = Regex.Match(cam, @"\d+");
                        return match.Success ? int.Parse(match.Value) : 0;
                    })
                    .ToList();

                foreach (var camera in sortedCameras)
                {
                    var interval = "N/A";
                    if (tp.CameraTriggerStart.TryGetValue(camera, out var triggerStart)
                        && tp.CameraResultEnd.TryGetValue(camera, out var resultEndTime))
                    {
                        interval = FormatIntervalValue(CalcInterval(triggerStart, resultEndTime));
                    }
                    logs.Add(new LogEntry { TimeValue = time, Content = $"<{camera}> 检测CT（触发开始 → 结果阶段结束）：{interval}", SkipTimeStamp = true });
                }

                // 空行分隔
                logs.Add(new LogEntry { TimeValue = time, Content = "\n", SkipTimeStamp = true });

                foreach (var camera in sortedCameras)
                {
                    var interval = "N/A";
                    if (tp.CameraTriggerEnd.TryGetValue(camera, out var triggerEnd)
                        && tp.CameraSummaryQueueTime.TryGetValue(camera, out var summaryQueueTime))
                    {
                        interval = FormatIntervalValue(CalcInterval(triggerEnd, summaryQueueTime));
                    }
                    logs.Add(new LogEntry { TimeValue = time, Content = $"<{camera}> 检测耽误机构CT（触发结束 → 汇总队列）：{interval}", SkipTimeStamp = true });
                }
            }

            // 总耗时
            logs.Add(new LogEntry { TimeValue = time, Content = "\n【设备】", SkipTimeStamp = true });
            logs.Add(new LogEntry { TimeValue = time, Content = $"总CT（Start → End）：{FormatInterval(tp.ReceiveStartSignalTime, tp.End)}", SkipTimeStamp = true });

            // -----End
            logs.Add(new LogEntry { TimeValue = DateTime.Now, Content = "\n-----End" });

            return logs;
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

            /// <summary>触发开始时间（所有相机触发开始的最早时间）</summary>
            public DateTime? TriggerStartTime { get; set; }

            /// <summary>触发结束时间（所有相机触发结束的最晚时间）</summary>
            public DateTime? TriggerEndTime { get; set; }

            /// <summary>量测结束时间（所有相机检测Last的Max）</summary>
            public DateTime? MeasureEndTime { get; set; }

            /// <summary>结果阶段结束时间（所有相机结果阶段结束的最晚时间）</summary>
            public DateTime? ResultEndTime { get; set; }

            /// <summary>各相机触发开始时间</summary>
            public Dictionary<string, DateTime> CameraTriggerStart { get; } = [];

            /// <summary>各相机触发结束时间</summary>
            public Dictionary<string, DateTime> CameraTriggerEnd { get; } = [];

            /// <summary>各相机算法阶段结束时间（汇总队列）</summary>
            public Dictionary<string, DateTime> CameraAlgorithmEnd { get; } = [];

            /// <summary>各相机结果阶段结束时间</summary>
            public Dictionary<string, DateTime> CameraResultEnd { get; } = [];
        }

        #endregion
    }
}

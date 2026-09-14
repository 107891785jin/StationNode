using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Generation
{
    /// <summary>
    /// 时间日志生成器：从缓存的流程日志条目中提取各阶段时间点，计算时间差并生成时间日志内容
    /// 格式：11 项 CT 详表（开始信号 / 运动 / 结束信号 / 检测 / Mes / 分档 / 汇总 / 机构等待 / 运行 / 间隔 / 设备）
    /// </summary>
    public class TimeLogGenerator
    {
        #region 正则缓存

        private static readonly Regex TriggerStartPattern = new(@"<([^>]+)>触发开始", RegexOptions.Compiled);
        private static readonly Regex TriggerEndPattern = new(@"<([^>]+)>触发结束", RegexOptions.Compiled);
        private static readonly Regex AlgorithmEndPattern = new(@"<([^>]+)>算法阶段结束", RegexOptions.Compiled);
        private static readonly Regex ResultEndPattern = new(@"<([^>]+)>结果阶段结束", RegexOptions.Compiled);
        private static readonly Regex VirtualCodePattern = new(@"（虚拟码：[^）]*）", RegexOptions.Compiled);
        private static readonly Regex CameraNumberPattern = new(@"\d+", RegexOptions.Compiled);

        #endregion

        #region 生成入口

        /// <summary>
        /// 从流程日志条目中提取时间点并生成时间日志条目
        /// 含防错机制：日志缺失时自动跳过对应计算项，显示 N/A
        /// </summary>
        /// <param name="previousEndTime">上一轮的 End 时间，用于计算间隔CT（上次End → 当前Start）</param>
        /// <param name="cameraCTs">各检测相机的预计算CT值（算法阶段CT、结果阶段CT）</param>
        public static List<LogEntry> Generate(List<CachedLogEntry> entries, string stationName, DateTime? previousEndTime,
            Dictionary<string, (double AlgoCT, double ResultCT)> cameraCTs)
        {
            if (entries == null || entries.Count == 0)
                return new List<LogEntry>();

            var tp = ExtractTimePoints(entries);
            var startContent = BuildStartContent(entries);

            // MQ 且实际启用卡控（阶段列表≥2 且当前工位在列表中）：输出 MQ 互斥等待CT
            bool isMqCard = !string.IsNullOrWhiteSpace(stationName)
                && StationMqHelper.IsMq(stationName)
                && !string.IsNullOrWhiteSpace(StationMqHelper.GetBlockedStageName(stationName));
            double? mqWaitMs = LogWriteManager.Instance.GetMqWaitTime(stationName);

            return BuildTimeLogContent(tp, startContent, previousEndTime, cameraCTs, isMqCard, mqWaitMs);
        }

        #endregion

        #region 时间点提取

        /// <summary>
        /// 从流程日志条目中提取各阶段时间点，区分收到信号与重置信号
        /// </summary>
        private static TimePointCollection ExtractTimePoints(List<CachedLogEntry> entries)
        {
            var collection = new TimePointCollection();

            foreach (var entry in entries)
            {
                var content = entry.Content ?? string.Empty;

                if (content.Contains("-----Start"))
                    collection.StartTime = entry.Time;

                if (content.Contains("收到开始信号") && !content.Contains("结束") && !content.Contains("重置"))
                    collection.ReceiveStartSignalTime = entry.Time;

                if (content.Contains("重置开始信号"))
                    collection.ResetStartSignalTime = entry.Time;

                if (content.Contains("收到结束信号") && !content.Contains("重置"))
                    collection.ReceiveEndSignalTime = entry.Time;

                if (content.Contains("重置结束信号"))
                    collection.ResetEndSignalTime = entry.Time;

                if (content.Contains("汇总开始") && !content.Contains("结束"))
                    collection.SummaryStartTime = entry.Time;

                if (content.Contains("汇总结束") && !content.Contains("开始"))
                    collection.SummaryEndTime = entry.Time;

                if (content.Contains("Mes开始") && !content.Contains("结束"))
                    collection.MesStartTime = entry.Time;

                if (content.Contains("Mes结束") && !content.Contains("开始"))
                    collection.MesEndTime = entry.Time;

                if (content.Contains("分档开始") && !content.Contains("结束"))
                    collection.GradeStartTime = entry.Time;

                if (content.Contains("分档结束") && !content.Contains("开始"))
                    collection.GradeEndTime = entry.Time;

                if (content.Contains("输出开始") && !content.Contains("结束"))
                    collection.OutputStartTime = entry.Time;

                if (content.Contains("输出结束") && !content.Contains("开始"))
                    collection.OutputEndTime = entry.Time;

                if (content.Contains("-----End"))
                    collection.End = entry.Time;

                var match = TriggerStartPattern.Match(content);
                if (match.Success)
                {
                    var camera = match.Groups[1].Value;
                    // 触发开始取最早（同一相机本轮多次触发时取首触发）
                    if (!collection.CameraTriggerStart.TryGetValue(camera, out var ts) || entry.Time < ts)
                        collection.CameraTriggerStart[camera] = entry.Time;
                }

                match = TriggerEndPattern.Match(content);
                if (match.Success)
                {
                    var camera = match.Groups[1].Value;
                    // 触发结束取最晚（同一相机本轮多次触发时取末触发）
                    if (!collection.CameraTriggerEnd.TryGetValue(camera, out var te) || entry.Time > te)
                        collection.CameraTriggerEnd[camera] = entry.Time;
                }

                match = AlgorithmEndPattern.Match(content);
                if (match.Success)
                {
                    var camera = match.Groups[1].Value;
                    // 算法阶段结束取最晚（仅代表最后一个算法阶段）
                    if (!collection.CameraAlgorithmEnd.TryGetValue(camera, out var ae) || entry.Time > ae)
                        collection.CameraAlgorithmEnd[camera] = entry.Time;
                }

                match = ResultEndPattern.Match(content);
                if (match.Success)
                {
                    var camera = match.Groups[1].Value;
                    // 结果阶段结束取最晚（同一相机多触发时取最后完成时刻，代表本轮检测真正结束）
                    if (!collection.CameraResultEnd.TryGetValue(camera, out var re) || entry.Time > re)
                        collection.CameraResultEnd[camera] = entry.Time;
                }
            }

            if (collection.CameraTriggerStart.Count > 0)
                collection.TriggerStartTime = collection.CameraTriggerStart.Values.Min();

            if (collection.CameraTriggerEnd.Count > 0)
                collection.TriggerEndTime = collection.CameraTriggerEnd.Values.Max();

            if (collection.CameraAlgorithmEnd.Count > 0)
                collection.MeasureEndTime = collection.CameraAlgorithmEnd.Values.Max();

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
                var match = VirtualCodePattern.Match(resetEntry.Content ?? string.Empty);
                if (match.Success)
                    virtualCodePart = match.Value;
            }

            return string.IsNullOrEmpty(virtualCodePart)
                ? "-----Start"
                : $"-----Start{virtualCodePart}";
        }

        #endregion

        #region 时间日志内容构建

        /// <summary>
        /// 根据提取的时间点计算并构建时间日志内容（11 项 CT 详表）
        /// </summary>
        private static List<LogEntry> BuildTimeLogContent(TimePointCollection tp, string startContent,
            DateTime? previousEndTime, Dictionary<string, (double AlgoCT, double ResultCT)> cameraCTs,
            bool isMqCard, double? mqWaitMs)
        {
            var logs = new List<LogEntry>();

            LogEntry Skip(string content) => new LogEntry { TimeValue = DateTime.Now, Content = content, SkipTimeStamp = true };
            LogEntry BlankLine() => new LogEntry { TimeValue = DateTime.Now, Content = "\n", SkipTimeStamp = true };

            // -----Start（前导空行 + 带时间戳的 Start 行）
            // Start/End 行已通过 FormatLogEntry 自动追加时间戳，无需 SkipTimeStamp
            logs.Add(new LogEntry { TimeValue = DateTime.Now, Content = $"\n\n\n{startContent}" });

            // 空行
            logs.Add(BlankLine());

            // 1 开始信号CT（收到开始信号 → 重置开始信号）
            logs.Add(Skip($"1 开始信号CT：{FormatInterval(tp.ReceiveStartSignalTime, tp.ResetStartSignalTime)}"));

            // （1）MQ互斥等待CT：仅当为 MQ 且启用了卡流程时输出，等待时长由卡控节点记录
            if (isMqCard)
            {
                logs.Add(Skip($"（1）MQ前后段拍照的互斥等待CT：{FormatIntervalValue(mqWaitMs)}"));
            }
            logs.Add(BlankLine());

            // 2 运动CT（重置开始信号 → 收到结束信号）
            logs.Add(Skip($"2 运动CT（重置开始信号 → 收到结束信号）：{FormatInterval(tp.ResetStartSignalTime, tp.ReceiveEndSignalTime)}"));
            logs.Add(Skip($"（1）等待触发CT（重置开始信号 → 触发开始）：{FormatInterval(tp.ResetStartSignalTime, tp.TriggerStartTime)}"));
            logs.Add(Skip($"（2）触发CT（触发开始 → 触发结束）：{FormatInterval(tp.TriggerStartTime, tp.TriggerEndTime)}"));
            logs.Add(Skip($"（3）等待结束信号CT（触发结束 → 收到结束信号）：{FormatInterval(tp.TriggerEndTime, tp.ReceiveEndSignalTime)}"));
            var detectionEnd = tp.ResultEndTime ?? tp.MeasureEndTime;
            logs.Add(Skip($"（4）结束信号时机CT（收到结束信号 → 检测结束）：{FormatInterval(tp.ReceiveEndSignalTime, detectionEnd)}"));
            logs.Add(BlankLine());

            // 3 结束信号CT（收到结束信号 → 重置结束信号）
            logs.Add(Skip($"3 结束信号CT：{FormatInterval(tp.ReceiveEndSignalTime, tp.ResetEndSignalTime)}"));
            logs.Add(BlankLine());

            // 4 检测CT（按检测分组）
            logs.Add(Skip($"4 检测CT（触发开始 → 结果阶段）：{FormatInterval(tp.TriggerStartTime, tp.ResultEndTime)}"));
            logs.Add(BlankLine());

            var allCameras = GetAllCameraNames(tp, cameraCTs);
            foreach (var camera in allCameras)
            {
                var triggerStart = tp.CameraTriggerStart.TryGetValue(camera, out var ts) ? ts : (DateTime?)null;
                var triggerEnd = tp.CameraTriggerEnd.TryGetValue(camera, out var te) ? te : (DateTime?)null;
                var resultEnd = tp.CameraResultEnd.TryGetValue(camera, out var re) ? re : (DateTime?)null;

                cameraCTs.TryGetValue(camera, out var ctValues);

                logs.Add(Skip($"<{camera}> 等待触发CT（重置开始信号 → 触发开始）：{FormatInterval(tp.ResetStartSignalTime, triggerStart)}"));
                logs.Add(Skip($"<{camera}> 触发CT：{FormatInterval(triggerStart, triggerEnd)}"));
                logs.Add(Skip($"<{camera}> 算法阶段CT：{FormatCTValue(ctValues.AlgoCT)}"));
                logs.Add(Skip($"<{camera}> 结果阶段CT：{FormatCTValue(ctValues.ResultCT)}"));
                logs.Add(Skip($"<{camera}> 检测CT（触发开始 → 结果阶段）：{FormatInterval(triggerStart, resultEnd)}"));
                logs.Add(BlankLine());
            }

            // 5 汇总CT
            logs.Add(Skip($"5 汇总CT：{FormatInterval(tp.SummaryStartTime, tp.SummaryEndTime)}"));
            logs.Add(BlankLine());

            // 6 Mes CT
            logs.Add(Skip($"6 Mes CT：{FormatInterval(tp.MesStartTime, tp.MesEndTime)}"));
            logs.Add(BlankLine());

            // 7 分档CT
            logs.Add(Skip($"7 分档CT：{FormatInterval(tp.GradeStartTime, tp.GradeEndTime)}"));
            logs.Add(BlankLine());

            // 8 输出CT
            logs.Add(Skip($"8 输出CT：{FormatInterval(tp.OutputStartTime, tp.OutputEndTime)}"));
            logs.Add(BlankLine());

            // 9 机构等待软件CT（结束信号 → End）
            logs.Add(Skip($"9 机构等待软件CT（结束信号 → End）：{FormatInterval(tp.ReceiveEndSignalTime, tp.End)}"));
            logs.Add(BlankLine());

            // 10 运行CT（Start → End）
            var runCT = CalcInterval(tp.StartTime, tp.End);
            logs.Add(Skip($"10 运行CT（Start → End）：{FormatIntervalValue(runCT)}"));
            logs.Add(BlankLine());

            // 11 间隔CT（上次End → 当前Start）
            var intervalCT = CalcInterval(previousEndTime, tp.StartTime);
            logs.Add(Skip($"11 间隔CT（上次End → 当前Start）：{FormatIntervalValue(intervalCT)}"));
            logs.Add(BlankLine());

            // 12 设备CT（运行CT + 间隔CT）
            var deviceCT = runCT.HasValue && intervalCT.HasValue ? runCT.Value + intervalCT.Value : (double?)null;
            logs.Add(Skip($"12 设备CT（运行CT+间隔CT）：{FormatIntervalValue(deviceCT)}"));
            logs.Add(BlankLine());

            // -----End（带时间戳）
            logs.Add(new LogEntry { TimeValue = DateTime.Now, Content = "-----End" });

            return logs;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 从所有相机相关字典中收集检测名称并按数字序号排序
        /// </summary>
        private static List<string> GetAllCameraNames(TimePointCollection tp,
            Dictionary<string, (double AlgoCT, double ResultCT)> cameraCTs)
        {
            var names = new HashSet<string>();
            foreach (var k in tp.CameraTriggerStart.Keys) names.Add(k);
            foreach (var k in tp.CameraTriggerEnd.Keys) names.Add(k);
            foreach (var k in tp.CameraAlgorithmEnd.Keys) names.Add(k);
            foreach (var k in tp.CameraResultEnd.Keys) names.Add(k);
            foreach (var k in cameraCTs.Keys) names.Add(k);

            // 仅计算一次序号，避免在 OrderBy 比较器中反复执行正则
            return names
                .Select(cam =>
                {
                    var match = CameraNumberPattern.Match(cam);
                    return (cam, num: match.Success ? int.Parse(match.Value) : 0);
                })
                .OrderBy(x => x.num)
                .Select(x => x.cam)
                .ToList();
        }

        /// <summary>
        /// 格式化预计算的 CT 值
        /// </summary>
        private static string FormatCTValue(double ct)
        {
            return ct > 0 ? $"{ct:F0}毫秒" : "N/A";
        }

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
            return intervalMs.HasValue ? $"{intervalMs.Value:F0}毫秒" : "N/A";
        }

        #endregion
    }
}

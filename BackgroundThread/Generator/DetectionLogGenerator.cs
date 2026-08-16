using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.StationNode.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Samsun.SGamma.StationNode.BackgroundThread
{
    internal static class DetectionLogGenerator
    {
        private const double TriggerAnomalyMultiplier = 2.0;
        private const double StageStallMultiplier = 2.0;

        /// <summary>检测日志中间隔超过此阈值（毫秒）时追加 ★★★ 后缀</summary>
        private const double DetectionLogIntervalAlertMs = 1000;

        public static string GenerateStartLine(string stationName, DateTime startTime)
        {
            var virtualCodes = LogElementNodeHelper.ExtractVirtualCodesFromGlobalVariables(stationName);
            return BuildStartLine(virtualCodes, startTime);
        }

        public static string GenerateEndLine(DateTime endTime)
        {
            return BuildEndLine(endTime);
        }

        /// <summary>
        /// 生成触发CT行（触发开始到结束的总耗时）
        /// </summary>
        public static string GenerateTriggerCTLog(DateTime firstTriggerTime, DateTime lastTriggerTime)
        {
            var ct = (lastTriggerTime - firstTriggerTime).TotalMilliseconds;
            return $"{FormatTime(lastTriggerTime)}\t\t\t触发CT（耗时：{ct:F0}毫秒）";
        }

        /// <summary>
        /// 生成算法阶段CT行（各算法阶段耗时之和）
        /// </summary>
        public static string GenerateStageCTLog(double totalDurationMs, DateTime displayTime)
        {
            return $"{FormatTime(displayTime)}\t\t\t\t算法阶段CT（耗时：{totalDurationMs:F0}毫秒）";
        }

        /// <summary>
        /// 生成检测CT行（检测总耗时，从首次触发到结果阶段结束）
        /// </summary>
        public static string GenerateDetectionCTLog(DateTime startTime, DateTime endTime)
        {
            var ct = (endTime - startTime).TotalMilliseconds;
            return $"{FormatTime(endTime)}\t\t\t\t\t\t检测CT（耗时：{ct:F0}毫秒）";
        }

        public static string GenerateTriggerLog(List<DateTime> triggers, bool includeHeader = false)
        {
            var sb = new StringBuilder();
            if (triggers.Count == 0)
            {
                sb.AppendLine($"{FormatTime(DateTime.Now)}（无触发事件）");
            }
            else
            {
                for (int i = 0; i < triggers.Count; i++)
                {
                    var intervalInfo = string.Empty;
                    if (i > 0)
                    {
                        var interval = (triggers[i] - triggers[i - 1]).TotalMilliseconds;
                        intervalInfo = $"（间隔：{interval:F0}毫秒）";
                    }
                    sb.AppendLine($"{FormatTime(triggers[i])}触发{i + 1}{intervalInfo}");
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// 生成实时触发日志条目，维护跨调用的触发计数与上一次触发时间
        /// </summary>
        /// <param name="triggerTimes">本次采集到的触发时间列表</param>
        /// <param name="currentCount">当前已写入的触发计数</param>
        /// <param name="lastTime">上一次触发时间（用于计算间隔）</param>
        /// <param name="newCount">更新后的触发计数</param>
        /// <param name="newLastTime">更新后的上一次触发时间</param>
        /// <returns>本次新增的触发日志内容</returns>
        public static string GenerateTriggerLogEntries(
            List<DateTime> triggerTimes, int currentCount, DateTime? lastTime,
            out int newCount, out DateTime? newLastTime)
        {
            var sb = new StringBuilder();
            int count = currentCount;
            DateTime? newLast = lastTime;

            var sortedTimes = triggerTimes.Distinct().OrderBy(t => t).ToList();
            foreach (var t in sortedTimes)
            {
                if (newLast.HasValue && t <= newLast.Value)
                    continue;

                count++;
                var intervalInfo = string.Empty;
                if (newLast.HasValue)
                {
                    var interval = (t - newLast.Value).TotalMilliseconds;
                    intervalInfo = $"（间隔：{interval:F0}毫秒）";
                }
                sb.AppendLine($"{FormatTime(t)}触发{count}{intervalInfo}");
                newLast = t;
            }

            newCount = count;
            newLastTime = newLast;
            return sb.ToString();
        }

        public static string GenerateStageLog(DetectionEvent startEvent, DetectionEvent endEvent, bool isResultStage = false)
        {
            var sb = new StringBuilder();
            if (startEvent == null)
            {
                sb.AppendLine($"{FormatTime(DateTime.Now)}\t（缺少阶段开始事件）");
            }
            else
            {
                var stageName = isResultStage ? "结果阶段" : startEvent.StageName;
                double? durationMs = null;
                if (endEvent != null)
                {
                    durationMs = (endEvent.Time - startEvent.Time).TotalMilliseconds;
                }
                var endTime = endEvent?.Time ?? startEvent.Time;
                var durationText = durationMs.HasValue ? $"{durationMs.Value:F0}" : (endEvent == null ? "缺少结束" : "N/A");
                sb.AppendLine($"{FormatTime(endTime)}{stageName}（耗时：{durationText}毫秒）");
            }
            return sb.ToString();
        }

        public static string GenerateDetectionLog(IReadOnlyList<DetectionEvent> events, string stationName, string detectionName, DateTime startTime, DateTime endTime)
        {
            if (events == null || events.Count == 0)
                return string.Empty;

            var sorted = events.OrderBy(e => e.Time).ToList();
            var triggers = sorted
                .Where(e => e.Type == DetectionEventType.Trigger)
                .Select(e => e.Time)
                .Distinct()
                .OrderBy(t => t)
                .ToList();
            var stagePairs = PairStages(sorted);

            return BuildDetectionLog(triggers, stagePairs, stationName, detectionName, startTime, endTime);
        }

        #region 阶段配对

        private static List<StagePair> PairStages(List<DetectionEvent> sorted)
        {
            var starts = sorted.Where(e => e.Type == DetectionEventType.StageStart).ToList();
            var ends = sorted.Where(e => e.Type == DetectionEventType.StageEnd).ToList();

            var pairs = new List<StagePair>();
            for (int i = 0; i < starts.Count; i++)
            {
                var s = starts[i];
                pairs.Add(new StagePair
                {
                    Start = s,
                    End = ends.FirstOrDefault(e => e.PairIndex == s.PairIndex + 1),
                    IsLastPair = i == starts.Count - 1
                });
            }

            return pairs.OrderBy(p => p.Start.PairIndex).ToList();
        }

        #endregion

        #region 触发日志

        private static string BuildTriggerLog(List<DateTime> triggers, string stationName, string detectionName, DateTime logStartTime, DateTime logEndTime)
        {
            var sb = new StringBuilder();
            var virtualCodes = LogElementNodeHelper.ExtractVirtualCodesFromGlobalVariables(stationName);

            sb.AppendLine(BuildStartLine(virtualCodes, logStartTime));

            if (triggers.Count == 0)
            {
                sb.AppendLine($"{FormatTime(DateTime.Now)}\t（无触发事件）");
            }
            else
            {
                for (int i = 0; i < triggers.Count; i++)
                {
                    var intervalInfo = string.Empty;
                    if (i > 0)
                    {
                        var interval = (triggers[i] - triggers[i - 1]).TotalMilliseconds;
                        intervalInfo = $"（间隔：{interval:F0}毫秒）";
                    }
                    sb.AppendLine($"{FormatTime(triggers[i])}触发{i + 1}{intervalInfo}");
                }

                // 触发CT（触发开始到结束的总耗时）
                sb.AppendLine(GenerateTriggerCTLog(triggers[0], triggers[triggers.Count - 1]));
            }

            sb.AppendLine(BuildEndLine(logEndTime));
            return sb.ToString();
        }

        #endregion

        #region 阶段日志

        private static string BuildStageLog(List<StagePair> stagePairs, string stationName, string detectionName, DateTime logStartTime, DateTime logEndTime)
        {
            var sb = new StringBuilder();
            var virtualCodes = LogElementNodeHelper.ExtractVirtualCodesFromGlobalVariables(stationName);

            sb.AppendLine(BuildStartLine(virtualCodes, logStartTime));

            if (stagePairs.Count == 0)
            {
                sb.AppendLine($"{FormatTime(DateTime.Now)}\t（无阶段事件）");
            }
            else
            {
                var algoPairs = stagePairs.Where(p => !p.IsLastPair && p.Start != null).ToList();

                foreach (var pair in stagePairs)
                {
                    if (pair.Start == null)
                        continue;

                    // 在结果阶段前插入算法阶段CT（各算法阶段耗时之和）
                    if (pair.IsLastPair && algoPairs.Count > 0)
                    {
                        var algoDurationSum = algoPairs.Sum(p => p.Duration?.TotalMilliseconds ?? 0);
                        var lastAlgoEnd = algoPairs.Last().End?.Time ?? algoPairs.Last().Start.Time;
                        sb.AppendLine(GenerateStageCTLog(algoDurationSum, lastAlgoEnd));
                    }

                    var stageName = pair.IsLastPair ? "结果阶段" : pair.StageName;
                    var endTime = pair.End?.Time ?? pair.Start.Time;
                    var durationMs = pair.Duration?.TotalMilliseconds;
                    var durationText = durationMs.HasValue ? $"{durationMs.Value:F0}" : (pair.End == null ? "缺少结束" : "N/A");

                    sb.AppendLine($"{FormatTime(endTime)}{stageName}（耗时：{durationText}毫秒）");
                }
            }

            sb.AppendLine(BuildEndLine(logEndTime));
            return sb.ToString();
        }

        #endregion

        #region 检测日志

        /// <summary>
        /// 生成检测日志单条触发条目（实时写入用）
        /// </summary>
        public static string GenerateDetectionLogTriggerEntry(DateTime triggerTime, int triggerIndex, DateTime? lastNodeTime)
        {
            var intervalInfo = string.Empty;
            var alertSuffix = string.Empty;
            if (lastNodeTime.HasValue)
            {
                var interval = (triggerTime - lastNodeTime.Value).TotalMilliseconds;
                intervalInfo = $"（间隔：{interval:F0}毫秒）";
                if (interval >= DetectionLogIntervalAlertMs)
                    alertSuffix = "★★★";
            }
            return $"{FormatTime(triggerTime)}触发{triggerIndex}{intervalInfo}{alertSuffix}";
        }

        /// <summary>
        /// 生成检测日志单条算法阶段行（实时写入用，带间隔）
        /// </summary>
        /// <param name="stageEndTime">阶段结束时间</param>
        /// <param name="stageName">阶段名称</param>
        /// <param name="lastNodeTime">上一个节点的时间（用于计算间隔）</param>
        public static string GenerateDetectionLogStageEntry(DateTime stageEndTime, string stageName, DateTime? lastNodeTime)
        {
            var alertSuffix = string.Empty;
            double? intervalMs = null;
            if (lastNodeTime.HasValue)
            {
                intervalMs = (stageEndTime - lastNodeTime.Value).TotalMilliseconds;
                if (intervalMs.Value >= DetectionLogIntervalAlertMs)
                    alertSuffix = "★★★";
            }
            return $"{FormatTime(stageEndTime)}\t\t\t{stageName}（间隔：{(intervalMs.HasValue ? $"{intervalMs.Value:F0}" : "N/A")}毫秒）{alertSuffix}";
        }

        /// <summary>
        /// 生成检测日志结果阶段行（结果阶段实时写入用，带间隔）
        /// </summary>
        public static string GenerateDetectionLogResultEntry(DateTime resultEndTime, DateTime? lastNodeTime)
        {
            var alertSuffix = string.Empty;
            double? intervalMs = null;
            if (lastNodeTime.HasValue)
            {
                intervalMs = (resultEndTime - lastNodeTime.Value).TotalMilliseconds;
                if (intervalMs.Value >= DetectionLogIntervalAlertMs)
                    alertSuffix = "★★★";
            }
            return $"{FormatTime(resultEndTime)}\t\t\t结果阶段（间隔：{(intervalMs.HasValue ? $"{intervalMs.Value:F0}" : "N/A")}毫秒）{alertSuffix}";
        }

        /// <summary>
        /// 生成检测日志CT和End行（结果阶段调用，算法阶段和结果阶段行已实时写入）
        /// </summary>
        public static string GenerateDetectionLogStagesAndCT(IReadOnlyList<DetectionEvent> events, DateTime startTime, DateTime endTime)
        {
            if (events == null || events.Count == 0)
                return string.Empty;

            var sb = new StringBuilder();
            sb.AppendLine(GenerateDetectionCTLog(startTime, endTime));
            sb.AppendLine(BuildEndLine(endTime));
            return sb.ToString();
        }

        private static string BuildDetectionLog(List<DateTime> triggers, List<StagePair> stagePairs, string stationName, string detectionName, DateTime logStartTime, DateTime logEndTime)
        {
            var sb = new StringBuilder();
            var virtualCodes = LogElementNodeHelper.ExtractVirtualCodesFromGlobalVariables(stationName);

            sb.AppendLine(BuildStartLine(virtualCodes, logStartTime));

            var algoPairs = stagePairs.Where(p => !p.IsLastPair).ToList();
            var resultPair = stagePairs.FirstOrDefault(p => p.IsLastPair);

            int triggerIdx = 0;
            int stageIdx = 0;
            DateTime? lastNodeTime = null;

            while (triggerIdx < triggers.Count || stageIdx < algoPairs.Count)
            {
                bool useTrigger = triggerIdx < triggers.Count;
                bool useStage = stageIdx < algoPairs.Count;

                if (!useStage || (useTrigger && triggers[triggerIdx] <= (algoPairs[stageIdx].End?.Time ?? algoPairs[stageIdx].Start.Time)))
                {
                    var intervalInfo = string.Empty;
                    var alertSuffix = string.Empty;
                    if (lastNodeTime.HasValue)
                    {
                        var interval = (triggers[triggerIdx] - lastNodeTime.Value).TotalMilliseconds;
                        intervalInfo = $"（间隔：{interval:F0}毫秒）";
                        if (interval >= DetectionLogIntervalAlertMs)
                            alertSuffix = "★★★";
                    }
                    sb.AppendLine($"{FormatTime(triggers[triggerIdx])}触发{triggerIdx + 1}{intervalInfo}{alertSuffix}");
                    lastNodeTime = triggers[triggerIdx];
                    triggerIdx++;
                }
                else
                {
                    var pair = algoPairs[stageIdx];
                    if (pair.Start == null)
                    {
                        stageIdx++;
                        continue;
                    }

                    var endTime = pair.End?.Time ?? pair.Start.Time;
                    double? intervalMs = null;
                    var alertSuffix = string.Empty;
                    if (lastNodeTime.HasValue)
                    {
                        intervalMs = (endTime - lastNodeTime.Value).TotalMilliseconds;
                        if (intervalMs.Value >= DetectionLogIntervalAlertMs)
                            alertSuffix = "★★★";
                    }

                    sb.AppendLine($"{FormatTime(endTime)}\t\t\t{pair.StageName}（间隔：{(intervalMs.HasValue ? $"{intervalMs.Value:F0}" : "N/A")}毫秒）{alertSuffix}");
                    lastNodeTime = endTime;
                    stageIdx++;
                }
            }

            if (resultPair != null && resultPair.Start != null)
            {
                var endTime = resultPair.End?.Time ?? resultPair.Start.Time;
                double? intervalMs = null;
                var alertSuffix = string.Empty;
                if (lastNodeTime.HasValue)
                {
                    intervalMs = (endTime - lastNodeTime.Value).TotalMilliseconds;
                    if (intervalMs.Value >= DetectionLogIntervalAlertMs)
                        alertSuffix = "★★★";
                }

                sb.AppendLine($"{FormatTime(endTime)}\t\t\t结果阶段（间隔：{(intervalMs.HasValue ? $"{intervalMs.Value:F0}" : "N/A")}毫秒）{alertSuffix}");
            }

            // 检测CT（检测总耗时，从开始到结束）
            sb.AppendLine(GenerateDetectionCTLog(logStartTime, logEndTime));

            sb.AppendLine(BuildEndLine(logEndTime));
            return sb.ToString();
        }

        #endregion

        #region 辅助方法

        private static string BuildStartLine(List<string> virtualCodes, DateTime time)
        {
            var codesText = virtualCodes != null && virtualCodes.Count > 0
                ? $"（虚拟码：{string.Join("、", virtualCodes)}）"
                : string.Empty;
            return $"\r\n\r\n\r\n{FormatTime(time)}-----Start{codesText}";
        }

        private static string BuildEndLine(DateTime time)
        {
            return $"{FormatTime(time)}-----End";
        }

        private static string FormatTime(DateTime time)
        {
            return $"【{time:HH时mm分ss秒fff毫秒}】";
        }

        #endregion
    }
}

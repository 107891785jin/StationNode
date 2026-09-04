using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.BackgroundThread.Models;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 结束流程第2步（索引 1，重置结束信号）处理器：
    /// 遍历图像取消节点统计多触发/漏触发与触发状态、维护触发异常滑动窗口监控，
    /// 并在主日志行/输出消息上追加触发状态与详情。
    /// </summary>
    internal sealed class EndResetSignalPhaseHandler : PhaseHandler
    {
        public EndResetSignalPhaseHandler(ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
            : base(ctx, config, cancellation)
        {
        }

        public override int StartIndex => 1;

        public override string PhaseName => "结束复位信号";

        /// <summary>前处理：统计触发状态与多/漏触发详情，并维护触发异常滑动窗口</summary>
        public override void OnPreRun()
        {
            Ctx.TriggeredState = 1;

            var scope = Ctx.VariableScope;
            var token = Ctx.Cancellation;
            var node = Ctx.Node;
            // Preorder 覆盖前序遍历：返回 false 即终止整树遍历。
            // 走到「当前日志节点」时停止，只统计其前方已排布的图像取消节点，
            // 避免误计入当前节点之后/其它子树的 ImageCaptureCancel 节点。
            Ctx.TaskTree?.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (ReferenceEquals(r, node))
                    return false;

                if (r.NodeType == "ImageCaptureCancel" && r.IsEnable)
                {
                    var outputs = r.GetOutputs();
                    var name = r.Name;

                    var cancelNum = (scope.WaitVariable(token, outputs[1], 1) as SwNumberVariableValue)?.Result ?? -9999; // 取消拍照数量
                    var cacheNum = (scope.WaitVariable(token, outputs[2], 1) as SwNumberVariableValue)?.Result ?? -9999;  // 相机缓存数量
                    var imageStatus = (scope.WaitVariable(token, outputs[3], 1) as SwNumberVariableValue)?.Result ?? -9999; // 触发状态 1正常 2多触发 3漏触发

                    // 只要有一个不是1（正常），就标记为异常状态
                    if ((int)imageStatus != 1)
                        Ctx.TriggeredState = (int)imageStatus;

                    // 收集每个任务的触发详情
                    if (cacheNum > 0)
                        Ctx.TriggerDetails.Add((name, 2, (int)cacheNum)); // 2=多触发

                    if (cancelNum > 0)
                        Ctx.TriggerDetails.Add((name, 3, (int)cancelNum)); // 3=漏触发
                }
                return true;
            }));

            // 触发异常监控：非正常状态(2=多触发 or 3=漏触发)累计异常次数
            CheckTriggerExceptionMonitor();
        }

        /// <summary>追加到主日志行的触发状态后缀</summary>
        public override string BuildLogSuffix()
        {
            string stateDesc = Ctx.TriggeredState == 1 ? "正常" : "异常";
            return $"（触发状态：{stateDesc}）";
        }

        /// <summary>面向用户的输出消息（不追加 logContent，只输出触发状态与详情）</summary>
        public override void BuildOutputMessage(StringBuilder sb, string logContent)
        {
            string stateDesc = Ctx.TriggeredState == 1 ? "正常" : "异常";
            sb.AppendLine($"触发状态：{stateDesc}");
            foreach (var d in Ctx.TriggerDetails)
            {
                string statusText = d.Status == 2 ? "多触发" : "漏触发";
                sb.AppendLine($"{{{d.TaskName}}}{statusText}{d.Count}次");
            }
        }

        /// <summary>在主日志行之后追加触发异常详情行（6制表符缩进，任务名用{}包裹）</summary>
        public override void BuildExtraEntries(IList<LogEntry> entries, DateTime logTime)
        {
            foreach (var d in Ctx.TriggerDetails)
            {
                string statusText = d.Status == 2 ? "多触发" : "漏触发";
                entries.Add(new LogEntry
                {
                    TimeValue = logTime,
                    Content = $"\t\t\t\t\t\t{{{d.TaskName}}}{statusText}{d.Count}次",
                    SkipTimeStamp = true
                });
            }
        }

        /// <summary>滑动窗口触发异常监控：窗口内异常数达阈值时置连续异常报警并清理窗口</summary>
        private void CheckTriggerExceptionMonitor()
        {
            if (StartUp.ParamModel == null || !StartUp.ParamModel.TriggerMonitorEnabled)
                return;

            var stationName = Ctx.StationName ?? "未知工位";
            int totalRounds = StartUp.ParamModel.TriggerMonitorTotalRounds > 0 ? StartUp.ParamModel.TriggerMonitorTotalRounds : 5;
            int threshold = StartUp.ParamModel.TriggerMonitorExceptionThreshold > 0 ? StartUp.ParamModel.TriggerMonitorExceptionThreshold : 3;

            bool isException = Ctx.TriggeredState != 1;

            int windowExceptionCount;
            var windows = ProcessFlowState.TriggerExceptionWindows;
            {
                if (!windows.TryGetValue(stationName, out var window))
                {
                    window = new Queue<bool>();
                    if (!windows.TryAdd(stationName, window))
                        windows.TryGetValue(stationName, out window);
                }

                window.Enqueue(isException);
                while (window.Count > totalRounds)
                    window.Dequeue();

                windowExceptionCount = window.Count(v => v);

                if (windowExceptionCount >= threshold)
                {
                    Ctx.ContinuousExceptionAlarm = true;
                    windows.TryRemove(stationName, out _);
                }
                else
                {
                    if (window.Count >= totalRounds && windowExceptionCount == 0 && !isException)
                        windows.TryRemove(stationName, out _);
                }
            }
        }
    }
}
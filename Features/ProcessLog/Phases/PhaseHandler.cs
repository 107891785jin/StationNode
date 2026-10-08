using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.State;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Phases
{
    /// <summary>
    /// 流程日志阶段/节点处理器基类。
    /// 一个处理器实例内聚"阶段定义"与其"阶段动作"：
    ///   - 定义：起始/结束节点索引（StartIndex/EndIndex）、是否参与超时监控（IsPhase）、阶段名（PhaseName）、超时配置（GetTimeout）
    ///   - 动作：前置处理（OnPreRun）、日志后缀（BuildLogSuffix）、附加日志行（BuildExtraEntries）、输出消息（BuildOutputMessage）
    /// 调度器不再按 index==N 硬编码分支，而按注册表定位处理器并调用对应钩子。
    /// </summary>
    internal abstract class PhaseHandler
    {
        /// <summary>执行上下文（含服务依赖与单次执行动态状态）</summary>
        protected ProcessContext Ctx;
        /// <summary>配置</summary>
        protected IConfig Config;
        /// <summary>取消令牌</summary>
        protected CancellationTokenSource Cancellation;

        protected PhaseHandler(ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
        {
            Ctx = ctx;
            Config = config;
            Cancellation = cancellation;
        }

        /// <summary>起始节点索引（CurrentIndex）</summary>
        public abstract int StartIndex { get; }

        /// <summary>结束节点索引（仅阶段类有实际含义）</summary>
        public virtual int EndIndex => StartIndex;

        /// <summary>是否参与阶段超时监控</summary>
        public virtual bool IsPhase => false;

        /// <summary>阶段标识/显示名（汇总/Mes/分档/输出…）</summary>
        public virtual string PhaseName => GetType().Name;

        /// <summary>本阶段超时配置（毫秒），返回 0 表示不检查</summary>
        public virtual int GetTimeout() => 0;

        #region 动作钩子

        /// <summary>执行前动作（如重置触发计数、统计多触发/漏触发）</summary>
        public virtual void OnPreRun() { }

        /// <summary>日志内容后缀（虚拟码、触发状态、分档等），返回空表示无附加</summary>
        public virtual string BuildLogSuffix() => string.Empty;

        /// <summary>追加附加日志行（已含主行，如 SG/Ai 保存、触发异常详情）</summary>
        public virtual void BuildExtraEntries(IList<LogEntry> entries, DateTime logTime) { }

        /// <summary>
        /// 构建「触发状态信息」输出（默认为空；结束复位信号等阶段覆写以输出触发状态与详情）。
        /// 日志内容由「打印内容」输出单独承载，不在此追加。
        /// </summary>
        public virtual void BuildOutputMessage(StringBuilder sb, string logContent)
        {
        }

        #endregion

        #region 阶段超时

        /// <summary>阶段开始：记录起始时刻（含总量上限裁剪）</summary>
        public virtual void OnPhaseStart(DateTime time)
        {
            string station = Ctx.StationName ?? "默认工位";
            string key = PhaseName;
            ProcessFlowState.PhaseStartTimes[(station, key)] = time;

            const int maxEntries = 256;
            if (ProcessFlowState.PhaseStartTimes.Count > maxEntries)
            {
                var oldest = ProcessFlowState.PhaseStartTimes.MinBy(kv => kv.Value);
                if (oldest.Key != default)
                    ProcessFlowState.PhaseStartTimes.TryRemove(oldest.Key, out _);
            }
        }

        /// <summary>阶段结束：若超时则写入警告日志</summary>
        public virtual void OnPhaseEnd(DateTime time)
        {
            int timeoutMs = GetTimeout();
            if (timeoutMs <= 0)
                return;

            string station = Ctx.StationName ?? "默认工位";
            string key = PhaseName;
            if (!ProcessFlowState.PhaseStartTimes.TryRemove((station, key), out var startTime))
                return;

            double elapsedMs = (time - startTime).TotalMilliseconds;
            if (elapsedMs > timeoutMs)
            {
                string warningContent = $"\n警告：{PhaseName}阶段超时！（{elapsedMs:F0}ms）";
                SubmitWarning(station, warningContent, time);
            }
        }

        /// <summary>写入超时警告日志</summary>
        protected void SubmitWarning(string stationName, string content, DateTime logTime)
        {
            var entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = logTime, Content = content }
            };

            var logRequest = new LogWriteRequest
            {
                OutputRootDirectory = Helpers.LogElementNodeHelper.LogRootDirectory,
                StationName = stationName,
                LogType = "警告日志",
                Entries = entries
            };
            LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
        }

        #endregion
    }
}
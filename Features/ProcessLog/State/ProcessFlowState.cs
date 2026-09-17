using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Samsun.SGamma.StationNode.Features.ProcessLog.Phases;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.State
{
    /// <summary>
    /// 流程日志处理器的跨执行静态状态。
    /// 阶段开始时刻缓存与触发异常滑动窗口为多工位/多实例共享，
    /// 使用线程安全集合 + 上限裁剪/残留键清理，由流程重置（复位）时统一清空。
    /// </summary>
    internal static class ProcessFlowState
    {
        /// <summary>
        /// 阶段开始时刻记录：(工位名, 阶段标识) → 开始时刻
        /// </summary>
        public static readonly ConcurrentDictionary<(string, string), DateTime> PhaseStartTimes = new();

        /// <summary>
        /// 触发异常滑动窗口监控：(工位名) → TriggerExceptionWindow
        /// 每个窗口内部带锁保证线程安全，不再直接暴露 Queue<bool>
        /// </summary>
        public static readonly ConcurrentDictionary<string, TriggerExceptionWindow> TriggerExceptionWindows = new();

        /// <summary>
        /// 清理全部静态缓存，由流程日志节点在流程重置/复位时调用
        /// </summary>
        public static void Clear()
        {
            PhaseStartTimes.Clear();
            foreach (var window in TriggerExceptionWindows.Values)
                window.Clear();
            TriggerExceptionWindows.Clear();
        }
    }
}
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Core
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
        /// 触发异常滑动窗口监控：(工位名) → 最近N轮异常状态队列（true=异常，false=正常）
        /// </summary>
        public static readonly ConcurrentDictionary<string, Queue<bool>> TriggerExceptionWindows = new();

        /// <summary>
        /// 清理全部静态缓存，由流程日志节点在流程重置/复位时调用
        /// </summary>
        public static void Clear()
        {
            PhaseStartTimes.Clear();
            TriggerExceptionWindows.Clear();
        }
    }
}
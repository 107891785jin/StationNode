using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Runtime.Execution
{
    /// <summary>
    /// 按流程位置(流程类型, 节点索引) → 目标值的索引映射表。
    /// 集中原本散落在各节点内的 switch 查表，避免在节点逻辑中重复维护魔数。
    /// </summary>
    public static class FlowIndexMap
    {
        /// <summary>
        /// 状态判断节点的期望状态值：
        /// 开始流程：第1个=1，第2个=2，第3个=0；结束流程：第1个=0，第2个=2，第3个=1；其他返回 -1（默认执行）。
        /// </summary>
        public static double StatusExpected(ProcessType type, int index) => (type, index) switch
        {
            (ProcessType.Start, 0) => 1,
            (ProcessType.Start, 1) => 2,
            (ProcessType.Start, 2) => 0,
            (ProcessType.End, 0) => 0,
            (ProcessType.End, 1) => 2,
            (ProcessType.End, 2) => 1,
            _ => -1
        };

        /// <summary>
        /// 信号发送节点的发送值：第1个=3，第2个=4，第3个=2，其他=0。
        /// </summary>
        public static double SignalSendValue(int index) => index switch
        {
            0 => 3,
            1 => 4,
            2 => 2,
            _ => 0
        };
    }
}
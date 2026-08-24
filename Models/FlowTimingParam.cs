namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 流程级共享的耗时参数（同一流程内的耗时节点共用一套）。
    /// 通过 <see cref="Helpers.TimingParamStore"/> 按流程 TaskId 读写与持久化。
    /// </summary>
    public class FlowTimingParam
    {
        /// <summary>耗时打印阈值（毫秒），大于此值才打印单次记录，-1代表全打印</summary>
        public int ThresholdMs { get; set; } = -1;

        /// <summary>耗时统计打印间隔（每隔多少次执行打印一次最小/最大/平均值）</summary>
        public int StatisticsInterval { get; set; } = 100;

        public FlowTimingParam()
        {
        }

        public FlowTimingParam(FlowTimingParam other)
        {
            if (other == null)
                return;
            ThresholdMs = other.ThresholdMs;
            StatisticsInterval = other.StatisticsInterval;
        }
    }
}
namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 日志参数模型，供节点执行时读取超时配置和开关
    /// </summary>
    public class LogParamModel
    {
        /// <summary>汇总阶段超时阈值（毫秒）</summary>
        public int SummaryTimeout { get; set; } = 1000;
        /// <summary>Mes阶段超时阈值（毫秒）</summary>
        public int MesTimeout { get; set; } = 1000;
        /// <summary>分档阶段超时阈值（毫秒）</summary>
        public int GradeTimeout { get; set; } = 1000;
        /// <summary>输出阶段超时阈值（毫秒）</summary>
        public int OutputTimeout { get; set; } = 1000;
        /// <summary>触发异常滑动窗口监控启用</summary>
        public bool TriggerMonitorEnabled { get; set; } = true;
        /// <summary>触发异常监控窗口轮次</summary>
        public int TriggerMonitorTotalRounds { get; set; } = 5;
        /// <summary>触发异常监控阈值</summary>
        public int TriggerMonitorExceptionThreshold { get; set; } = 3;
        /// <summary>流程日志打印开关</summary>
        public bool ProcessLogEnabled { get; set; } = true;
        /// <summary>检测日志打印开关</summary>
        public bool DetectionLogEnabled { get; set; } = true;
        /// <summary>耗时日志打印开关</summary>
        public bool TimingLogEnabled { get; set; } = true;
        /// <summary>耗时日志打印阈值（毫秒），大于此值才打印单次记录，-1代表全打印</summary>
        public int TimingThresholdMs { get; set; } = -1;
        /// <summary>耗时统计打印间隔（每隔多少次执行打印一次最小/最大/平均值）</summary>
        public int TimingStatisticsInterval { get; set; } = 100;
        /// <summary>调试日志打印开关</summary>
        public bool DebugLogEnabled { get; set; } = true;
        /// <summary>调试日志异步写入开关（默认开启，关闭后同步写入以防崩溃丢日志）</summary>
        public bool DebugAsyncWrite { get; set; } = true;
    }
}

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 日志参数在项目配置中的分区与键名统一常量，避免读取/写入两侧硬编码重复导致键名漂移
    /// </summary>
    public static class LogParamKeys
    {
        /// <summary>日志参数的配置分区名</summary>
        public const string Section = "日志参数";

        public const string SummaryTimeout = "汇总超时(毫秒)";
        public const string MesTimeout = "Mes超时(毫秒)";
        public const string GradeTimeout = "分档超时(毫秒)";
        public const string OutputTimeout = "输出超时(毫秒)";
        public const string TriggerMonitorEnabled = "触发监控启用";
        public const string TriggerMonitorTotalRounds = "触发监控轮次";
        public const string TriggerMonitorExceptionThreshold = "触发监控阈值";
        public const string ProcessLogEnabled = "流程日志启用";
        public const string DetectionLogEnabled = "检测日志启用";
        public const string TimingLogEnabled = "耗时日志启用";
        public const string DebugLogEnabled = "调试日志启用";
        public const string DebugAsyncWrite = "调试异步写入";
    }
}
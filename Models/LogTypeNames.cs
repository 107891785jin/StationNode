namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 日志类型名称与特殊工位名的统一常量，避免散落各处导致命名漂移
    /// </summary>
    public static class LogTypeNames
    {
        public const string ProcessLog = "流程日志";
        public const string DetectionLog = "检测日志";
        public const string StageLog = "阶段日志";
        public const string TriggerLog = "触发日志";
        public const string TimingLog = "耗时日志";
        public const string DebugLog = "调试日志";
        public const string BinRequestLog = "分档请求";
        public const string BinCheckLog = "分档校验";

        /// <summary>写所有工位文件时使用的公共工位名</summary>
        public const string CommonStation = "公共";
    }
}
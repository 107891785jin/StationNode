namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 节点默认名称统一常量，避免各节点类中硬编码字符串导致命名漂移
    /// 注意：赋值时仍需要 .ToLanguage() 进行本地化
    /// </summary>
    public static class NodeNames
    {
        /// <summary>
        /// 界面显示名（窗口标题、工厂工具名）中的工位前缀
        /// </summary>
        public const string DisplayStationPrefix = "[工位] ";

        public const string ProcessLog = "流程节点";
        public const string AlgorithmStage = "算法阶段";
        public const string StatusJudge = "流程状态判断";
        public const string StatusSet = "流程状态设置";
        public const string VirtualCodeSet = "虚拟码设置";
        public const string VirtualCodeReset = "虚拟码重置";
        public const string SignalJudge = "信号判断";
        public const string SignalSend = "信号发送";
        public const string SendBinSignal = "分档信号发送";
        public const string SendBinRequest = "分档请求";
        public const string SendBinCheck = "分档校验";
        public const string SendSummaryQueue = "汇总队列发送";
        public const string ReceiveSummaryQueue = "汇总队列接收";
        public const string ClearSummaryQueue = "汇总队列清空";
        public const string ResetProcess = "流程复位";
        public const string Warning = "警告节点";
        public const string Exception = "异常节点";
        public const string Timing = "耗时节点";
        public const string Debug = "调试节点";
    }
}
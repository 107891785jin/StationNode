using Samsun.SGamma.SDK;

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
        /// <summary>调试日志打印开关</summary>
        public bool DebugLogEnabled { get; set; } = true;

        /// <summary>
        /// 从项目配置读取并覆盖当前参数（缺失的键保留现有默认值）
        /// </summary>
        public void ReadFrom(IConfig config)
        {
            if (config == null)
                return;

            SummaryTimeout = config.ReadConfig(LogParamKeys.Section, LogParamKeys.SummaryTimeout, SummaryTimeout);
            MesTimeout = config.ReadConfig(LogParamKeys.Section, LogParamKeys.MesTimeout, MesTimeout);
            GradeTimeout = config.ReadConfig(LogParamKeys.Section, LogParamKeys.GradeTimeout, GradeTimeout);
            OutputTimeout = config.ReadConfig(LogParamKeys.Section, LogParamKeys.OutputTimeout, OutputTimeout);
            TriggerMonitorEnabled = config.ReadConfig(LogParamKeys.Section, LogParamKeys.TriggerMonitorEnabled, TriggerMonitorEnabled);
            TriggerMonitorTotalRounds = config.ReadConfig(LogParamKeys.Section, LogParamKeys.TriggerMonitorTotalRounds, TriggerMonitorTotalRounds);
            TriggerMonitorExceptionThreshold = config.ReadConfig(LogParamKeys.Section, LogParamKeys.TriggerMonitorExceptionThreshold, TriggerMonitorExceptionThreshold);
            ProcessLogEnabled = config.ReadConfig(LogParamKeys.Section, LogParamKeys.ProcessLogEnabled, ProcessLogEnabled);
            // 检测日志跟随流程日志总开关；耗时/调试日志保留独立开关（时间日志由流程+检测日志生成，无需独立开关）
            DetectionLogEnabled = ProcessLogEnabled;
            TimingLogEnabled = config.ReadConfig(LogParamKeys.Section, LogParamKeys.TimingLogEnabled, TimingLogEnabled);
            DebugLogEnabled = config.ReadConfig(LogParamKeys.Section, LogParamKeys.DebugLogEnabled, DebugLogEnabled);
        }

        /// <summary>
        /// 将当前参数写入项目配置
        /// </summary>
        public void WriteTo(IConfig config)
        {
            if (config == null)
                return;

            config.WriteConfig(LogParamKeys.Section, LogParamKeys.SummaryTimeout, SummaryTimeout);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.MesTimeout, MesTimeout);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.GradeTimeout, GradeTimeout);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.OutputTimeout, OutputTimeout);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.TriggerMonitorEnabled, TriggerMonitorEnabled);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.TriggerMonitorTotalRounds, TriggerMonitorTotalRounds);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.TriggerMonitorExceptionThreshold, TriggerMonitorExceptionThreshold);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.ProcessLogEnabled, ProcessLogEnabled);
            // 检测日志跟随流程日志总开关
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.DetectionLogEnabled, ProcessLogEnabled);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.TimingLogEnabled, TimingLogEnabled);
            config.WriteConfig(LogParamKeys.Section, LogParamKeys.DebugLogEnabled, DebugLogEnabled);
        }
    }
}

using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 节点默认名称与界面显示名统一常量，避免各节点类中硬编码字符串导致命名漂移。
    /// 全部以**表达式体属性**提供：每次访问都按当前语言实时调用 ToLanguage()，
    /// 语言切换后重新构造的窗口/按钮/工具列表即可拿到新语言（与工厂 GetDisplayName 的动态求值行为一致）。
    /// </summary>
    public static class NodeNames
    {
        /// <summary>
        /// 界面显示名（窗口标题、工厂工具名）中的工位前缀
        /// </summary>
        public static string DisplayStationPrefix => "[工位] ".ToLanguage();

        public static string ProcessLog => "流程节点".ToLanguage();
        public static string ProcessStage => "流程阶段".ToLanguage();
        public static string DetectionStage => "检测阶段".ToLanguage();
        public static string StatusJudge => "流程状态判断".ToLanguage();
        public static string StatusSet => "流程状态设置".ToLanguage();
        public static string VirtualCodeSet => "虚拟码设置".ToLanguage();
        public static string VirtualCodeReset => "虚拟码重置".ToLanguage();
        public static string SignalJudge => "信号判断".ToLanguage();
        public static string SignalSend => "信号发送".ToLanguage();
        public static string SendBinSignal => "分档信号发送".ToLanguage();
        public static string SendBinRequest => "分档请求".ToLanguage();
        public static string SendSummaryQueue => "汇总队列发送".ToLanguage();
        public static string ReceiveSummaryQueue => "汇总队列接收".ToLanguage();
        public static string ClearSummaryQueue => "汇总队列清空".ToLanguage();
        public static string ResetProcess => "流程复位".ToLanguage();
        public static string Warning => "警告节点".ToLanguage();
        public static string Exception => "异常节点".ToLanguage();
        public static string Timing => "耗时节点".ToLanguage();
        public static string Debug => "调试节点".ToLanguage();

        /// <summary>工位参数（入口按钮/窗口标题）</summary>
        public static string StationParam => "工位参数".ToLanguage();

        /// <summary>工位设置（入口按钮/窗口标题）</summary>
        public static string StationSetting => "工位设置".ToLanguage();

        #region 界面词（工位参数/工位设置窗口等 code-behind 统一引用，避免散落字面量）

        /// <summary>页签 · 参数</summary>
        public static string TabParameter => "参数".ToLanguage();

        /// <summary>页签 · 说明</summary>
        public static string TabDoc => "说明".ToLanguage();

        /// <summary>日志开关</summary>
        public static string LogSwitchTitle => "日志开关".ToLanguage();

        /// <summary>流程日志</summary>
        public static string ProcessLogSwitch => "流程日志".ToLanguage();

        /// <summary>耗时日志</summary>
        public static string TimingLogSwitch => "耗时日志".ToLanguage();

        /// <summary>调试日志</summary>
        public static string DebugLogSwitch => "调试日志".ToLanguage();

        /// <summary>日志目录</summary>
        public static string OpenLogDir => "日志目录".ToLanguage();

        /// <summary>阶段超时设置（毫秒）</summary>
        public static string TimeoutSectionTitle => "阶段超时设置（毫秒）".ToLanguage();

        /// <summary>汇总超时</summary>
        public static string SummaryTimeoutText => "汇总超时".ToLanguage();

        /// <summary>Mes超时</summary>
        public static string MesTimeoutText => "Mes超时".ToLanguage();

        /// <summary>分档超时</summary>
        public static string GradeTimeoutText => "分档超时".ToLanguage();

        /// <summary>输出超时</summary>
        public static string OutputTimeoutText => "输出超时".ToLanguage();

        /// <summary>连续触发异常监控</summary>
        public static string TriggerMonitorTitle => "连续触发异常监控".ToLanguage();

        /// <summary>启用</summary>
        public static string Enable => "启用".ToLanguage();

        /// <summary>监控轮次</summary>
        public static string MonitorRounds => "监控轮次".ToLanguage();

        /// <summary>异常阈值</summary>
        public static string MonitorThreshold => "异常阈值".ToLanguage();

        /// <summary>工位设备配置</summary>
        public static string DeviceConfigTitle => "工位设备配置".ToLanguage();

        /// <summary>序号</summary>
        public static string IndexColumn => "序号".ToLanguage();

        /// <summary>工位名称</summary>
        public static string StationNameColumn => "工位名称".ToLanguage();

        /// <summary>类型</summary>
        public static string TypeColumn => "类型".ToLanguage();

        /// <summary>设备</summary>
        public static string DeviceColumn => "设备".ToLanguage();

        /// <summary>信号监控(ms)</summary>
        public static string SignalMonitorColumn => "信号监控(ms)".ToLanguage();

        /// <summary>互斥流程</summary>
        public static string MutualFlowColumn => "互斥流程".ToLanguage();

        /// <summary>阶段超时(秒)</summary>
        public static string StageTimeoutColumn => "阶段超时(秒)".ToLanguage();

        /// <summary>模板工位</summary>
        public static string TemplateStation => "模板工位".ToLanguage();

        /// <summary>新增工位复制流程的模板：</summary>
        public static string TemplateDesc => "新增工位复制流程的模板：".ToLanguage();

        /// <summary>工位管理</summary>
        public static string StationManage => "工位管理".ToLanguage();

        /// <summary>新增</summary>
        public static string Add => "新增".ToLanguage();

        /// <summary>删除</summary>
        public static string Delete => "删除".ToLanguage();

        /// <summary>产品数</summary>
        public static string ProductCountColumn => "产品数".ToLanguage();

        /// <summary>检测数</summary>
        public static string DetectionCountColumn => "检测数".ToLanguage();

        /// <summary>取消</summary>
        public static string Cancel => "取消".ToLanguage();

        /// <summary>添加</summary>
        public static string AddConfirm => "添加".ToLanguage();

        /// <summary>保存</summary>
        public static string Save => "保存".ToLanguage();

        /// <summary>工位设备配置提示（为各工位指定设备后…）</summary>
        public static string DeviceConfigTip =>
            "提示：为各工位指定设备后，对应工位中的信号交互节点将直接读取该设备，无需在节点上单独选择；信号监控延时（毫秒）由信号判断节点直接读取，也不在节点上单独配置。".ToLanguage();

        /// <summary>工位表格说明（每个工位独立配置产品数…）</summary>
        public static string StationGridDesc =>
            "每个工位独立配置产品数（虚拟码个数）与检测数（检测流程个数）；\n工位名称作为全局变量和队列组的前缀（如 [工位A]开始信号地址）；\n新增工位将按模板工位复制开始/结束/检测流程。".ToLanguage();

        #endregion
    }
}
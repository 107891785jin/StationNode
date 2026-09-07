using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.StationNode.Helpers
{
    /// <summary>
    /// SDK 服务定位器：统一"首次访问时 Resolve 一次、之后复用"的缓存逻辑，
    /// 消除 LogElementNodeHelper / VariableHelper 等辅助类中的重复实现
    /// </summary>
    internal static class SdkServices
    {
        private static IVariableScope _variableScope;
        private static IGlobalVariableManager _globalVariableManager;
        private static ISystemVariableManager _systemVariableManager;
        private static IWorkflowDesigner _workflowDesigner;
        private static IConfig _config;
        private static IRunner _runner;
        private static IDataQueueManager _dataQueueManager;
        private static IDeviceDriverManager _deviceDriverManager;
        private static ISGammaMainWin _sGammaMainWin;
        private static IResultOutputCache _resultOutputCache;
        private static IResultOutputManager _resultOutputManager;

        /// <summary>缓存的变量作用域（首次访问时 Resolve，之后复用）</summary>
        public static IVariableScope VariableScope =>
            _variableScope ??= ContainerBuilderHelper.Resolve<IVariableScope>();

        /// <summary>缓存的全局变量管理器（首次访问时 Resolve，之后复用）</summary>
        public static IGlobalVariableManager GlobalVariableManager =>
            _globalVariableManager ??= ContainerBuilderHelper.Resolve<IGlobalVariableManager>();

        /// <summary>缓存的系统变量管理器（首次访问时 Resolve，之后复用）</summary>
        public static ISystemVariableManager SystemVariableManager =>
            _systemVariableManager ??= ContainerBuilderHelper.Resolve<ISystemVariableManager>();

        /// <summary>缓存的工作流设计器（首次访问时 Resolve，之后复用）</summary>
        public static IWorkflowDesigner WorkflowDesigner =>
            _workflowDesigner ??= ContainerBuilderHelper.Resolve<IWorkflowDesigner>();

        /// <summary>缓存的配置对象（首次访问时 Resolve，之后复用）</summary>
        public static IConfig Config =>
            _config ??= ContainerBuilderHelper.Resolve<IConfig>();

        /// <summary>缓存的流程执行器（首次访问时 Resolve，之后复用）</summary>
        public static IRunner Runner =>
            _runner ??= ContainerBuilderHelper.Resolve<IRunner>();

        /// <summary>缓存的数据队列管理器（首次访问时 Resolve，之后复用）</summary>
        public static IDataQueueManager DataQueueManager =>
            _dataQueueManager ??= ContainerBuilderHelper.Resolve<IDataQueueManager>();

        /// <summary>缓存的设备驱动管理器（首次访问时 Resolve，之后复用）</summary>
        public static IDeviceDriverManager DeviceDriverManager =>
            _deviceDriverManager ??= ContainerBuilderHelper.Resolve<IDeviceDriverManager>();

        /// <summary>缓存的主窗口（首次访问时 Resolve，之后复用）</summary>
        public static ISGammaMainWin SGammaMainWin =>
            _sGammaMainWin ??= ContainerBuilderHelper.Resolve<ISGammaMainWin>();

        /// <summary>缓存的结果输出缓存（首次访问时 Resolve，之后复用）</summary>
        public static IResultOutputCache ResultOutputCache =>
            _resultOutputCache ??= ContainerBuilderHelper.Resolve<IResultOutputCache>();

        /// <summary>缓存的结果输出管理器（首次访问时 Resolve，之后复用）</summary>
        public static IResultOutputManager ResultOutputManager =>
            _resultOutputManager ??= ContainerBuilderHelper.Resolve<IResultOutputManager>();
    }
}
using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Runtime.Abstractions;
using Samsun.SGamma.StationNode.Runtime.SGamma;

namespace Samsun.SGamma.StationNode.Compatibility
{
    /// <summary>
    /// SDK 服务定位器（Legacy compatibility facade. 新代码禁止依赖）。
    /// 内部统一委托 <see cref="IStationRuntime.Current"/>，由 StationRuntime 负责 Resolve 并缓存 SDK 服务。
    /// 老代码通过本类访问的服务行为保持不变；新代码应优先依赖 IStationRuntime，不再直接使用 SdkServices.xxx。
    /// </summary>
    internal static class SdkServices
    {
        /// <summary>底层工位运行时（单一入口）</summary>
        private static IStationRuntime Runtime => StationRuntime.Current;

        /// <summary>缓存的变量作用域</summary>
        public static IVariableScope VariableScope => Runtime.VariableScope;

        /// <summary>缓存的全局变量管理器</summary>
        public static IGlobalVariableManager GlobalVariableManager => Runtime.GlobalVariableManager;

        /// <summary>缓存的系统变量管理器</summary>
        public static ISystemVariableManager SystemVariableManager => Runtime.SystemVariableManager;

        /// <summary>缓存的工作流设计器</summary>
        public static IWorkflowDesigner WorkflowDesigner => Runtime.WorkflowDesigner;

        /// <summary>缓存的配置对象</summary>
        public static IConfig Config => Runtime.Config;

        /// <summary>缓存的流程执行器</summary>
        public static IRunner Runner => Runtime.Runner;

        /// <summary>缓存的数据队列管理器</summary>
        public static IDataQueueManager DataQueueManager => Runtime.DataQueueManager;

        /// <summary>缓存的设备驱动管理器</summary>
        public static IDeviceDriverManager DeviceDriverManager => Runtime.DeviceDriverManager;

        /// <summary>缓存的主窗口</summary>
        public static ISGammaMainWin SGammaMainWin => Runtime.MainWindow;

        /// <summary>缓存的结果输出缓存</summary>
        public static IResultOutputCache ResultOutputCache => Runtime.ResultOutputCache;

        /// <summary>缓存的结果输出管理器</summary>
        public static IResultOutputManager ResultOutputManager => Runtime.ResultOutputManager;
    }
}
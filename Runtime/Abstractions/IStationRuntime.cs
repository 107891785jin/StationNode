using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Runtime.Abstractions
{
    /// <summary>
    /// 工位运行时边界：集中暴露插件所需的 SGamma SDK 核心服务。
    /// 目标是用一个受控入口替代散落在各处、任意位置的 Service Locator 解析，
    /// 后续新代码应依赖此接口，而不是直接使用 SdkServices.xxx。
    /// 低风险过渡接口：它仍然认识 SGamma SDK 类型，暂不追求彻底 Clean Architecture。
    /// </summary>
    public interface IStationRuntime
    {
        /// <summary>变量作用域</summary>
        IVariableScope VariableScope { get; }

        /// <summary>全局变量管理器</summary>
        IGlobalVariableManager GlobalVariableManager { get; }

        /// <summary>系统变量管理器</summary>
        ISystemVariableManager SystemVariableManager { get; }

        /// <summary>工作流设计器</summary>
        IWorkflowDesigner WorkflowDesigner { get; }

        /// <summary>配置对象</summary>
        IConfig Config { get; }

        /// <summary>流程执行器</summary>
        IRunner Runner { get; }

        /// <summary>数据队列管理器</summary>
        IDataQueueManager DataQueueManager { get; }

        /// <summary>设备驱动管理器</summary>
        IDeviceDriverManager DeviceDriverManager { get; }

        /// <summary>主窗口</summary>
        ISGammaMainWin MainWindow { get; }

        /// <summary>结果输出缓存</summary>
        IResultOutputCache ResultOutputCache { get; }

        /// <summary>结果输出管理器</summary>
        IResultOutputManager ResultOutputManager { get; }
    }
}
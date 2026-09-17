using Samsun.SGamma.Correspondence;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Runtime.Abstractions;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Runtime.SGamma
{
    /// <summary>
    /// 工位运行时的默认实现：真正负责从容器 Resolve SGamma SDK 服务。
    /// 采用惰性单例（首次访问时 Resolve，之后复用），与旧 SdkServices 语义完全一致。
    /// 通过 <see cref="Current"/> 暴露给兼容门面使用。
    /// </summary>
    public sealed class StationRuntime : IStationRuntime
    {
        private static readonly object _sync = new();
        private static StationRuntime _current;

        private IVariableScope _variableScope;
        private IGlobalVariableManager _globalVariableManager;
        private ISystemVariableManager _systemVariableManager;
        private IWorkflowDesigner _workflowDesigner;
        private IConfig _config;
        private IRunner _runner;
        private IDataQueueManager _dataQueueManager;
        private IDeviceDriverManager _deviceDriverManager;
        private ISGammaMainWin _sGammaMainWin;
        private IResultOutputCache _resultOutputCache;
        private IResultOutputManager _resultOutputManager;

        /// <summary>当前工位运行时单例（惰性创建）</summary>
        public static IStationRuntime Current
        {
            get
            {
                if (_current == null)
                {
                    lock (_sync)
                    {
                        _current ??= new StationRuntime();
                    }
                }
                return _current;
            }
        }

        private StationRuntime()
        {
        }

        public IVariableScope VariableScope => _variableScope ??= Resolve<IVariableScope>();

        public IGlobalVariableManager GlobalVariableManager => _globalVariableManager ??= Resolve<IGlobalVariableManager>();

        public ISystemVariableManager SystemVariableManager => _systemVariableManager ??= Resolve<ISystemVariableManager>();

        public IWorkflowDesigner WorkflowDesigner => _workflowDesigner ??= Resolve<IWorkflowDesigner>();

        public IConfig Config => _config ??= Resolve<IConfig>();

        public IRunner Runner => _runner ??= Resolve<IRunner>();

        public IDataQueueManager DataQueueManager => _dataQueueManager ??= Resolve<IDataQueueManager>();

        public IDeviceDriverManager DeviceDriverManager => _deviceDriverManager ??= Resolve<IDeviceDriverManager>();

        public ISGammaMainWin MainWindow => _sGammaMainWin ??= Resolve<ISGammaMainWin>();

        public IResultOutputCache ResultOutputCache => _resultOutputCache ??= Resolve<IResultOutputCache>();

        public IResultOutputManager ResultOutputManager => _resultOutputManager ??= Resolve<IResultOutputManager>();

        private static T Resolve<T>() => ContainerBuilderHelper.Resolve<T>();
    }
}
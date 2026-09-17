using Samsun.SGamma.StationNode.Application.Runtime;
using Samsun.SGamma.StationNode.Application.Stations;
using Samsun.SGamma.StationNode.Application.Stations.Queues;
using Samsun.SGamma.StationNode.Application.Stations.Variables;
using Samsun.SGamma.StationNode.Application.Stations.Workflow;
using Samsun.SGamma.StationNode.Application.Workflow;
using Samsun.SGamma.StationNode.Runtime.Abstractions;
using Samsun.SGamma.StationNode.Runtime.SGamma;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Bootstrap
{
    /// <summary>
    /// 组合根：统一创建 Runtime / Gateway / Application Service。
    /// 目标：新代码不再直接 new 或通过 SdkServices 取依赖，而是从本处获取。
    /// 后续可平滑替换为 DI 容器，无需改动业务代码。
    /// </summary>
    internal static class CompositionRoot
    {
        /// <summary>工位运行时（惰性单例，兼容门面语义与 SdkServices 一致）</summary>
        public static IStationRuntime Runtime { get; } = StationRuntime.Current;

        /// <summary>设备访问网关（构造注入 DeviceDriverManager，便于测试）</summary>
        public static IDeviceGateway DeviceGateway { get; } = new SgammaDeviceGateway(Runtime.DeviceDriverManager);

        /// <summary>运行时重置编排（清除日志缓存与流程静态状态）</summary>
        public static IRuntimeResetCoordinator RuntimeResetCoordinator { get; } = new RuntimeResetCoordinator();

        /// <summary>工位参数编排服务（变量/队列/流程）</summary>
        public static IStationProvisioningService StationProvisioning { get; } =
            new StationProvisioningService(
                Runtime,
                new StationVariableProvisioner(),
                new StationQueueProvisioner(),
                new WorkflowTemplateProvisioner());

        /// <summary>流程设计器 UI 刷新（新增/复制流程后刷新流程列表）</summary>
        public static IWorkflowUiRefresher WorkflowUiRefresher { get; } =
            new SgammaWorkflowUiRefresher(Runtime.MainWindow);
    }
}
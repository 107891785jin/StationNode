using Samsun.SGamma.StationNode.Application.Stations;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Compatibility
{
    /// <summary>
    /// 工位配置（去重后），携带该工位独立的产品数与检测数
    /// </summary>
    public struct StationConfig
    {
        public string Name;
        public int ProductCount;
        public int DetectionCount;
    }

    /// <summary>
    /// 工位参数服务（Legacy compatibility facade. 新代码禁止依赖）。
    /// 委托 <see cref="IStationProvisioningService"/> 完成变量/队列/流程编排，
    /// 保留原 public 方法与签名，供既有调用方（参数设置窗体/测试）继续使用；
    /// 新代码应依赖 IStationProvisioningService。
    /// </summary>
    public static class StationParameterService
    {
        private static readonly object _sync = new();
        private static IStationProvisioningService _service;

        private static IStationProvisioningService Service
        {
            get
            {
                if (_service == null)
                {
                    lock (_sync)
                    {
                        _service ??= new StationProvisioningService();
                    }
                }
                return _service;
            }
        }

        /// <summary>
        /// 执行工位参数更新（新增逻辑）：委托 IStationProvisioningService.Apply，
        /// 并将强类型结果折算为旧的 (bool HasChanges, string Message) 返回值，以兼容既有调用方。
        /// </summary>
        public static (bool HasChanges, string Message) ApplyStationParameters(
            List<StationConfig> stations, string templateStationName = null)
        {
            var result = Service.Apply(stations, templateStationName);
            return (result.WorkflowChanged, result.Message);
        }

        /// <summary>识别项目中首个全包含开始/结束/检测流程的工位作为模板</summary>
        public static string FindFirstFullTemplateStation() => Service.FindFirstFullTemplateStation();

        /// <summary>读取配置中保存的模板工位名；未配置返回 null</summary>
        public static string ReadSavedTemplateStation() => Service.ReadSavedTemplateStation();

        /// <summary>保存模板工位名到配置</summary>
        public static void SaveTemplateStation(string templateStationName) => Service.SaveTemplateStation(templateStationName);

        /// <summary>获取已有流程的工位名列表</summary>
        public static List<string> GetStationsWithProcesses() => Service.GetStationsWithProcesses();
    }
}
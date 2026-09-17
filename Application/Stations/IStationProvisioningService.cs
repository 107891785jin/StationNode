using System;
using System.Collections.Generic;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Application.Stations
{
    /// <summary>
    /// 工位参数编排服务的返回结果：明确区分"新增了哪些流程"，供 UI 判断是否需要刷新流程界面。
    /// 不再把"变量变化/队列变化/流程变化"混淆成一个统一的 HasChanges。
    /// </summary>
    public sealed class StationProvisioningResult
    {
        /// <summary>新增的全局变量数量</summary>
        public int VariablesAdded { get; init; }

        /// <summary>新增的队列组数量</summary>
        public int QueueGroupsAdded { get; init; }

        /// <summary>新增的流程任务名列表</summary>
        public IReadOnlyList<string> ProcessesAdded { get; init; } = Array.Empty<string>();

        /// <summary>工作流是否有实际变更（新增了流程）</summary>
        public bool WorkflowChanged => ProcessesAdded.Count > 0;

        /// <summary>面向用户的结果描述</summary>
        public string Message { get; init; } = string.Empty;
    }

    /// <summary>
    /// 工位参数编排服务：负责根据工位配置增删全局变量、队列组，以及流程自动补全（从模板工位复制）。
    /// UI 依赖此接口，由底层实现负责具体的变量/队列/流程编排。
    /// </summary>
    public interface IStationProvisioningService
    {
        /// <summary>执行工位参数编排（变量补齐 + 队列补齐 + 流程复制/补全）</summary>
        StationProvisioningResult Apply(IReadOnlyList<StationConfig> stations, string templateStationName = null);

        /// <summary>识别项目中首个"全包含 开始/结束/检测"流程的工位作为模板；找不到返回 null</summary>
        string FindFirstFullTemplateStation();

        /// <summary>读取配置中保存的模板工位名；未配置返回 null</summary>
        string ReadSavedTemplateStation();

        /// <summary>保存模板工位名到配置</summary>
        void SaveTemplateStation(string templateStationName);

        /// <summary>获取已有流程的工位名列表</summary>
        List<string> GetStationsWithProcesses();
    }
}
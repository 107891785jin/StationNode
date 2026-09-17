using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Application.Stations.Queues;
using Samsun.SGamma.StationNode.Application.Stations.Variables;
using Samsun.SGamma.StationNode.Application.Stations.Workflow;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Runtime.Abstractions;
using Samsun.SGamma.StationNode.Runtime.SGamma;
using System;
using System.Collections.Generic;
using System.Text;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Application.Stations
{
    /// <summary>
    /// 工位参数编排服务默认实现：只承担编排职责。
    /// 变量补齐委托 <see cref="StationVariableProvisioner"/>，队列补齐委托 <see cref="StationQueueProvisioner"/>，
    /// 流程复制/补全委托 <see cref="WorkflowTemplateProvisioner"/>。
    /// 公开接口与行为保持不变（兼容 StationParameterService 门面与 UI 调用方）。
    /// </summary>
    public sealed class StationProvisioningService : IStationProvisioningService
    {
        private const string TemplateStationSection = "工位参数";
        private const string TemplateStationKey = "模板工位";

        private readonly IStationRuntime _runtime;
        private readonly IStationVariableProvisioner _variableProvisioner;
        private readonly IStationQueueProvisioner _queueProvisioner;
        private readonly IWorkflowTemplateProvisioner _workflowProvisioner;

        /// <summary>兼容构造：与旧门面语义一致，依赖取自 <see cref="StationRuntime.Current"/>。</summary>
        public StationProvisioningService()
            : this(
                StationRuntime.Current,
                new StationVariableProvisioner(),
                new StationQueueProvisioner(),
                new WorkflowTemplateProvisioner())
        {
        }

        /// <summary>显式依赖构造：供组合根注入（便于替换实现与测试）。</summary>
        internal StationProvisioningService(
            IStationRuntime runtime,
            IStationVariableProvisioner variableProvisioner,
            IStationQueueProvisioner queueProvisioner,
            IWorkflowTemplateProvisioner workflowProvisioner)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _variableProvisioner = variableProvisioner ?? throw new ArgumentNullException(nameof(variableProvisioner));
            _queueProvisioner = queueProvisioner ?? throw new ArgumentNullException(nameof(queueProvisioner));
            _workflowProvisioner = workflowProvisioner ?? throw new ArgumentNullException(nameof(workflowProvisioner));
        }

        /// <inheritdoc/>
        public string FindFirstFullTemplateStation() => _workflowProvisioner.FindFirstFullTemplateStation();

        /// <inheritdoc/>
        public List<string> GetStationsWithProcesses() => _workflowProvisioner.GetStationsWithProcesses();

        /// <inheritdoc/>
        public string ReadSavedTemplateStation()
        {
            try
            {
                var config = _runtime.Config;
                if (config == null)
                    return null;

                var saved = config.ReadConfig(TemplateStationSection, TemplateStationKey, "");
                return string.IsNullOrWhiteSpace(saved) ? null : saved.Trim();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"读取模板工位配置失败: {ex.Message}");
                return null;
            }
        }

        /// <inheritdoc/>
        public void SaveTemplateStation(string templateStationName)
        {
            try
            {
                var config = _runtime.Config;
                if (config == null)
                    return;

                config.WriteConfig(TemplateStationSection, TemplateStationKey, templateStationName ?? string.Empty);
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"保存模板工位配置失败: {ex.Message}");
            }
        }

        /// <inheritdoc/>
        public StationProvisioningResult Apply(IReadOnlyList<StationConfig> stations, string templateStationName = null)
        {
            var outputMessage = new StringBuilder();

            if (stations == null || stations.Count == 0)
            {
                return new StationProvisioningResult
                {
                    VariablesAdded = 0,
                    QueueGroupsAdded = 0,
                    ProcessesAdded = new List<string>(),
                    Message = "工位名称为空，未执行变量增删"
                };
            }

            int variablesAdded = _variableProvisioner.Apply(stations);
            int queueGroupsAdded = _queueProvisioner.Apply(stations);

            outputMessage.Append($"工位数={stations.Count}, 变量: 新增={variablesAdded}; ");

            // 队列补齐（获取队列管理器不存在时返回 -1 以提示跳过）
            if (queueGroupsAdded < 0)
            {
                outputMessage.Append("队列组: 未获取到队列管理器,跳过");
                queueGroupsAdded = 0;
            }
            else
            {
                outputMessage.Append($"队列组: 新增={queueGroupsAdded}");
            }

            // 流程自动补全（新增工位从模板工位复制）
            List<string> addedProcesses = new List<string>();
            var workflowDesigner = _runtime.WorkflowDesigner;
            if (workflowDesigner != null)
            {
                if (string.IsNullOrWhiteSpace(templateStationName))
                    templateStationName = ReadSavedTemplateStation() ?? FindFirstFullTemplateStation();

                addedProcesses = _workflowProvisioner.Apply(workflowDesigner, stations, templateStationName);
                if (addedProcesses.Count > 0)
                {
                    outputMessage.Append($"; 新增流程: {addedProcesses.Count}个(模板工位:{templateStationName})");
                }
            }

            if (addedProcesses.Count > 0)
                outputMessage.Append("\n流程刷新，请切回流程界面。");

            return new StationProvisioningResult
            {
                VariablesAdded = variablesAdded,
                QueueGroupsAdded = queueGroupsAdded,
                ProcessesAdded = addedProcesses,
                Message = outputMessage.ToString()
            };
        }
    }
}
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Helpers;
using System.Collections.Generic;
using System.Linq;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Application.Stations.Queues
{
    /// <summary>
    /// 工位队列补齐服务：按工位创建汇总数据队列组及检测列。
    /// </summary>
    internal interface IStationQueueProvisioner
    {
        /// <summary>
        /// 执行队列补齐，返回新增的队列组数量；
        /// 未获取到队列管理器时返回 -1（调用方据此提示跳过）。
        /// </summary>
        int Apply(IReadOnlyList<StationConfig> stations);
    }

    /// <summary>
    /// 队列补齐默认实现：由 <see cref="StationProvisioningService"/> 编排持有。
    /// </summary>
    internal sealed class StationQueueProvisioner : IStationQueueProvisioner
    {
        /// <inheritdoc/>
        public int Apply(IReadOnlyList<StationConfig> stations)
        {
            var dataQueueManager = SdkServices.DataQueueManager;
            if (dataQueueManager == null)
                return -1;

            DataQueueGroup[] dataQueueGroups = dataQueueManager.GetDataQueueGroups();
            var finalGroups = dataQueueGroups != null ? dataQueueGroups.ToList() : new List<DataQueueGroup>();
            var existingGroupNames = new HashSet<string>(
                finalGroups.Where(g => g != null && !string.IsNullOrWhiteSpace(g.Name)).Select(g => g.Name));

            int groupsAdded = 0;
            foreach (var station in stations)
            {
                var groupName = $"[{station.Name}]汇总队列";
                if (existingGroupNames.Contains(groupName))
                    continue;

                var columns = new List<DataQueueColumn>();
                for (int i = 0; i < station.DetectionCount; i++)
                    columns.Add(new DataQueueColumn { Name = $"检测{i + 1}", MaxLength = 10, VariableType = EnumVariableType.Text });
                var group = new DataQueueGroup(columns) { Name = groupName };
                finalGroups.Add(group);
                existingGroupNames.Add(groupName);
                groupsAdded++;
            }

            dataQueueManager.SetDataQueueGroups(finalGroups.ToArray());
            return groupsAdded;
        }
    }
}
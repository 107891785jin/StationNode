using System.Linq;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Runtime.Execution
{
    /// <summary>
    /// 节点身份标识：从任务树中一次性解析出节点所属工位、流程类型、同类节点次序索引与任务树名称。
    /// 收敛分散在各节点 ResolveCachedContext 中的重复识别前缀，供各流程定位节点复用。
    /// </summary>
    public sealed class NodeIdentifier
    {
        /// <summary>工位名</summary>
        public string StationName { get; }

        /// <summary>流程类型（无法识别时为 null）</summary>
        public ProcessType? ProcessType { get; }

        /// <summary>当前节点在同类型节点中的次序索引</summary>
        public int CurrentIndex { get; }

        /// <summary>任务树名称</summary>
        public string TaskTreeName { get; }

        /// <summary>解析用的任务树（调用方若需按同一棵树做容差索引可复用，避免重复 GetTaskTree）</summary>
        public BoTree<AElementNode> TaskTree { get; }

        private NodeIdentifier(string stationName, ProcessType? processType, int currentIndex, string taskTreeName, BoTree<AElementNode> taskTree)
        {
            StationName = stationName;
            ProcessType = processType;
            CurrentIndex = currentIndex;
            TaskTreeName = taskTreeName;
            TaskTree = taskTree;
        }

        /// <summary>
        /// 解析节点身份。任务树缺失时返回 null（调用方据此短路）。
        /// </summary>
        public static NodeIdentifier Resolve(IWorkflowDesigner designer, AElementNode elementNode)
        {
            var tree = designer?.GetTaskTree(elementNode);
            return tree == null ? null : Resolve(tree, elementNode);
        }

        /// <summary>
        /// 使用已获取的任务树解析节点身份（供需复用同一棵树做额外索引计算的调用方使用）。
        /// </summary>
        public static NodeIdentifier Resolve(BoTree<AElementNode> taskTree, AElementNode elementNode)
        {
            if (taskTree?.Data == null)
                return null;

            string taskTreeName = taskTree.Data.Name;
            return new NodeIdentifier(
                LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault(),
                LogElementNodeHelper.GetProcessTypeByContains(taskTreeName),
                NodeIndexHelper.SameTypeIndex(taskTree, elementNode),
                taskTreeName,
                taskTree);
        }
    }
}
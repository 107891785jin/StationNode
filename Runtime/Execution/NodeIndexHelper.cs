using System;
using System.Collections.Generic;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.StationNode.Runtime.Execution
{
    /// <summary>
    /// 节点次序索引计算工具。
    /// 前序遍历任务树，统计同类型节点数量，确定当前节点在同类型节点中的次序索引，
    /// 集中管理原本分散在多个节点中的重复前序遍历逻辑。
    /// </summary>
    public static class NodeIndexHelper
    {
        /// <summary>
        /// 同类型节点中的次序索引（基础版）。
        /// 统计与 node.NodeType 相同的节点，返回 node 在其中的位置（从 0 开始，找不到时返回 0）。
        /// </summary>
        public static int SameTypeIndex(BoTree<AElementNode> taskTree, AElementNode node)
        {
            var sameTypeNodes = new List<AElementNode>();
            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (!string.IsNullOrWhiteSpace(node.NodeType) && r.NodeType == node.NodeType)
                    sameTypeNodes.Add(r);

                return true;
            }));

            int index = sameTypeNodes.IndexOf(node);
            return index < 0 ? 0 : index;
        }

        /// <summary>
        /// 带容差规则的同类型节点次序索引。
        /// 当已计数的同类节点数量位于 [fromCount, toTolerantCount) 区间时，
        /// 额外允许计入首次出现的指定 tolerantNodeType 节点（如异常节点中夹入的警告节点），
        /// 用于解决不同子类流程因节点结构差异导致的索引错乱。
        /// </summary>
        public static int SameTypeIndexWithTolerance(
            BoTree<AElementNode> taskTree, AElementNode node,
            string tolerantNodeType, int fromCount, int toTolerantCount)
        {
            var sameTypeNodes = new List<AElementNode>();
            bool toleranceNodeAdded = false;
            int sameTypeCount = 0;

            taskTree.Preorder(new Func<AElementNode, bool>(r =>
            {
                if (r == null)
                    return true;

                if (!string.IsNullOrWhiteSpace(node.NodeType) && r.NodeType == node.NodeType)
                {
                    sameTypeNodes.Add(r);
                    sameTypeCount++;
                }
                else if (!string.IsNullOrEmpty(tolerantNodeType)
                         && r.NodeType == tolerantNodeType
                         && sameTypeCount >= fromCount
                         && sameTypeCount < toTolerantCount
                         && !toleranceNodeAdded)
                {
                    sameTypeNodes.Add(r);
                    toleranceNodeAdded = true;
                }

                return true;
            }));

            int index = sameTypeNodes.IndexOf(node);
            return index < 0 ? 0 : index;
        }
    }
}
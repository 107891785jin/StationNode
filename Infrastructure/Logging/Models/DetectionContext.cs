namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Models
{
    /// <summary>
    /// 检测节点执行上下文，封装解析出的工位、检测名、配对索引等信息
    /// </summary>
    public class DetectionContext
    {
        /// <summary>工位名称</summary>
        public string StationName { get; set; } = "默认工位";

        /// <summary>检测名称（任务树名称尖括号内容，如"检测1"）</summary>
        public string DetectionName { get; set; } = string.Empty;

        /// <summary>任务树名称</summary>
        public string TaskTreeName { get; set; } = string.Empty;

        /// <summary>
        /// 当前节点在同检测流程内 DetectionLogNode 的前序遍历次序索引（从0开始）
        /// </summary>
        public int PairIndex { get; set; }

        /// <summary>
        /// 同检测流程内 DetectionLogNode 的总数量
        /// </summary>
        public int TotalNodes { get; set; }

        /// <summary>是否为阶段开始节点（偶数索引）</summary>
        public bool IsStartNode => PairIndex % 2 == 0;

        /// <summary>是否为阶段结束节点（奇数索引）</summary>
        public bool IsEndNode => PairIndex % 2 == 1;

        /// <summary>
        /// 是否为最后两次配对（结果节点），不参与阶段耗时计算
        /// 由 DetectionLogNodeScope 根据同检测流程内 DetectionLogNode 总数判定
        /// </summary>
        public bool IsLastPair { get; set; }

        /// <summary>阶段名称（基于 PairIndex 计算，如"算法阶段1"）</summary>
        public string StageName => $"算法阶段{PairIndex / 2 + 1}";
    }
}

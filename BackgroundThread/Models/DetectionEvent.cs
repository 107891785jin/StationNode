using System;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models
{
    /// <summary>
    /// 检测事件类型
    /// </summary>
    public enum DetectionEventType
    {
        /// <summary>图像接收触发事件</summary>
        Trigger,

        /// <summary>阶段开始事件</summary>
        StageStart,

        /// <summary>阶段结束事件</summary>
        StageEnd
    }

    /// <summary>
    /// 检测事件：统一记录触发时间与阶段开始/结束时间，用于检测日志生成
    /// </summary>
    public class DetectionEvent
    {
        /// <summary>事件发生时间</summary>
        public DateTime Time { get; set; }

        /// <summary>事件类型</summary>
        public DetectionEventType Type { get; set; }

        /// <summary>阶段配对索引（同一检测流程内按执行顺序递增，0/1为第1对，2/3为第2对...）</summary>
        public int PairIndex { get; set; }

        /// <summary>阶段名称（如"阶段1"），仅阶段事件有值</summary>
        public string StageName { get; set; } = string.Empty;
    }

    /// <summary>
    /// 阶段配对：开始事件与结束事件的组合，用于计算阶段耗时
    /// </summary>
    public class StagePair
    {
        /// <summary>阶段开始事件</summary>
        public DetectionEvent Start { get; set; }

        /// <summary>阶段结束事件</summary>
        public DetectionEvent End { get; set; }

        /// <summary>阶段名称</summary>
        public string StageName => Start?.StageName ?? string.Empty;

        /// <summary>阶段耗时（结束 - 开始），结束缺失时返回 null</summary>
        public TimeSpan? Duration => End != null && Start != null ? End.Time - Start.Time : null;

        /// <summary>是否为结果节点配对（最后两次配对，不参与耗时统计）</summary>
        public bool IsLastPair { get; set; }
    }

    /// <summary>
    /// 生成的三类检测日志内容
    /// </summary>
    public class GeneratedDetectionLogs
    {
        /// <summary>触发日志内容</summary>
        public string TriggerLog { get; set; } = string.Empty;


        /// <summary>阶段日志内容</summary>
        public string StageLog { get; set; } = string.Empty;

        /// <summary>检测日志内容</summary>
        public string DetectionLog { get; set; } = string.Empty;
    }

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
        /// 由 DetectionLogNodeStatement 根据同检测流程内 DetectionLogNode 总数判定
        /// </summary>
        public bool IsLastPair { get; set; }

        /// <summary>阶段名称（基于 PairIndex 计算，如"算法阶段1"）</summary>
        public string StageName => $"算法阶段{PairIndex / 2 + 1}";
    }
}

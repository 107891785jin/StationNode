namespace Samsun.SGamma.StationNode.Features.DebugLog.Models
{
    /// <summary>
    /// 调试节点执行上下文
    /// </summary>
    internal class DebugContext
    {
        /// <summary>流程名</summary>
        public string FlowName { get; set; } = string.Empty;

        /// <summary>缓存键（使用流程名）</summary>
        public string CacheKey { get; set; } = string.Empty;

        /// <summary>当前节点索引（从0开始）</summary>
        public int Index { get; set; }

        /// <summary>同流程节点总数</summary>
        public int Total { get; set; }
    }
}

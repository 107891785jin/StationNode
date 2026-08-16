using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 流程上下文，封装流程执行过程中解析出的共享信息
    /// </summary>
    internal class ProcessContext
    {
        /// <summary>工位名称</summary>
        public string StationName { get; set; }

        /// <summary>相机信息（如 "相机1"），仅检测流程有值</summary>
        public string CameraInfo { get; set; }

        /// <summary>流程类型</summary>
        public ProcessType ProcessType { get; set; }

        /// <summary>当前节点在同类型节点中的次序索引</summary>
        public int CurrentIndex { get; set; }

        /// <summary>任务树名称</summary>
        public string TaskTreeName { get; set; }
    }
}

using System.Threading;
using System.Collections.Generic;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Models
{
    /// <summary>
    /// 流程执行上下文，承载流程日志节点解析出的共享信息与单次执行的动态状态。
    /// 被流程日志节点调度器与各阶段处理器共同读写。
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

        #region 执行依赖服务

        /// <summary>当前日志节点本体</summary>
        public AElementNode Node { get; set; }

        /// <summary>当前任务树</summary>
        public BoTree<AElementNode> TaskTree { get; set; }

        /// <summary>变量作用域</summary>
        public IVariableScope VariableScope { get; set; }

        /// <summary>配置</summary>
        public IConfig Config { get; set; }

        /// <summary>取消令牌（响应手动停机）</summary>
        public CancellationTokenSource Cancellation { get; set; }

        #endregion

        #region 单次执行的动态状态

        /// <summary>触发状态：1=正常，2=多触发，3=漏触发</summary>
        public int TriggeredState { get; set; } = 1;

        /// <summary>连续异常报警标志</summary>
        public bool ContinuousExceptionAlarm { get; set; }

        /// <summary>连续异常报警描述信息（触发报警时生成，未报警为空）</summary>
        public string ContinuousExceptionMessage { get; set; } = string.Empty;

        /// <summary>每个任务的触发详情：(任务名, 状态, 次数)，状态 2=多触发 3=漏触发</summary>
        public List<(string TaskName, int Status, int Count)> TriggerDetails { get; set; } = new();

        #endregion
    }
}

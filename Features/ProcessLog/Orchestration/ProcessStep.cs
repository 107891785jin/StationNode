namespace Samsun.SGamma.StationNode.Features.ProcessLog.Orchestration
{
    /// <summary>
    /// 流程日志阶段语义标识。
    /// 将 SGamma 模板中 (流程类型, 节点次序) 的裸索引映射为业务语义，替换裸魔数，
    /// 供阶段注册表（ProcessFlowConfig）与后续 PhaseHandler 使用。
    /// 索引与语序关系由 <see cref="ProcessStepResolver"/> 唯一维护。
    /// </summary>
    internal enum ProcessStep
    {
        /// <summary>未识别 / 非法位置</summary>
        Unknown = 0,

        /// <summary>开始流程：收到开始信号</summary>
        ReceiveStartSignal,

        /// <summary>开始流程：追加虚拟码</summary>
        VirtualCode,

        /// <summary>结束流程：重置结束信号</summary>
        ResetEndSignal,

        /// <summary>汇总开始</summary>
        SummaryStart,

        /// <summary>汇总结束</summary>
        SummaryEnd,

        /// <summary>MES 开始</summary>
        MesStart,

        /// <summary>MES 结束</summary>
        MesEnd,

        /// <summary>分档开始</summary>
        GradeStart,

        /// <summary>分档结束</summary>
        GradeEnd,

        /// <summary>输出开始</summary>
        OutputStart,

        /// <summary>输出结束</summary>
        OutputEnd
    }
}
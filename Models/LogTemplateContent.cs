namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 日志模板内容枚举
    /// </summary>
    public enum LogTemplateContent
    {
        [DisplayName("流程节点（Start）")]
        StartMark,

        [DisplayName("流程节点1（收到开始信号）")]
        ReceiveStartSignal,

        [DisplayName("流程节点2（重置开始信号）")]
        ResetStartSignal,

        [DisplayName("流程节点3（收到结束信号）")]
        ReceiveEndSignal,

        [DisplayName("流程节点4（重置结束信号）")]
        ResetEndSignal,

        [DisplayName("流程节点5（汇总开始）")]
        SummaryStart,

        [DisplayName("流程节点6（汇总结束）")]
        SummaryEnd,

        [DisplayName("流程节点7（Mes开始）")]
        MesStart,
        
        [DisplayName("流程节点8（Mes结束）")]
        MesEnd,

        [DisplayName("流程节点9（分档开始）")]
        GradeStart,

        [DisplayName("流程节点10（分档结束）")]
        GradeEnd,

        [DisplayName("流程节点（End）")]
        EndMark,
        
        [DisplayName("流程节点（量测）")]
        MeasurementMode,

        [DisplayName("流程节点（调试）")]
        DebuggingMode,

        [DisplayName("流程节点（复位）")]
        Reset
    }
}

using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Models
{
    public enum ProcessLogTemplateContent
    {
        [DisplayName("流程节点（Start）")]
        StartMark,
        [DisplayName("流程节点（收到开始信号）")]
        ReceiveStartSignal,
        [DisplayName("流程节点（重置开始信号）")]
        ResetStartSignal,
        [DisplayName("流程节点（收到结束信号）")]
        ReceiveEndSignal,
        [DisplayName("流程节点（重置结束信号）")]
        ResetEndSignal,
        [DisplayName("流程节点（汇总开始）")]
        SummaryStart,
        [DisplayName("流程节点（汇总结束）")]
        SummaryEnd,
        [DisplayName("流程节点（Mes开始）")]
        MesStart,
        [DisplayName("流程节点（Mes结束）")]
        MesEnd,
        [DisplayName("流程节点（分档开始）")]
        GradeStart,
        [DisplayName("流程节点（分档结束）")]
        GradeEnd,
        [DisplayName("流程节点（输出开始）")]
        OutputStart,
        [DisplayName("流程节点（输出结束）")]
        OutputEnd,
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

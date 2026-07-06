namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 日志模板内容枚举
    /// </summary>
    public enum LogTemplateContent
    {
        [DisplayName("\n\n\n-----Start")]
        StartMark,

        [DisplayName("1 收到开始信号")]
        ReceiveStartSignal,

        [DisplayName("2 重置开始信号")]
        ResetStartSignal,

        [DisplayName("3 收到结束信号")]
        ReceiveEndSignal,

        [DisplayName("4 重置结束信号")]
        ResetEndSignal,

        [DisplayName("5 汇总开始")]
        SummaryStart,

        [DisplayName("6 汇总结束")]
        SummaryEnd,

        [DisplayName("7 Mes开始")]
        MesStart,
        
        [DisplayName("8 Mes结束")]
        MesEnd,

        [DisplayName("9 分档开始")]
        GradeStart,

        [DisplayName("10 分档结束")]
        GradeEnd,

        [DisplayName("-----End")]
        EndMark,
        
        [DisplayName("\n\n\n------量测")]
        MeasurementMode,

        [DisplayName("\n\n\n------调试")]
        DebuggingMode,

        [DisplayName("\n\n\n------复位")]
        Reset
    }
}

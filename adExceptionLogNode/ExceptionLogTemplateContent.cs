namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 异常日志模板内容枚举
    /// 按异常节点在任务树中的前序遍历次序排列
    /// 命名使用中文括号
    /// </summary>
    public enum ExceptionLogTemplateContent
    {
        [DisplayName("异常节点（开始信号3）")]
        StartSignal3,

        [DisplayName("异常节点（开始信号4）")]
        StartSignal4,

        [DisplayName("异常节点（虚拟码异常）")]
        VirtualCodeException,

        [DisplayName("异常节点（结束信号3）")]
        EndSignal3,

        [DisplayName("异常节点（结束信号4）")]
        EndSignal4,

        [DisplayName("异常节点（连续触发异常）")]
        ContinuousTriggerException,

        [DisplayName("异常节点（触发异常）")]
        TriggerException,

        [DisplayName("异常节点（汇总异常）")]
        SummaryException,

        [DisplayName("异常节点（Mes异常）")]
        MesException,

        [DisplayName("异常节点（分档异常）")]
        GradeException,

        [DisplayName("异常节点（输出异常）")]
        OutputException
    }
}

using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Orchestration
{
    /// <summary>
    /// (流程类型, 节点索引) → 流程阶段语义 的解析器。
    /// 模板节点顺序与索引的对应关系唯一集中在此处维护；
    /// 模板调整顺序时只需同步修改本类，注册表与处理器无需感知裸数字。
    /// </summary>
    internal static class ProcessStepResolver
    {
        /// <summary>按流程类型与节点索引解析阶段语义；未注册位置返回 Unknown</summary>
        public static ProcessStep Resolve(ProcessType processType, int index)
        {
            return (processType, index) switch
            {
                (ProcessType.Start, 1) => ProcessStep.ReceiveStartSignal,
                (ProcessType.Start, 2) => ProcessStep.VirtualCode,

                (ProcessType.End, 1) => ProcessStep.ResetEndSignal,

                (ProcessType.End, 2) => ProcessStep.SummaryStart,
                (ProcessType.End, 3) => ProcessStep.SummaryEnd,

                (ProcessType.End, 4) => ProcessStep.MesStart,
                (ProcessType.End, 5) => ProcessStep.MesEnd,

                (ProcessType.End, 6) => ProcessStep.GradeStart,
                (ProcessType.End, 7) => ProcessStep.GradeEnd,

                (ProcessType.End, 8) => ProcessStep.OutputStart,
                (ProcessType.End, 9) => ProcessStep.OutputEnd,

                _ => ProcessStep.Unknown
            };
        }

        /// <summary>按阶段反查模板位置（供注册表构建键）；未知阶段返回 null</summary>
        public static (ProcessType ProcessType, int Index)? GetLocation(ProcessStep step)
        {
            return step switch
            {
                ProcessStep.ReceiveStartSignal => (ProcessType.Start, 1),
                ProcessStep.VirtualCode => (ProcessType.Start, 2),

                ProcessStep.ResetEndSignal => (ProcessType.End, 1),

                ProcessStep.SummaryStart => (ProcessType.End, 2),
                ProcessStep.SummaryEnd => (ProcessType.End, 3),

                ProcessStep.MesStart => (ProcessType.End, 4),
                ProcessStep.MesEnd => (ProcessType.End, 5),

                ProcessStep.GradeStart => (ProcessType.End, 6),
                ProcessStep.GradeEnd => (ProcessType.End, 7),

                ProcessStep.OutputStart => (ProcessType.End, 8),
                ProcessStep.OutputEnd => (ProcessType.End, 9),

                _ => null
            };
        }
    }
}
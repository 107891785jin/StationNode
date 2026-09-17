using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;
using Samsun.SGamma.StationNode.Helpers;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Phases
{
    /// <summary>结束流程 · 汇总阶段（索引 2-3）</summary>
    internal sealed class SummaryPhaseHandler : PhaseHandler
    {
        public SummaryPhaseHandler(ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
            : base(ctx, config, cancellation) { }

        public override int StartIndex => 2;
        public override int EndIndex => 3;
        public override bool IsPhase => true;
        public override string PhaseName => "汇总";

        public override int GetTimeout() => StartUp.ParamModel?.SummaryTimeout ?? 0;
    }

    /// <summary>结束流程 · Mes阶段（索引 4-5）</summary>
    internal sealed class MesPhaseHandler : PhaseHandler
    {
        public MesPhaseHandler(ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
            : base(ctx, config, cancellation) { }

        public override int StartIndex => 4;
        public override int EndIndex => 5;
        public override bool IsPhase => true;
        public override string PhaseName => "Mes";

        public override int GetTimeout() => StartUp.ParamModel?.MesTimeout ?? 0;
    }

    /// <summary>结束流程 · 分档阶段（索引 6-7，附加分档结果）</summary>
    internal sealed class GradePhaseHandler : PhaseHandler
    {
        public GradePhaseHandler(ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
            : base(ctx, config, cancellation) { }

        public override int StartIndex => 6;
        public override int EndIndex => 7;
        public override bool IsPhase => true;
        public override string PhaseName => "分档";

        public override int GetTimeout() => StartUp.ParamModel?.GradeTimeout ?? 0;

        /// <summary>追加最近一次分档结果</summary>
        public override string BuildLogSuffix()
        {
            return LogElementNodeHelper.GetRecentBinResult(Ctx.Node);
        }
    }

    /// <summary>结束流程 · 输出阶段（索引 8-9）</summary>
    internal sealed class OutputPhaseHandler : PhaseHandler
    {
        public OutputPhaseHandler(ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
            : base(ctx, config, cancellation) { }

        public override int StartIndex => 8;
        public override int EndIndex => 9;
        public override bool IsPhase => true;
        public override string PhaseName => "输出";

        public override int GetTimeout() => StartUp.ParamModel?.OutputTimeout ?? 0;
    }
}
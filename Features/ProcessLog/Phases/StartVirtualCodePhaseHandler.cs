using System.Linq;
using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Phases
{
    /// <summary>
    /// 开始流程第3步（索引 2）处理器：追加当前工位的虚拟码信息。
    /// </summary>
    internal sealed class StartVirtualCodePhaseHandler : PhaseHandler
    {
        public StartVirtualCodePhaseHandler(ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
            : base(ctx, config, cancellation)
        {
        }

        public override int StartIndex => 2;

        public override string PhaseName => "开始虚拟码";

        public override string BuildLogSuffix()
        {
            var virtualCodes = LogElementNodeHelper.ExtractVirtualCodesFromGlobalVariables(Ctx.StationName);
            if (virtualCodes?.Any() ?? false)
                return $"（虚拟码：{string.Join("、", virtualCodes)}）";
            return string.Empty;
        }
    }
}
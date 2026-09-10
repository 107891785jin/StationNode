using System;
using System.Collections.Generic;
using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 流程日志处理器注册表（唯一修改点）。
    /// 每个流程位置 (流程类型, 当前索引) 挂载一个处理器工厂；
    /// 增加阶段、调整阶段顺序只改此处，调度器无需感知。
    /// 模板调整顺序时须同步保持此处的索引与模板节点顺序一致。
    /// </summary>
    internal static class ProcessFlowConfig
    {
        private static readonly Dictionary<(ProcessType, int), Func<ProcessContext, IConfig, CancellationTokenSource, PhaseHandler>> Factories =
            new()
            {
                // —— 开始流程特殊节点 ——
                [(ProcessType.Start, 1)] = (ctx, cfg, ct) => new StartReceiveSignalPhaseHandler(ctx, cfg, ct), // 收到开始信号：重置触发 + SG/Ai保存
                [(ProcessType.Start, 2)] = (ctx, cfg, ct) => new StartVirtualCodePhaseHandler(ctx, cfg, ct),   // 追加虚拟码
                // —— 结束流程特殊节点 ——
                [(ProcessType.End, 1)] = (ctx, cfg, ct) => new EndResetSignalPhaseHandler(ctx, cfg, ct),       // 重置结束信号：触发统计 + 异常监控
                // —— 结束流程阶段链 ——
                [(ProcessType.End, 2)] = (ctx, cfg, ct) => new SummaryPhaseHandler(ctx, cfg, ct),               // 汇总开始
                [(ProcessType.End, 3)] = (ctx, cfg, ct) => new SummaryPhaseHandler(ctx, cfg, ct),               // 汇总结束
                [(ProcessType.End, 4)] = (ctx, cfg, ct) => new MesPhaseHandler(ctx, cfg, ct),                   // Mes开始
                [(ProcessType.End, 5)] = (ctx, cfg, ct) => new MesPhaseHandler(ctx, cfg, ct),                   // Mes结束
                [(ProcessType.End, 6)] = (ctx, cfg, ct) => new GradePhaseHandler(ctx, cfg, ct),                 // 分档开始
                [(ProcessType.End, 7)] = (ctx, cfg, ct) => new GradePhaseHandler(ctx, cfg, ct),                 // 分档结束
                [(ProcessType.End, 8)] = (ctx, cfg, ct) => new OutputPhaseHandler(ctx, cfg, ct),                // 输出开始
                [(ProcessType.End, 9)] = (ctx, cfg, ct) => new OutputPhaseHandler(ctx, cfg, ct),                // 输出结束
            };

        /// <summary>
        /// 按流程类型与当前索引定位并创建处理器；未注册的位置返回 null。
        /// </summary>
        public static PhaseHandler Create(ProcessType type, int index, ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
        {
            if (Factories.TryGetValue((type, index), out var factory))
                return factory(ctx, config, cancellation);
            return null;
        }
    }
}
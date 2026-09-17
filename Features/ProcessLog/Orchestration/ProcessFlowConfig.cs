using System;
using System.Collections.Generic;
using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Phases;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Orchestration
{
    /// <summary>
    /// 流程日志处理器注册表（唯一修改点）。
    /// 每个流程位置 (流程类型, 当前索引) 挂载一个处理器工厂；
    /// 增加阶段、调整阶段顺序只改此处，调度器无需感知。
    /// 模板位置与业务阶段的对应关系经 <see cref="ProcessStepResolver"/> 统一解析，
    /// 注册表不再直接承载裸 (类型, 索引) 业务语义。
    /// </summary>
    internal static class ProcessFlowConfig
    {
        private static readonly Dictionary<(ProcessType, int), Func<ProcessContext, IConfig, CancellationTokenSource, PhaseHandler>> Factories =
            CreateFactories();

        private static Dictionary<(ProcessType, int), Func<ProcessContext, IConfig, CancellationTokenSource, PhaseHandler>> CreateFactories()
        {
            var map = new Dictionary<(ProcessType, int), Func<ProcessContext, IConfig, CancellationTokenSource, PhaseHandler>>();

            // —— 开始流程特殊节点 ——
            Put(map, ProcessStep.ReceiveStartSignal, (ctx, cfg, ct) => new StartReceiveSignalPhaseHandler(ctx, cfg, ct)); // 收到开始信号：重置触发 + SG/Ai保存
            Put(map, ProcessStep.VirtualCode, (ctx, cfg, ct) => new StartVirtualCodePhaseHandler(ctx, cfg, ct));          // 追加虚拟码

            // —— 结束流程特殊节点 ——
            Put(map, ProcessStep.ResetEndSignal, (ctx, cfg, ct) => new EndResetSignalPhaseHandler(ctx, cfg, ct));         // 重置结束信号：触发统计 + 异常监控

            // —— 结束流程阶段链 ——
            Put(map, ProcessStep.SummaryStart, (ctx, cfg, ct) => new SummaryPhaseHandler(ctx, cfg, ct));   // 汇总开始
            Put(map, ProcessStep.SummaryEnd, (ctx, cfg, ct) => new SummaryPhaseHandler(ctx, cfg, ct));     // 汇总结束
            Put(map, ProcessStep.MesStart, (ctx, cfg, ct) => new MesPhaseHandler(ctx, cfg, ct));           // Mes开始
            Put(map, ProcessStep.MesEnd, (ctx, cfg, ct) => new MesPhaseHandler(ctx, cfg, ct));             // Mes结束
            Put(map, ProcessStep.GradeStart, (ctx, cfg, ct) => new GradePhaseHandler(ctx, cfg, ct));       // 分档开始
            Put(map, ProcessStep.GradeEnd, (ctx, cfg, ct) => new GradePhaseHandler(ctx, cfg, ct));         // 分档结束
            Put(map, ProcessStep.OutputStart, (ctx, cfg, ct) => new OutputPhaseHandler(ctx, cfg, ct));     // 输出开始
            Put(map, ProcessStep.OutputEnd, (ctx, cfg, ct) => new OutputPhaseHandler(ctx, cfg, ct));       // 输出结束

            return map;
        }

        /// <summary>按阶段语义注册处理器：模板位置由 ProcessStepResolver 解析，非法阶段直接抛出以便尽早发现。</summary>
        private static void Put(
            Dictionary<(ProcessType, int), Func<ProcessContext, IConfig, CancellationTokenSource, PhaseHandler>> map,
            ProcessStep step,
            Func<ProcessContext, IConfig, CancellationTokenSource, PhaseHandler> factory)
        {
            var location = ProcessStepResolver.GetLocation(step)
                ?? throw new InvalidOperationException($"未注册流程阶段模板位置: {step}");
            map[location] = factory;
        }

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
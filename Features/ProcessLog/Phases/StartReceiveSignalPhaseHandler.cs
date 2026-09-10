using System;
using System.Collections.Generic;
using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 开始流程第2步（索引 1，收到开始信号）处理器：
    /// 重置该工位所有检测的触发计数，并在写入主日志后追加 SG/Ai 图像保存开关明细行。
    /// </summary>
    internal sealed class StartReceiveSignalPhaseHandler : PhaseHandler
    {
        public StartReceiveSignalPhaseHandler(ProcessContext ctx, IConfig config, CancellationTokenSource cancellation)
            : base(ctx, config, cancellation)
        {
        }

        public override int StartIndex => 1;

        public override string PhaseName => "开始接收信号";

        /// <summary>收到开始信号时重置该工位所有检测的触发计数，使下次检测视为首次触发并写入 Start 行</summary>
        public override void OnPreRun()
        {
            LogWriteManager.Instance.ResetTriggerState(Ctx.StationName ?? "默认工位");
        }

        /// <summary>在主日志行之后追加 SG保存 / Ai保存 明细行</summary>
        public override void BuildExtraEntries(IList<LogEntry> entries, DateTime logTime)
        {
            var config = Config;
            bool enableOriginalImageSave = config != null && !config.ReadConfig<bool>("数据保存", "禁用图像(原图)保存");
            bool enableScreenshotSave = config != null && !config.ReadConfig<bool>("数据保存", "禁用图像(截图)保存");
            bool enable3DImageSave = config != null && config.ReadConfig<bool>("数据保存", "启用3D图像保存");
            bool enableAIOriginalImageSave = config != null && config.ReadConfig<bool>("数据保存", "AI 原图存图");
            bool enableAIResultImageSave = config != null && config.ReadConfig<bool>("数据保存", "AI 结果存图");
            bool enableDefectSave = config != null && config.ReadConfig<bool>("数据保存", "缺陷存储");

            entries.Add(new LogEntry
            {
                TimeValue = logTime,
                Content = $"\t\tSG保存：\t原图{(enableOriginalImageSave ? "√" : "×")}\t截图{(enableScreenshotSave ? "√" : "×")}\t3D图像{(enable3DImageSave ? "√" : "×")}",
                SkipTimeStamp = true
            });
            entries.Add(new LogEntry
            {
                TimeValue = logTime,
                Content = $"\t\tAi保存：\t原图{(enableAIOriginalImageSave ? "√" : "×")}\t结果图{(enableAIResultImageSave ? "√" : "×")}\t缺陷信息{(enableDefectSave ? "√" : "×")}",
                SkipTimeStamp = true
            });
        }
    }
}
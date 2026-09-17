using System;
using System.Collections.Generic;
using System.Threading;
using Samsun.SGamma.Common;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Models;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Phases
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
            bool isProcessMonitoringOpen = IsProcessMonitoringOpen();
            bool enableOriginalImageSave = config != null && !config.ReadConfig<bool>("数据保存", "禁用图像(原图)保存");
            bool enableScreenshotSave = config != null && !config.ReadConfig<bool>("数据保存", "禁用图像(截图)保存");
            bool enable3DImageSave = config != null && config.ReadConfig<bool>("数据保存", "启用3D图像保存");
            bool enableAIOriginalImageSave = config != null && config.ReadConfig<bool>("数据保存", "AI 原图存图");
            bool enableAIResultImageSave = config != null && config.ReadConfig<bool>("数据保存", "AI 结果存图");
            bool enableDefectSave = config != null && config.ReadConfig<bool>("数据保存", "缺陷存储");
            entries.Add(new LogEntry
            {
                TimeValue = logTime,
                Content = $"\t\t流程监控：\t开关{(isProcessMonitoringOpen ? "√" : "×")}",
                SkipTimeStamp = true
            });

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

        /// <summary>判断流程监控窗口（Samsun.SGamma.Ui2.WorkflowEdit.Views.WinProcessMonitoring）是否处于打开状态</summary>
        private static bool IsProcessMonitoringOpen()
        {
            // 监控窗口属于宿主 SGamma 程序集，不在本插件内；按其完整类型名探测，避免对具体 SDK 窗口类型的编译期依赖。
            System.Windows.Application app = System.Windows.Application.Current;
            if (app == null)
                return false;

            System.Windows.Threading.Dispatcher dispatcher = app.Dispatcher;

            // Application.Windows 集合归 UI 线程所有；当前可能在流程引擎后台线程执行，必须封送到 Dispatcher 上读取，
            // 否则跨线程访问 Application.Windows 会抛 InvalidOperationException。
            bool opened = false;
            try
            {
                if (dispatcher.CheckAccess())
                {
                    opened = WindowsContainMonitoring(app);
                }
                else
                {
                    opened = dispatcher.Invoke(() => WindowsContainMonitoring(app));
                }
            }
            catch
            {
                // 任一环节异常都按未打开处理，绝不让监控探测影响流程日志的正常生成。
                opened = false;
            }

            return opened;
        }

        /// <summary>在【UI 线程】上枚举应用已打开的窗口，判断是否存在流程监控窗口（须由 Dispatcher 调用）</summary>
        private static bool WindowsContainMonitoring(System.Windows.Application app)
        {
            foreach (System.Windows.Window window in app.Windows)
            {
                if (window == null)
                    continue;

                if (string.Equals(window.GetType().FullName,
                        "Samsun.SGamma.Ui2.WorkflowEdit.Views.WinProcessMonitoring", StringComparison.Ordinal))
                {
                    // 出现在 Application.Windows 集合中即视为已打开
                    return true;
                }
            }

            return false;
        }
    }
}
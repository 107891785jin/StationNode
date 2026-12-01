using Samsun.SGamma.Log;
using System;
using System.Runtime.CompilerServices;

namespace Samsun.SGamma.StationNode.BackgroundThread
{
    /// <summary>
    /// 后台线程日志辅助类，封装 SGammaLog 调用
    /// 注意：软件关闭时设置 IsShuttingDown=true，所有日志方法直接返回，避免因 SGammaLog 阻塞导致死锁
    /// </summary>
    public class BackgroundThreadLog
    {
        private const string logModelName = "LogBackgroundThreadLog";

        /// <summary>
        /// 软件正在关闭标志。设为 true 时，所有日志方法直接返回，不调用 SGammaLog
        /// </summary>
        public static bool IsShuttingDown { get; set; } = false;

        public static void Info(string message, [CallerMemberName] string callerMembername = "")
        {
            if (IsShuttingDown) return;
            SGammaLog.Info(logModelName, message, callerMembername);
        }

        public static void Error(string message, [CallerMemberName] string callerMembername = "")
        {
            if (IsShuttingDown) return;
            // 不在此处弹 UI：后台线程直接操作界面会与 UI 线程互等，
            // 且单次失败弹窗会在量产环境形成弹窗风暴；异常统一走日志与 MES 告警链路
            SGammaLog.Error(logModelName, message, callerMembername);
        }

        public static void Error(string message, Exception ex, [CallerMemberName] string callerMembername = "")
        {
            if (IsShuttingDown) return;
            SGammaLog.Error(logModelName, message, ex, callerMembername);
        }

        /// <summary>
        /// 不受停机标志影响的 Error 写入，仅用于停机过程本身的故障诊断（否则诊断信息会被自身抑制）
        /// </summary>
        public static void ErrorAlways(string message, [CallerMemberName] string callerMembername = "")
        {
            SGammaLog.Error(logModelName, message, callerMembername);
        }

        public static void Warning(string message, [CallerMemberName] string callerMembername = "")
        {
            if (IsShuttingDown) return;
            SGammaLog.Warning(logModelName, message, callerMembername);
        }

        public static void Debug(string message, [CallerMemberName] string callerMembername = "")
        {
            if (IsShuttingDown) return;
            SGammaLog.Debug(logModelName, message, callerMembername);
        }

        public static void Fatal(string message, [CallerMemberName] string callerMembername = "")
        {
            if (IsShuttingDown) return;
            SGammaLog.Fatal(logModelName, message, callerMembername);
        }
    }
}

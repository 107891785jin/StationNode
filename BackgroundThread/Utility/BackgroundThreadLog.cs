using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Log;
using System;
using System.Runtime.CompilerServices;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread
{
    /// <summary>
    /// 后台线程日志辅助类，封装 SGammaLog 调用
    /// </summary>
    public class BackgroundThreadLog
    {
        private const string logModelName = "LogBackgroundThreadLog";

        public static void Info(string message, [CallerMemberName] string callerMembername = "")
        {
            SGammaLog.Info(logModelName, message, callerMembername);
        }

        public static void Error(string message, [CallerMemberName] string callerMembername = "")
        {
            TipExtension.Error(message);
            SGammaLog.Error(logModelName, message, callerMembername);
        }

        public static void Error(string message, Exception ex, [CallerMemberName] string callerMembername = "")
        {
            SGammaLog.Error(logModelName, message, ex, callerMembername);
        }

        public static void Warning(string message, [CallerMemberName] string callerMembername = "")
        {
            SGammaLog.Warning(logModelName, message, callerMembername);
        }

        public static void Debug(string message, [CallerMemberName] string callerMembername = "")
        {
            SGammaLog.Debug(logModelName, message, callerMembername);
        }

        public static void Fatal(string message, [CallerMemberName] string callerMembername = "")
        {
            SGammaLog.Fatal(logModelName, message, callerMembername);
        }
    }
}

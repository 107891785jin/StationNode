using Samsun.SGamma.Log;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace Samsun.SGamma.FlowTools.LogElementNode.Helpers
{
    public static class LogHelper
    {
        // 日志模型名称
        private const string logModelName = "PorcessLogNodeLog";

        public static void Info(string message, [CallerMemberName] string callerMembername = "")
        {
            SGammaLog.Info(logModelName, message, callerMembername);
        }


        public static void Error(string message, [CallerMemberName] string callerMembername = "")
        {
            SGammaLog.Error(logModelName, message, callerMembername);
        }

        // error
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

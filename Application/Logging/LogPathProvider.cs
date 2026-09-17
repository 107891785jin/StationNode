using Samsun.SGamma.StationNode.Helpers;

namespace Samsun.SGamma.StationNode.Application.Logging
{
    /// <summary>
    /// 日志根路径默认实现：委托 LogElementNodeHelper.LogRootDirectory（兼容门面）。
    /// </summary>
    internal sealed class LogPathProvider : ILogPathProvider
    {
        public string RootDirectory => LogElementNodeHelper.LogRootDirectory;
    }
}
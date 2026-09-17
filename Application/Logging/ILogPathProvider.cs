namespace Samsun.SGamma.StationNode.Application.Logging
{
    /// <summary>
    /// 日志根路径提供者：日志组件不再直接依赖 LogElementNodeHelper 静态路径，
    /// 统一通过本接口获取日志根目录，便于测试注入。
    /// </summary>
    public interface ILogPathProvider
    {
        /// <summary>日志根目录（如 SGamma 工程目录下的 Log 子目录）</summary>
        string RootDirectory { get; }
    }
}
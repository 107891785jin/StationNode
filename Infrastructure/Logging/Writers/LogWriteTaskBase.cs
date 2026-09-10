using System.Threading.Tasks;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Writers
{
    /// <summary>
    /// 日志写入任务抽象基类
    /// </summary>
    internal abstract class LogWriteTask
    {
        public abstract string Description { get; }

        public abstract Task ExecuteAsync();

        /// <summary>
        /// 文件键：用于写入分片路由。相同文件键的任务必须由同一消费者串行处理，保证同文件写入顺序一致。
        /// </summary>
        public abstract string FileKey { get; }
    }
}

using System.Threading.Tasks;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread
{
    /// <summary>
    /// 日志写入任务抽象基类
    /// </summary>
    internal abstract class LogWriteTask
    {
        public abstract string Description { get; }

        public abstract Task ExecuteAsync();

    }
}

using System.Collections.Generic;
using System.Linq;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Phases
{
    /// <summary>
    /// 触发异常滑动窗口：内部使用 Queue 保存最近 N 轮异常状态，并通过锁保证线程安全。
    /// 不再把 Queue 直接暴露给调用方，避免 Handler 在非线程安全场景下并发读写。
    /// </summary>
    internal sealed class TriggerExceptionWindow
    {
        private readonly Queue<bool> _items = new();
        private readonly object _sync = new();

        /// <summary>
        /// 记录一轮异常状态并判断是否达到触发异常阈值。
        /// 达到阈值时内部清空窗口并返回 true（触发连续异常报警）。
        /// </summary>
        public bool Record(bool isException, int totalRounds, int threshold)
        {
            lock (_sync)
            {
                _items.Enqueue(isException);

                while (_items.Count > totalRounds)
                    _items.Dequeue();

                int exceptionCount = _items.Count(v => v);

                if (exceptionCount >= threshold)
                {
                    _items.Clear();
                    return true;
                }

                return false;
            }
        }

        public void Clear()
        {
            lock (_sync)
                _items.Clear();
        }
    }
}
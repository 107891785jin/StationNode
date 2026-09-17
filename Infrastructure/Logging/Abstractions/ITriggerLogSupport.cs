using System;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions
{
    /// <summary>
    /// 触发日志所需的检测数据下行接口：清缓存（继承 <see cref="IDetectionCacheGuard"/>）+ 读取触发时间。
    /// 解耦 <see cref="TriggerLogTracker"/> 与 <see cref="DetectionEventStore"/>。实现方为 <see cref="DetectionEventStore"/>。
    /// </summary>
    internal interface ITriggerLogSupport : IDetectionCacheGuard
    {
        /// <summary>
        /// 获取缓存中该工位该检测名的所有触发时间（有序）。
        /// </summary>
        List<DateTime> GetAllTriggerTimes(string station, string detection);
    }
}
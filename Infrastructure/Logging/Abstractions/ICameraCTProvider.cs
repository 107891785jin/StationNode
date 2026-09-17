using System;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Abstractions
{
    /// <summary>
    /// 相机 CT 缓存读取/清除下行接口。解耦 <see cref="ProcessLogCacheStore"/> 与 <see cref="DetectionEventStore"/>：
    /// 时间日志生成时需要读取并清除各相机 CT（由检测日志生成时写入保存）。实现方为 <see cref="DetectionEventStore"/>。
    /// </summary>
    internal interface ICameraCTProvider
    {
        /// <summary>
        /// 获取指定工位当前轮次的各检测相机 CT 值（拷贝返回，读取无锁）。
        /// </summary>
        Dictionary<string, (double AlgoCT, double ResultCT)> GetCameraCTCache(string station);

        /// <summary>
        /// 清除指定工位的相机 CT 缓存（原子移除，无需加锁）。
        /// </summary>
        void ClearCameraCTCache(string station);
    }
}
using System.Threading;

namespace Samsun.SGamma.StationNode.Application.Interlocks
{
    /// <summary>
    /// 工位互斥（卡控）服务：决定当前工位是否可以进入（开始流程）。
    /// 当前默认实现为 <see cref="MqStationInterlockService"/>（互斥流程卡控，所有工位类型均参与）。
    /// 该服务只负责互斥决策与轮询等待，输出写入（SetResultOK/NG/Assign）与子节点执行由调用方 Scope 负责。
    /// </summary>
    public interface IStationInterlockService
    {
        /// <summary>
        /// 等待允许进入当前工位，返回卡控结果（含等待时长）。
        /// 未配置互斥流程的工位直接返回 <see cref="StationInterlockStatus.NotRequired"/>。
        /// </summary>
        /// <param name="stationName">当前工位名称</param>
        /// <param name="cancellationToken">取消令牌（用户停止时唤醒）</param>
        StationInterlockResult WaitForEnter(string stationName, CancellationToken cancellationToken);
    }
}
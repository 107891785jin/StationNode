using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Runtime.Abstractions;
using Samsun.SGamma.StationNode.Runtime.SGamma;
using System.Threading;

namespace Samsun.SGamma.StationNode.Application.Interlocks
{
    /// <summary>
    /// MQ 阶段卡控服务默认实现：
    /// 判断是否 MQ → 获取被卡阶段工位 → 轮询其流程状态直至 !=1、超时或取消。
    /// 只负责互斥决策，不负责 SGamma 输出写入与子节点执行。
    /// </summary>
    internal sealed class MqStationInterlockService : IStationInterlockService
    {
        private const int PollIntervalMs = 50;

        private readonly IClock _clock;

        internal MqStationInterlockService(IClock clock = null)
        {
            _clock = clock ?? new SystemClock();
        }

        /// <inheritdoc/>
        public StationInterlockResult WaitForEnter(string stationName, CancellationToken cancellationToken)
        {
            // 非 MQ 工位：无需卡控
            if (string.IsNullOrWhiteSpace(stationName) || !StationMqHelper.IsMq(stationName))
                return new StationInterlockResult(StationInterlockStatus.NotRequired, null, 0, null);

            // 无被卡阶段（非MQ阶段列表/少于2阶段/未命中自身）：按普通路径直接通过
            string blocked = StationMqHelper.GetBlockedStageName(stationName);
            if (string.IsNullOrWhiteSpace(blocked))
                return new StationInterlockResult(StationInterlockStatus.Passed, null, 0, null);

            // 被卡工位的流程状态变量
            var blockedVars = VariableHelper.FindGlobalVariables(blocked, "流程状态");
            if (blockedVars.Length == 0)
            {
                LogHelper.Warning($"MQ卡控：被卡工位[{blocked}]未找到流程状态变量，直接置 1");
                return new StationInterlockResult(StationInterlockStatus.Passed, blocked, 0, "被卡工位状态变量缺失，直接通过");
            }

            string blockedVarId = blockedVars[0].Id;
            int timeoutMs = StationMqHelper.GetTimeoutMs(stationName);
            long deadline = _clock.TickCount64 + timeoutMs;
            long cardStart = _clock.TickCount64;

            LogHelper.Debug($"MQ卡控开始: 当前工位={stationName}, 被卡工位={blocked}, 超时={timeoutMs}ms");

            while (!cancellationToken.IsCancellationRequested)
            {
                double value = VariableHelper.GetVariableNumberValue(blockedVarId);
                if (!double.IsNaN(value) && value != 1.0)
                {
                    // 被卡阶段已完成（!=1），允许进入
                    LogHelper.Debug($"MQ卡控完成: 被卡工位[{blocked}]状态={value}, 置当前工位[{stationName}]=1");
                    return new StationInterlockResult(StationInterlockStatus.Passed, blocked, _clock.TickCount64 - cardStart, null);
                }

                if (_clock.TickCount64 >= deadline)
                {
                    // 超时仍 =1
                    LogHelper.Warning($"MQ卡控超时: 当前工位={stationName}, 被卡工位={blocked} 状态一直为 1");
                    string message = $"MQ阶段卡控超时：{blocked}（{timeoutMs / 1000}s）";
                    return new StationInterlockResult(StationInterlockStatus.Timeout, blocked, _clock.TickCount64 - cardStart, message);
                }

                cancellationToken.WaitHandle.WaitOne(PollIntervalMs);
            }

            // 被取消
            return new StationInterlockResult(StationInterlockStatus.Cancelled, blocked, _clock.TickCount64 - cardStart, "中途退出");
        }
    }
}
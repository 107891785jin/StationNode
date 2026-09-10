using System;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Generation
{
    /// <summary>
    /// 流程各阶段时间点集合
    /// </summary>
    internal class TimePointCollection
    {
        public DateTime? StartTime { get; set; }
        public DateTime? ReceiveStartSignalTime { get; set; }
        public DateTime? ResetStartSignalTime { get; set; }
        public DateTime? ReceiveEndSignalTime { get; set; }
        public DateTime? ResetEndSignalTime { get; set; }
        public DateTime? SummaryStartTime { get; set; }
        public DateTime? SummaryEndTime { get; set; }
        public DateTime? MesStartTime { get; set; }
        public DateTime? MesEndTime { get; set; }
        public DateTime? GradeStartTime { get; set; }
        public DateTime? GradeEndTime { get; set; }
        public DateTime? OutputStartTime { get; set; }
        public DateTime? OutputEndTime { get; set; }
        public DateTime? End { get; set; }
        public DateTime? TriggerStartTime { get; set; }
        public DateTime? TriggerEndTime { get; set; }
        public DateTime? MeasureEndTime { get; set; }
        public DateTime? ResultEndTime { get; set; }

        public Dictionary<string, DateTime> CameraTriggerStart { get; } = [];
        public Dictionary<string, DateTime> CameraTriggerEnd { get; } = [];
        public Dictionary<string, DateTime> CameraAlgorithmEnd { get; } = [];
        public Dictionary<string, DateTime> CameraResultEnd { get; } = [];
    }
}

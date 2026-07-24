namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    public class LogParamModel
    {
        public int SummaryTimeout = 1000;
        public int MesTimeout = 1000;
        public int GradeTimeout = 1000;
        public bool TriggerMonitorEnabled = true;
        public int TriggerMonitorTotalRounds = 5;
        public int TriggerMonitorExceptionThreshold = 3;
        public bool ProcessLogEnabled = true;
        public bool DetectionLogEnabled = true;
        public bool TimingLogEnabled = true;
    }
}

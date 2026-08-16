using Samsun.SGamma.StationNode.BackgroundThread.Models;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Samsun.SGamma.StationNode.BackgroundThread
{
    /// <summary>
    /// 文本日志写入任务：按工位/日志类型/小时分文件写入，支持自动分片和公共模式
    /// </summary>
    internal class TextLogWriteTask : LogWriteTask
    {
        private readonly LogWriteRequest _request;

        public TextLogWriteTask(LogWriteRequest request) => _request = request;

        public int EntryCount => _request.Entries?.Count ?? 0;

        public override string Description => $"文本日志写入: {_request.StationName}/{_request.LogType}";

        public override Task ExecuteAsync()
        {
            WriteLogDirectly();

            return Task.CompletedTask;
        }

        /// <summary>
        /// 直接写入日志文件
        /// </summary>
        private void WriteLogDirectly()
        {
            var safeStation = LogFileHelper.SanitizeFileNamePart(_request.StationName.Trim());
            var safeLogType = LogFileHelper.SanitizeFileNamePart(_request.LogType.Trim());

            // 过滤空条目并规范化内容
            var newEntries = _request.Entries
                .Where(r => r != null && !string.IsNullOrEmpty(r.Content))
                .Select(r => new LogEntryWithTime(r.TimeValue, LogFileHelper.NormalizeTextContent(r.Content), r.SkipTimeStamp))
                .ToList();

            if (!newEntries.Any())
            {
                BackgroundThreadLog.Debug($"[TextLogWriter] 跳过空请求: 工位={safeStation}, 类型={safeLogType}");
                return;
            }

            var minTime = newEntries.Min(e => e.Time);
            var maxTime = newEntries.Max(e => e.Time);
            BackgroundThreadLog.Info($"[TextLogWriter] 开始直接写入: 工位={safeStation}, 类型={safeLogType}, " +
                $"条目数={newEntries.Count}, " +
                $"时间范围={minTime:yyyy-MM-dd HH:mm:ss.fff} ~ {maxTime:yyyy-MM-dd HH:mm:ss.fff}");

            // 按小时分组写入
            var groupedByHour = newEntries.GroupBy(e => new DateTime(e.Time.Year, e.Time.Month, e.Time.Day, e.Time.Hour, 0, 0));

            foreach (var group in groupedByHour)
            {
                var hourTime = group.Key;
                var dateDirectory = Path.Combine(_request.OutputRootDirectory, $"{hourTime:yyyy年MM月dd日}");
                var hourDirectory = Path.Combine(dateDirectory, $"{hourTime:yyyy年MM月dd日HH时}");
                Directory.CreateDirectory(hourDirectory);

                var sortedEntries = group.OrderBy(e => e.Time).ToList();

                if (safeStation == "公共")
                {
                    // 公共模式：写入所有工位的日志文件
                    LogFileHelper.WriteToAllStationLogs(hourDirectory, safeLogType, hourTime, sortedEntries);
                }
                else if (safeLogType == "耗时日志")
                {
                    // 耗时日志：文件 {耗时} [流程名] 日志 HH时.txt，直接放在小时目录下
                    var safeFlowName = LogFileHelper.SanitizeFileNamePart((_request.DetectionName ?? "默认流程").Trim());
                    var fileName = $"{{耗时}} [{safeFlowName}] 日志 {hourTime:HH}时.txt";
                    var baseFilePath = Path.Combine(hourDirectory, fileName);
                    var currentFile = LogFileHelper.GetCurrentFilePath(baseFilePath);

                    LogFileHelper.AppendEntriesToFile(currentFile, sortedEntries);

                    BackgroundThreadLog.Info($"[TextLogWriter] 耗时日志写入完成: 文件={currentFile}, " +
                        $"写入行数={sortedEntries.Count}, " +
                        $"时间范围={sortedEntries.First().Time:yyyy-MM-dd HH:mm:ss.fff} ~ {sortedEntries.Last().Time:yyyy-MM-dd HH:mm:ss.fff}");
                }
                else if (safeLogType == "调试日志")
                {
                    // 调试日志：文件 {调试} [流程名] 日志 HH时.txt，直接放在小时目录下
                    var safeFlowName = LogFileHelper.SanitizeFileNamePart((_request.DetectionName ?? "默认流程").Trim());
                    var fileName = $"{{调试}} [{safeFlowName}] 日志 {hourTime:HH}时.txt";
                    var baseFilePath = Path.Combine(hourDirectory, fileName);
                    var currentFile = LogFileHelper.GetCurrentFilePath(baseFilePath);

                    LogFileHelper.AppendEntriesToFile(currentFile, sortedEntries);

                    BackgroundThreadLog.Info($"[TextLogWriter] 调试日志写入完成: 文件={currentFile}, " +
                        $"写入行数={sortedEntries.Count}, " +
                        $"时间范围={sortedEntries.First().Time:yyyy-MM-dd HH:mm:ss.fff} ~ {sortedEntries.Last().Time:yyyy-MM-dd HH:mm:ss.fff}");
                }
                else
                {
                    // 普通模式：写入指定工位的日志文件，直接放在小时目录下
                    string fileNamePrefix = $"[{safeStation}]";
                    if (!string.IsNullOrWhiteSpace(_request.DetectionName))
                    {
                        var safeDetection = LogFileHelper.SanitizeFileNamePart(_request.DetectionName.Trim());
                        fileNamePrefix = $"{fileNamePrefix}《{safeDetection}》";
                    }

                    var fileName = $"{fileNamePrefix} {safeLogType} {hourTime:HH}时.txt";
                    var baseFilePath = Path.Combine(hourDirectory, fileName);
                    var currentFile = LogFileHelper.GetCurrentFilePath(baseFilePath);

                    LogFileHelper.AppendEntriesToFile(currentFile, sortedEntries);

                    BackgroundThreadLog.Info($"[TextLogWriter] 直接写入完成: 文件={currentFile}, " +
                        $"写入行数={sortedEntries.Count}, " +
                        $"时间范围={sortedEntries.First().Time:yyyy-MM-dd HH:mm:ss.fff} ~ {sortedEntries.Last().Time:yyyy-MM-dd HH:mm:ss.fff}");

                }
            }

            // 流程日志：缓存条目，检测 -----End 时生成时间日志
            if (safeLogType == "流程日志" && safeStation != "公共")
            {
                LogWriteManager.Instance.CacheProcessLogAndGenerateTimeLog(safeStation, _request.OutputRootDirectory, newEntries);
            }
        }
    }
}

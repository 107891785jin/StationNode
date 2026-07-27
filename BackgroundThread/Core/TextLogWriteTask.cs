using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread.Models;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread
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
                Directory.CreateDirectory(dateDirectory);

                var sortedEntries = group.OrderBy(e => e.Time).ToList();

                if (safeStation == "公共")
                {
                    // 公共模式：写入所有工位的日志文件
                    LogFileHelper.WriteToAllStationLogs(dateDirectory, safeLogType, hourTime, sortedEntries);
                }
                else if (safeLogType == "耗时日志")
                {
                    // 耗时日志：文件夹 [耗时] 检测名，文件 [耗时] 检测名 HH时.txt
                    var safeCategory = LogFileHelper.SanitizeFileNamePart((_request.DetectionName ?? "默认分类").Trim());
                    var subDirName = $"[耗时] {safeCategory}";
                    var fileDirectory = Path.Combine(dateDirectory, subDirName);
                    Directory.CreateDirectory(fileDirectory);

                    var fileName = $"[耗时] {safeCategory} {hourTime:HH}时.txt";
                    var baseFilePath = Path.Combine(fileDirectory, fileName);
                    var currentFile = LogFileHelper.GetCurrentFilePath(baseFilePath);

                    LogFileHelper.AppendEntriesToFile(currentFile, sortedEntries);

                    BackgroundThreadLog.Info($"[TextLogWriter] 耗时日志写入完成: 文件={currentFile}, " +
                        $"写入行数={sortedEntries.Count}, " +
                        $"时间范围={sortedEntries.First().Time:yyyy-MM-dd HH:mm:ss.fff} ~ {sortedEntries.Last().Time:yyyy-MM-dd HH:mm:ss.fff}");
                }
                else
                {
                    // 普通模式：写入指定工位的日志文件
                    // 检测类日志（DetectionName 非空）写入子目录 [工位]《检测名》
                    string fileDirectory = dateDirectory;
                    string fileNamePrefix = $"[{safeStation}]";
                    if (!string.IsNullOrWhiteSpace(_request.DetectionName))
                    {
                        var safeDetection = LogFileHelper.SanitizeFileNamePart(_request.DetectionName.Trim());
                        var subDirName = $"{fileNamePrefix}《{safeDetection}》";
                        fileDirectory = Path.Combine(dateDirectory, subDirName);
                        fileNamePrefix = $"{fileNamePrefix}《{safeDetection}》";
                    }
                    Directory.CreateDirectory(fileDirectory);

                    var fileName = $"{fileNamePrefix} {safeLogType} {hourTime:HH}时.txt";
                    var baseFilePath = Path.Combine(fileDirectory, fileName);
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

using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.StationNode.Helpers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Samsun.SGamma.StationNode.BackgroundThread
{
    /// <summary>
    /// 日志文件写入辅助工具：文件分片、格式化、内容规范化、文件名清理
    /// </summary>
    internal static class LogFileHelper
    {
        /// <summary>
        /// 单文件最大大小（5MB），超过后自动分片
        /// </summary>
        private const long MaxFileSize = 5 * 1024 * 1024;

        /// <summary>
        /// 获取当前应写入的文件路径，超过大小阈值时自动创建分片文件
        /// </summary>
        public static string GetCurrentFilePath(string baseFilePath)
        {
            var directory = Path.GetDirectoryName(baseFilePath)!;
            var fileNameWithoutExt = Path.GetFileNameWithoutExtension(baseFilePath);
            var ext = Path.GetExtension(baseFilePath);

            var baseInfo = new FileInfo(baseFilePath);
            if (!baseInfo.Exists)
            {
                return baseFilePath;
            }

            var allFiles = new List<string> { baseFilePath };
            if (Directory.Exists(directory))
            {
                allFiles.AddRange(Directory.GetFiles(directory, $"{fileNameWithoutExt}-*{ext}"));
            }

            var fileWithIndex = allFiles.Select(f =>
            {
                var name = Path.GetFileNameWithoutExtension(f);
                var index = 0;
                if (name.Length > fileNameWithoutExt.Length && name[fileNameWithoutExt.Length] == '-')
                {
                    var suffix = name.Substring(fileNameWithoutExt.Length + 1);
                    int.TryParse(suffix, out index);
                }
                return new { File = f, Index = index };
            }).OrderBy(x => x.Index).ToList();

            var last = fileWithIndex.Last();
            var lastInfo = new FileInfo(last.File);
            if (lastInfo.Exists && lastInfo.Length >= MaxFileSize)
            {
                var nextIndex = last.Index + 1;
                return Path.Combine(directory, $"{fileNameWithoutExt}-{nextIndex:D3}{ext}");
            }

            return last.File;
        }

        /// <summary>
        /// 追加日志条目到文件
        /// </summary>
        public static void AppendEntriesToFile(string filePath, List<LogEntryWithTime> entries)
        {
            var builder = new StringBuilder();
            foreach (var entry in entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Content))
                {
                    builder.AppendLine();
                }
                else if (entry.SkipTimeStamp)
                {
                    builder.AppendLine(entry.Content.TrimEnd('\r', '\n'));
                }
                else
                {
                    builder.AppendLine(FormatLogEntry(entry));
                }
            }
            AppendAllTextWithRetry(filePath, builder.ToString());
        }

        /// <summary>
        /// 带有限重试的文本追加写入，降低文件短暂占用或杀毒扫描导致的偶发写入失败概率。
        /// 同一路径的写入在进程内串行化：分片消费者与停机排空可能在不同线程写同一文件，
        /// 串行化后不会再出现 FileShare 冲突导致的整批丢失或内容交错。
        /// </summary>
        private static void AppendAllTextWithRetry(string filePath, string content)
        {
            const int maxAttempts = 3;
            var delayMs = 50;
            var fileLock = GetFileWriteLock(filePath);

            lock (fileLock)
            {
                for (var attempt = 1; attempt <= maxAttempts; attempt++)
                {
                    try
                    {
                        File.AppendAllText(filePath, content, Encoding.UTF8);
                        return;
                    }
                    catch (IOException ex) when (attempt < maxAttempts)
                    {
                        BackgroundThreadLog.Warning($"[TextLogWriter] 文件写入失败，准备重试({attempt}/{maxAttempts}): {filePath}, {ex.Message}");
                        Thread.Sleep(delayMs);
                        delayMs *= 2;
                    }
                    catch (UnauthorizedAccessException ex) when (attempt < maxAttempts)
                    {
                        BackgroundThreadLog.Warning($"[TextLogWriter] 文件访问被拒绝，准备重试({attempt}/{maxAttempts}): {filePath}, {ex.Message}");
                        Thread.Sleep(delayMs);
                        delayMs *= 2;
                    }
                    catch (IOException ex)
                    {
                        BackgroundThreadLog.Error($"[TextLogWriter] 文件写入最终失败({maxAttempts}/{maxAttempts})，日志数据丢失: {filePath}, {ex.Message}");
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        BackgroundThreadLog.Error($"[TextLogWriter] 文件访问最终被拒绝({maxAttempts}/{maxAttempts})，日志数据丢失: {filePath}, {ex.Message}");
                    }
                }
            }
        }

        /// <summary>按文件路径的写入锁（路径数量有限，超限时整体清理避免无界增长）</summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, object> FileWriteLocks
            = new(StringComparer.OrdinalIgnoreCase);

        private const int FileWriteLockCacheLimit = 512;

        private static object GetFileWriteLock(string filePath)
        {
            if (FileWriteLocks.Count > FileWriteLockCacheLimit)
                FileWriteLocks.Clear();

            return FileWriteLocks.GetOrAdd(filePath, _ => new object());
        }

        /// <summary>
        /// 格式化单条日志条目：前置换行保留 + 时间戳前缀 + 多行处理
        /// </summary>
        public static string FormatLogEntry(LogEntryWithTime entry)
        {
            var content = entry.Content ?? string.Empty;

            var leadingBlankLines = 0;
            var remainingContent = content;

            while (remainingContent.StartsWith("\r\n"))
            {
                leadingBlankLines++;
                remainingContent = remainingContent.Substring(2);
            }
            while (remainingContent.StartsWith("\n") || remainingContent.StartsWith("\r"))
            {
                leadingBlankLines++;
                remainingContent = remainingContent.Substring(1);
            }

            var lines = remainingContent.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None);

            var builder = new StringBuilder();

            for (var i = 0; i < leadingBlankLines; i++)
            {
                builder.AppendLine();
            }

            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (i == 0)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        builder.Append($"【{entry.Time:HH时mm分ss秒fff毫秒}】{line}");
                    }
                }
                else
                {
                    builder.AppendLine();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        builder.Append($"【{entry.Time:HH时mm分ss秒fff毫秒}】{line}");
                    }
                }
            }

            return builder.ToString();
        }

        /// <summary>
        /// 工位名归一：把“工位N / StationN / สถานีN”统一为“工位N”。
        /// 日志目录、文件名与时间日志缓存键都基于归一结果，避免界面语言切换后同一工位分裂成两套日志；
        /// 非纯工位编号命名（如 [上料工位2]、[CCD1]）保持原样。
        /// </summary>
        public static string NormalizeStationName(string stationName)
        {
            if (string.IsNullOrWhiteSpace(stationName))
                return string.Empty;

            try
            {
                string trimmed = stationName.Trim();
                int number = NameNormalizer.ExtractTrailingNumber(trimmed);
                if (number <= 0)
                    return trimmed;

                string prefix = NameNormalizer.RemoveStationKeyword(NameNormalizer.RemoveTrailingNumber(trimmed));
                return string.IsNullOrWhiteSpace(prefix)
                    ? $"{FlowNameMatcher.StationKeyword}{number}"
                    : trimmed;
            }
            catch (Exception ex)
            {
                LogHelper.Debug($"工位名归一失败，返回原文: 工位={stationName}, {ex.Message}");
                return stationName.Trim();
            }
        }

        /// <summary>
        /// 清理文件名中的非法字符
        /// </summary>
        public static string SanitizeFileNamePart(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "未命名";
            }

            var invalidChars = Path.GetInvalidFileNameChars();
            var result = value;
            foreach (var invalidChar in invalidChars)
            {
                result = result.Replace(invalidChar, '_');
            }

            return result;
        }

        /// <summary>
        /// 公共模式：将日志写入日期目录下所有工位的对应日志文件
        /// </summary>
        public static void WriteToAllStationLogs(string dateDirectory, string logType, DateTime hourTime, List<LogEntryWithTime> entries)
        {
            if (!Directory.Exists(dateDirectory))
            {
                BackgroundThreadLog.Info($"[TextLogWriter] 公共模式: 日期目录不存在，跳过写入");
                return;
            }

            var pattern = $"* {logType} {hourTime:HH}时.txt";
            var stationFiles = Directory.GetFiles(dateDirectory, pattern)
                .Select(Path.GetFileName)
                .ToList();

            var stationNames = new HashSet<string>();
            foreach (var fileName in stationFiles)
            {
                if (string.IsNullOrWhiteSpace(fileName))
                    continue;

                var match = Regex.Match(fileName, @"\[([^\]]+)\]");
                if (match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value))
                {
                    stationNames.Add(match.Groups[1].Value);
                }
            }

            if (stationNames.Count == 0)
            {
                BackgroundThreadLog.Info($"[TextLogWriter] 公共模式: 未找到任何工位的日志文件，跳过写入");
                return;    
            }

            BackgroundThreadLog.Info($"[TextLogWriter] 公共模式: 找到 {stationNames.Count} 个工位，准备写入日志");

            foreach (var stationName in stationNames)
            {
                var fileName = $"[{stationName}] {logType} {hourTime:HH}时.txt";
                var baseFilePath = Path.Combine(dateDirectory, fileName);
                var currentFile = GetCurrentFilePath(baseFilePath);

                AppendEntriesToFile(currentFile, entries);

                BackgroundThreadLog.Info($"[TextLogWriter] 公共模式写入完成: 文件={currentFile}, 写入行数={entries.Count}");
            }
        }
    }
}

using OfficeOpenXml;
using OfficeOpenXml.Style;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Diagnostics;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Samsun.SGamma.StationNode.Infrastructure.Logging.Writers
{
    /// <summary>
    /// Excel 写入任务：将时间间隔数据写入 Excel 文件
    /// </summary>
    internal class ExcelWriteTask : LogWriteTask
    {
        private readonly TimeIntervalExcelWriteRequest _request;

        public ExcelWriteTask(TimeIntervalExcelWriteRequest request) => _request = request;

        public override string Description => $"Excel写入: {_request.FileNamePrefix}, 行数={_request.Rows?.Count ?? 0}";

        /// <summary>
        /// 文件键：输出目录+文件名前缀，保证同一 Excel 文件的任务串行执行
        /// </summary>
        public override string FileKey => $"{_request.OutputDirectory}|{_request.FileNamePrefix}";

        public override async Task ExecuteAsync()
        {
            BackgroundThreadLog.Info($"[ExcelWriter] 开始写入Excel: 目录={_request.OutputDirectory}, 前缀={_request.FileNamePrefix}, 行数={_request.Rows.Count}");

            if (!_request.Rows.Any())
            {
                BackgroundThreadLog.Warning("[ExcelWriter] 写入数据为空，跳过");
                return;
            }

            var sortedRows = _request.Rows.OrderBy(row => row.StartTimeValue).ToList();

            var dataBaseTime = sortedRows.First().StartTimeValue;
            var fileInfo = new FileInfo(Path.Combine(_request.OutputDirectory, $"{_request.FileNamePrefix}_{dataBaseTime:yyyyMMdd_HH}.xlsx"));

            if (fileInfo.Directory is { Exists: false })
            {
                BackgroundThreadLog.Info($"[ExcelWriter] 创建目录: {fileInfo.Directory.FullName}");
                fileInfo.Directory.Create();
            }

            using var package = new ExcelPackage(fileInfo);
            ExcelWorksheet worksheet;

            if (fileInfo.Exists)
            {
                worksheet = package.Workbook.Worksheets.FirstOrDefault(w => w.Name == "时间间隔")
                            ?? package.Workbook.Worksheets.Add("时间间隔");
            }
            else
            {
                worksheet = package.Workbook.Worksheets.Add("时间间隔");
                InitializeWorksheet(worksheet);
            }

            var startRow = worksheet.Dimension?.Rows ?? 1;
            startRow = startRow == 1 ? 2 : startRow + 1;

            for (var i = 0; i < sortedRows.Count; i++)
            {
                var row = startRow + i;
                var data = sortedRows[i];

                worksheet.Cells[row, 1].Value = data.StartTimeValue.ToString("yyyy-MM-dd HH:mm:ss.fff");
                worksheet.Cells[row, 2].Value = data.Sequence;
                worksheet.Cells[row, 3].Value = data.StartTimeLabel;
                worksheet.Cells[row, 4].Value = data.StartTimeContent;
                worksheet.Cells[row, 5].Value = data.StartTimeValue.ToString("yyyy-MM-dd HH:mm:ss.fff");
                worksheet.Cells[row, 6].Value = data.EndTimeLabel;
                worksheet.Cells[row, 7].Value = data.EndTimeContent;
                worksheet.Cells[row, 8].Value = data.EndTimeValue.ToString("yyyy-MM-dd HH:mm:ss.fff");
                worksheet.Cells[row, 9].Value = data.IntervalMilliseconds;
                worksheet.Cells[row, 10].Value = data.IntervalText;
            }

            await package.SaveAsync();
            BackgroundThreadLog.Info($"[ExcelWriter] Excel写入完成: {fileInfo.FullName}, 写入行数={_request.Rows.Count}");
        }

        /// <summary>
        /// 初始化工作表表头
        /// </summary>
        private static void InitializeWorksheet(ExcelWorksheet worksheet)
        {
            worksheet.Cells[1, 1].Value = "记录时间";
            worksheet.Cells[1, 2].Value = "序号";
            worksheet.Cells[1, 3].Value = "开始标签";
            worksheet.Cells[1, 4].Value = "开始内容";
            worksheet.Cells[1, 5].Value = "开始时间";
            worksheet.Cells[1, 6].Value = "结束标签";
            worksheet.Cells[1, 7].Value = "结束内容";
            worksheet.Cells[1, 8].Value = "结束时间";
            worksheet.Cells[1, 9].Value = "间隔(毫秒)";
            worksheet.Cells[1, 10].Value = "间隔文本";

            worksheet.Cells[1, 1, 1, 10].Style.Font.Bold = true;
            worksheet.Cells[1, 1, 1, 10].Style.Fill.PatternType = ExcelFillStyle.Solid;
            worksheet.Cells[1, 1, 1, 10].Style.Fill.BackgroundColor.SetColor(Color.LightBlue);
            worksheet.Cells[1, 1, 1, 10].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            worksheet.Column(1).Width = 20;
            worksheet.Column(2).Width = 8;
            worksheet.Column(3).Width = 15;
            worksheet.Column(4).Width = 20;
            worksheet.Column(5).Width = 22;
            worksheet.Column(6).Width = 15;
            worksheet.Column(7).Width = 20;
            worksheet.Column(8).Width = 22;
            worksheet.Column(9).Width = 12;
            worksheet.Column(10).Width = 15;
        }
    }
}

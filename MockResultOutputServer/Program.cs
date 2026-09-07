using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

/// <summary>
/// 模拟"结果输出缓存"取缓存项接口。
/// POST /api/result-output/result-output-get-cache-item?isDebug=false&amp;key=111
/// 仅返回分档请求节点所需要的字段（重点 data.gradedResult）。
/// </summary>
app.MapPost("/api/result-output/result-output-get-cache-item", ([FromQuery] bool isDebug, [FromQuery] string? key) =>
{
    var gradedResult = BuildGradedResult(key ?? string.Empty);
    return Results.Ok(new
    {
        statusCode = 200,
        data = new
        {
            isDebug,
            hasReaded = false,
            key,
            createTime = DateTimeOffset.Now.ToString("O"),
            isOk = 0,
            id = Guid.NewGuid().ToString("N").ToUpperInvariant(),
            fromIp = "本机",
            datas = new Dictionary<string, object>(),
            cavity = 0,
            name = "缓存结果1",
            index = 0,
            workStationNo = 5,
            taskStartTime = "0001-01-01T00:00:00",
            taskEndTime = "0001-01-01T00:00:00",
            userOrderNo = "00000000000045611112",
            gradedResult
        },
        succeeded = true,
        errors = "",
        extras = "",
        timestamp = DateTimeOffset.Now.ToUnixTimeMilliseconds(),
        stack = ""
    });
});

// 仅用于演示/联调：按 key 生成一组与位数相关的分档值，格式与缓存约定一致（、分隔）
string BuildGradedResult(string key)
{
    // key 为虚拟码文本（如 "111" 或 "1001、1002、1003"）。此处返回示例分档值，可按需调整。
    if (string.IsNullOrWhiteSpace(key))
        return "";

    var codes = key.Split(new[] { '、', ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
    return string.Join("、", codes.Select((_, i) => (i % 2 == 0) ? "0" : "1"));
}

// 端口可配置：默认 5000（与节点内 http://localhost:5000 一致）；可用环境变量 PORT 覆盖以便本地联调
var port = ReadPort(builder);
app.Run($"http://0.0.0.0:{port}");

static int ReadPort(WebApplicationBuilder builder)
{
    if (builder.Configuration["PORT"] is string p && int.TryParse(p, out var parsed))
        return parsed;
    return 5000;
}
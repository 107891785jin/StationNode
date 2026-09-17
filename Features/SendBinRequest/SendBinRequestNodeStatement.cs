using Samsun.SGamma.Common;
using Samsun.SGamma.Correspondence;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Infrastructure.Logging.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.SendBinRequest.Presentation;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.SendBinRequest
{
    /// <summary>
    /// 分档请求节点执行逻辑。
    /// 1) 轮询标志位地址，值 &gt; 0 表示有分档请求，否则按间隔延时重读（参考信号判断节点）；
    /// 2) 有请求后按指定类型从虚拟码首地址连续读取 n 个产品的虚拟码；
    /// 3) 向分档首地址连续写入 n 个产品的分档信号（当前暂全写 1，分档信号读取逻辑后续补充）。
    /// </summary>
    internal class SendBinRequestNodeStatement : BaseStatement
    {
        private SendBinRequestNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;

        public SendBinRequestNodeStatement(SendBinRequestNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            ResolveCachedContext();
        }

        /// <summary>
        /// 在构造时一次性解析任务树获取工位名，避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var taskTree = _workflowDesigner?.GetTaskTree(ElementNode);
                if (taskTree == null)
                    return;

                BoTree<AElementNode> taskTreeDynamic = taskTree;
                string taskTreeName = taskTreeDynamic?.Data?.Name ?? string.Empty;
                _cachedStationName = LogElementNodeHelper.GetStationSegments(taskTreeName).FirstOrDefault();
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"分档请求节点解析上下文失败: {ex.Message}");
            }
        }

        public override EnumValidationStatus Validate()
        {
            ValidationScope?.Define(OutputDefines, TaskId, Id);
            return EnumValidationStatus.Success;
        }

        public override ExecutionResult Run()
        {
            try
            {
                // 0. 参数校验
                var inputs = AlgElementNode.Inputs;
                if (inputs == null)
                {
                    return FailWithOutputs("未配置节点参数".ToLanguage());
                }

                // 1. 校验工位名
                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    return FailWithOutputs("无法获取工位名称".ToLanguage());
                }

                // 2. 获取设备名（未配置时回退到设备列表第一个）
                string deviceName = StationDeviceHelper.GetEffectiveDeviceName(stationName);
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    return FailWithOutputs($"工位[{stationName}]未配置设备且设备列表为空".ToLanguage());
                }

                // 3. 标志位：判定是否有分档请求（值 > 0 有效），否则按间隔延时重读
                if (!WaitForBinRequest(deviceName, out double flagValue))
                {
                    return FailWithOutputs("等待分档请求被取消".ToLanguage());
                }

                // 记录收到标志位信号的时刻，供运行日志 -----Start 使用
                var flagReceiveTime = DateTime.Now;

                int productCount = inputs.VirtualCodeCount;
                if (productCount < 1)
                    productCount = 1;

                // 4. 虚拟码：按指定类型从首地址连续读取 n 个产品的虚拟码
                var virtualCodes = ReadVirtualCodes(deviceName, inputs, productCount);
                var vcEnd = DateTime.Now;
                var virtualCodeText = string.Join("、", virtualCodes);

                // 5. 分档：以读取到的虚拟码作为 key 从结果缓存读取各产品的分档结果，并用"连续数组值"方式写入
                var binValues = ResolveBinValues(virtualCodes);
                var resolveEnd = DateTime.Now;
                bool writeOk = true;
                if (!string.IsNullOrWhiteSpace(inputs.BinAddress))
                {
                    if (binValues.Count == 0)
                    {
                        LogHelper.Warning($"未获取到分档结果: 工位={stationName}, 虚拟码=[{virtualCodeText}]");
                        return FailWithOutputs("未获取到分档结果".ToLanguage(), virtualCodeText);
                    }

                    // 向 PLC 寄存器写入连续数组类型值（从分档首地址起连续写入 n 个产品的分档值）
                    var writeItem = new DeviceWriteItem
                    {
                        DeviceDriveName = deviceName,
                        Address = inputs.BinAddress,
                        DataType = inputs.BinType
                    };
                    var writeValues = binValues
                        .Select(v => (IVariableValue)new SwNumberVariableValue(v))
                        .ToArray();
                    writeOk = DeviceDriverHelper.WriteRegister(writeItem, writeValues);
                    if (!writeOk)
                    {
                        LogHelper.Warning($"写入分档信号失败: 工位={stationName}, 设备={deviceName}, 地址={inputs.BinAddress}, 数量={writeValues.Length}");
                        return FailWithOutputs($"写入分档信号失败: 地址={inputs.BinAddress}", virtualCodeText);
                    }
                }

                string binResultText = writeOk
                    ? $"（分档信号：起始地址={inputs.BinAddress}，分档结果={string.Join("、", binValues.Select(v => v.ToString("0")))}）"
                    : "（分档信号：未写入）";
                var binEnd = DateTime.Now;

                LogHelper.Debug($"分档请求处理完成: 工位={stationName}, 标志位值={flagValue}, 虚拟码=[{virtualCodeText}], 分档数量={productCount}");

                // 6. 写入分档请求运行日志（时间列表首元素为收到标志位时刻，其余为各阶段结束时刻，耗时由相邻时间刻在函数内计算）
                var logTimes = new List<DateTime> { flagReceiveTime, vcEnd, resolveEnd, binEnd };
                SubmitRunLog(stationName, virtualCodeText, binValues, logTimes);

                // 7. 输出：返回状态=索引0(SetResultOK/NG)；返回信息=索引1(成功"成功！"失败"错误：原因！")；虚拟码=索引2、分档结果=索引3
                Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                Assign(2, new SwTextVariableValue(virtualCodeText));
                Assign(3, new SwTextVariableValue(binResultText));
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"分档请求节点执行异常", ex);
                return FailWithOutputs($"执行异常: {ex.Message}");
            }
        }

        /// <summary>
        /// 轮询标志位地址：值 &gt; 0 表示有分档请求；失败或值 ≤ 0 时按间隔延时后重读，直到有请求或取消。
        /// </summary>
        private bool WaitForBinRequest(string deviceName, out double flagValue)
        {
            flagValue = 0;
            string address = AlgElementNode.Inputs?.FlagAddress;
            if (string.IsNullOrWhiteSpace(address))
                return false;

            int waitMs = (AlgElementNode.Inputs?.FlagIntervalMs ?? 0) > 0 ? AlgElementNode.Inputs.FlagIntervalMs : 50;

            while (!Cancellation.IsCancellationRequested)
            {
                if (DeviceDriverHelper.TryReadRegister(deviceName, address, "ushort", out double value))
                {
                    if (value > 0)
                    {
                        flagValue = value;
                        LogHelper.Debug($"分档请求有效: 设备={deviceName}, 地址={address}, 值={value}");

                        // 读取到标志地址信息后，发送 0 清除该地址
                        try
                        {
                            DeviceDriverHelper.WriteRegister(deviceName, address, 0, "ushort");
                        }
                        catch (Exception ex)
                        {
                            LogHelper.Warning($"清除分档请求标志位失败: 设备={deviceName}, 地址={address}, {ex.Message}");
                        }
                        return true;
                    }
                }

                // 未读到有效值，等待间隔后重读
                Cancellation.Token.WaitHandle.WaitOne(waitMs);
            }

            return false;
        }

        /// <summary>
        /// 按指定类型从虚拟码首地址连续读取 n 个产品的虚拟码，返回虚拟码列表。
        /// 数字类型单次连续读（首地址+数据长度+数据类型）；字符串类型按"字符长度"逐产品读定长文本。
        /// </summary>
        private List<string> ReadVirtualCodes(string deviceName, WinSendBinRequestNodeVM inputs, int count)
        {
            if (string.IsNullOrWhiteSpace(inputs.VirtualCodeAddress) || count < 1)
                return new List<string>();

            bool isText = string.Equals(inputs.VirtualCodeType, "string", System.StringComparison.OrdinalIgnoreCase);
            if (isText)
                return ReadTextVirtualCodes(deviceName, inputs, count);

            var values = DeviceDriverHelper.ReadRegister(new DeviceReadItem
            {
                DeviceDriveName = deviceName,
                Address = inputs.VirtualCodeAddress,
                DataType = inputs.VirtualCodeType,
                DataLen = count
            });
            var texts = new List<string>(values.Length);
            foreach (var v in values)
            {
                if (v == null)
                    continue;

                string text = v is SwNumberVariableValue num ? TrimNumberText(num.Result) : (v.ToString() ?? string.Empty);
                if (!string.IsNullOrEmpty(text))
                    texts.Add(text);
            }

            return texts;
        }

        /// <summary>
        /// 字符串类型：每个产品为定长字符串（length 为字符个数）。
        /// 一个寄存器占 2 个字符，单个产品需 ceil(length/2) 个寄存器，
        /// 地址按该步长递增（首地址 + i * ceil(length/2)）。
        /// </summary>
        private List<string> ReadTextVirtualCodes(string deviceName, WinSendBinRequestNodeVM inputs, int count)
        {
            int length = inputs.VirtualCodeLength > 0 ? inputs.VirtualCodeLength : 4;
            int regsPerString = (int)Math.Ceiling(length / 2.0); // 一个寄存器 2 个字符
            var texts = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                var values = DeviceDriverHelper.ReadRegister(new DeviceReadItem
                {
                    DeviceDriveName = deviceName,
                    Address = OffsetAddress(inputs.VirtualCodeAddress, i * regsPerString),
                    DataType = "string",
                    DataLen = length
                });

                string text = values.Length > 0 ? values[0]?.ToString() ?? string.Empty : string.Empty;
                if (!string.IsNullOrEmpty(text))
                    texts.Add(text);
            }
            return texts;
        }

        /// <summary>
        /// 将读取到的数字值规范化为文本（去除多余尾零）
        /// </summary>
        private static string TrimNumberText(double value)
        {
            return value.ToString("0.############", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 文本寄存器地址按"顺序 + offset"递增（如 "DM1000" + 1 = "DM1001"；非纯数字结尾返回原地址）
        /// </summary>
        private static string OffsetAddress(string address, int offset)
        {
            if (offset == 0 || string.IsNullOrWhiteSpace(address))
                return address;

            int i = address.Length - 1;
            while (i >= 0 && char.IsDigit(address[i]))
                i--;

            string numPart = address.Substring(i + 1);
            string prefix = address.Substring(0, i + 1);

            if (int.TryParse(numPart, out int val))
                return prefix + (val + offset);

            return address;
        }

        /// <summary>失败时统一设置 NG 状态并输出：返回信息=索引1(错误：原因！)、虚拟码=索引2、分档结果=索引3，返回 Error</summary>
        private ExecutionResult FailWithOutputs(string reason, string virtualCodeText = null)
        {
            SetResultNG(reason);
            Assign(1, new SwTextVariableValue($"错误：{reason}！"));
            Assign(2, new SwTextVariableValue(virtualCodeText ?? string.Empty));
            Assign(3, new SwTextVariableValue(string.Empty));
            return ExecutionResult.Error;
        }

        /// <summary>
        /// 逐条以单个虚拟码作为 key，POST 本地结果输出缓存服务获取缓存项，
        /// 取出各条的 data.gradedResult 文本并解析为各产品的分档值数值列表。
        /// isDebug 取父类属性（透传到服务 isDebug 参数）。
        /// </summary>
        private List<double> ResolveBinValues(IList<string> virtualCodes)
        {
            var result = new List<double>();
            if (virtualCodes == null || virtualCodes.Count == 0)
                return result;

            using var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(1);

            foreach (var code in virtualCodes)
            {
                if (string.IsNullOrWhiteSpace(code))
                    continue;

                var gradedText = QueryGradedResult(client, code);
                result.AddRange(ParseGradeText(gradedText));
            }
            return result;
        }

        /// <summary>
        /// 以单个虚拟码为 key，POST 本地服务并返回 data.gradedResult 文本
        /// </summary>
        private string QueryGradedResult(HttpClient client, string code)
        {
            try
            {
                var url = $"http://localhost:5000/api/result-output/result-output-get-cache-item?isDebug={(IsDebug ? "true" : "false")}&key={Uri.EscapeDataString(code)}";

                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                using var response = client.Send(request); // 同步调用，保持节点 Run 流程
                if (!response.IsSuccessStatusCode)
                {
                    LogHelper.Warning($"获取分档结果失败: HTTP {(int)response.StatusCode}, key={code}");
                    return string.Empty;
                }

                var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if (string.IsNullOrWhiteSpace(json))
                    return string.Empty;

                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var data) &&
                    data.TryGetProperty("gradedResult", out var graded) &&
                    graded.ValueKind == JsonValueKind.String)
                {
                    return graded.GetString() ?? string.Empty;
                }

                return string.Empty;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"获取分档结果失败: key={code}, {ex.Message}");
                return string.Empty;
            }
        }

        /// <summary>
        /// 提取文本中的首个/多个数值的正则（容忍前/后标签，如"分档结果：0"取 0）
        /// </summary>
        private static readonly System.Text.RegularExpressions.Regex GradeNumberRegex =
            new(@"[-+]?(?:\d+(?:\.\d+)?)(?:[eE][-+]?\d+)?", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>
        /// 将分档结果文本解析为数值列表（分隔符支持 、 , 空格/制表符）。
        /// 每个分段内提取数值，容忍与数值相连的前/后标签（如"分档结果：0、1"→[0,1]）。
        /// </summary>
        private static List<double> ParseGradeText(string gradedText)
        {
            if (string.IsNullOrWhiteSpace(gradedText))
                return new List<double>();

            var segs = gradedText.Split(new[] { '、', ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var values = new List<double>(segs.Length);
            foreach (var seg in segs)
            {
                var match = GradeNumberRegex.Match(seg);
                while (match.Success)
                {
                    if (double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                        values.Add(v);
                    match = match.NextMatch();
                }
            }
            return values;
        }

        /// <summary>
        /// 写入分档请求运行日志（文件名：{分档请求} 运行日志 {HH}时.txt）。
        /// 传入一个时间列表：第 0 项为收到标志位（-----Start 时间戳），后续各项为各阶段结束时刻；
        /// 函数内用相邻时间刻计算耗时并拼接阶段行。
        /// 内容：-----Start / 各阶段耗时行 / 虚拟码 / 分档值 / -----End；行首带时间戳、行间空行分隔。
        /// </summary>
        private void SubmitRunLog(string stationName, string virtualCodeText, List<double> binValues, IList<DateTime> times)
        {
            // 阶段显示名，顺序与 times[1..] 一一对应
            string[] phaseNames = { "读取虚拟码", "获取分档结果", "写入分档值" };

            var dataTime = DateTime.Now;
            var endTime = DateTime.Now;

            string binText = binValues == null || binValues.Count == 0
                ? "（无）"
                : string.Join("、", binValues.Select(v => v.ToString("0")));

            DateTime startTime = (times != null && times.Count > 0) ? times[0] : DateTime.Now;
            var entries = new List<LogEntry>
            {
                new LogEntry { TimeValue = startTime, Content = "\r\n-----Start" }
            };

            // 各阶段耗时 = times[i] - times[i-1]，时间戳 = times[i]
            if (times != null)
            {
                for (int i = 1; i < times.Count && (i - 1) < phaseNames.Length; i++)
                {
                    string content = $"{phaseNames[i - 1]}（耗时：{(times[i] - times[i - 1]).TotalMilliseconds:F0}ms）";
                    entries.Add(new LogEntry { TimeValue = times[i], Content = content });
                }
            }

            entries.Add(new LogEntry { TimeValue = dataTime, Content = $"虚拟码：{virtualCodeText}" });
            entries.Add(new LogEntry { TimeValue = dataTime, Content = $"分档值：{binText}" });
            entries.Add(new LogEntry { TimeValue = endTime, Content = "-----End" });

            var logRequest = new LogWriteRequest
            {
                StationName = stationName,
                LogType = LogTypeNames.BinRequestLog,
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                Entries = entries
            };
            LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
        }
    }
}
using Samsun.SGamma.Common;
using Samsun.SGamma.Correspondence;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.BackgroundThread.Models;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 分档校验节点执行逻辑（运控写虚拟码/排料结果并置标志位读取数值 → 软件比对分档结果并回写标志位）。
    /// 1) 轮询标志位地址，值等于"读取数值"表示有校验请求，否则按循环间隔延时重读；
    /// 2) 有请求后在超时窗口内读取 n 个虚拟码与 n 个排料结果，并以虚拟码为 key 获取分档结果（读取失败也在窗口内重试）；
    /// 3) 规定时间内访问正常时逐产品比对排料结果与分档结果：全部相等回写"写入数值（OK）"，存在不一致回写"写入数值（NG）"；
    ///    规定时间内访问异常回写"写入数值（异常）"；
    ///    标志位的后续重置与停机报警由运控处理，软件不参与。
    /// </summary>
    internal class SendBinCheckNodeStatement : BaseStatement
    {
        /// <summary>分档值比较容差（排料结果与分档结果均为整数分档号，仅用于规避浮点解析误差）</summary>
        private const double COMPARE_EPSILON = 1e-6;

        private const int DEFAULT_FLAG_INTERVAL_MS = 100;
        private const int DEFAULT_RESOLVE_TIMEOUT_MS = 5000;
        private const int HTTP_TIMEOUT_SECONDS = 1;

        /// <summary>单次分档结果查询的 HTTP 超时上限（毫秒），实际取该值与剩余窗口的较小值</summary>
        private const int HTTP_TIMEOUT_MS = HTTP_TIMEOUT_SECONDS * 1000;

        private SendBinCheckNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;

        public SendBinCheckNodeStatement(SendBinCheckNode elementNode) : base(elementNode)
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
                LogHelper.Warning($"分档校验节点解析上下文失败: {ex.Message}");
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
                    SetResultNG("未配置节点参数".ToLanguage());
                    return FailWithOutputs();
                }

                // 1. 校验工位名
                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    SetResultNG("无法获取工位名称".ToLanguage());
                    return FailWithOutputs();
                }

                // 2. 获取设备名（未配置时回退到设备列表第一个）
                string deviceName = StationDeviceHelper.GetEffectiveDeviceName(stationName);
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    SetResultNG($"工位[{stationName}]未配置设备且设备列表为空".ToLanguage());
                    return FailWithOutputs();
                }

                // 3. 标志位/虚拟码/排料结果地址为必填项，缺失属于配置错误，直接判节点失败
                if (string.IsNullOrWhiteSpace(inputs.FlagAddress))
                {
                    SetResultNG("未配置标志位地址".ToLanguage());
                    return FailWithOutputs();
                }

                if (string.IsNullOrWhiteSpace(inputs.VirtualCodeAddress))
                {
                    SetResultNG("未配置虚拟码地址".ToLanguage());
                    return FailWithOutputs();
                }

                if (string.IsNullOrWhiteSpace(inputs.DischargeAddress))
                {
                    SetResultNG("未配置排料结果地址".ToLanguage());
                    return FailWithOutputs();
                }

                // 4. 标志位：判定是否有分档校验请求（值 == 1 有效），否则按间隔延时重读
                if (!WaitForCheckRequest(deviceName, out double flagValue))
                {
                    SetResultNG("等待分档校验请求被取消".ToLanguage());
                    return FailWithOutputs();
                }

                // 记录收到标志位信号的时刻，供运行日志 -----Start 使用
                var flagReceiveTime = DateTime.Now;

                int productCount = inputs.VirtualCodeCount;
                if (productCount < 1)
                    productCount = 1;

                // 5-6. 在超时窗口内轮询：读取虚拟码 → 读取排料结果 → 以虚拟码为 key 读取分档结果；
                //      任一数据未读全均在本窗口内重试，超时或取消时返回已获取的部分结果
                int resolveTimeoutMs = inputs.BinResolveTimeoutMs > 0 ? inputs.BinResolveTimeoutMs : DEFAULT_RESOLVE_TIMEOUT_MS;
                var checkData = WaitForCheckData(deviceName, inputs, productCount, resolveTimeoutMs);

                // 用户停止流程：不向 PLC 回写标志位，避免误判校验不通过触发运控停机报警
                if (Cancellation.IsCancellationRequested)
                {
                    SetResultNG("分档校验被取消".ToLanguage());
                    return FailWithOutputs();
                }

                string virtualCodeText = string.Join("、", checkData.VirtualCodes);
                string dischargeText = FormatValues(checkData.DischargeValues);
                string binText = FormatValues(checkData.BinValues);

                // 访问异常时定位失败明细：第几个虚拟码读取失败 / 哪个虚拟码的排料结果或分档结果未取到
                string failureDetail = checkData.AccessOk
                    ? string.Empty
                    : BuildFailureDetail(checkData.VirtualCodes, checkData.DischargeValues, checkData.BinValues, productCount);
                string failureSuffix = string.IsNullOrWhiteSpace(failureDetail) ? string.Empty : $", 失败项={failureDetail}";
                string messageSuffix = string.IsNullOrWhiteSpace(failureDetail) ? string.Empty : $"失败项：{failureDetail}";

                // 7. 校验：访问异常回写异常值；访问正常则按下标逐产品比对排料结果与分档结果
                string message;
                bool checkPassed = false;
                int flagResult;
                if (!checkData.AccessOk)
                {
                    message = "错误：规定时间内访问异常！".ToLanguage() + messageSuffix;
                    flagResult = inputs.FlagAbnormalValue;
                }
                else
                {
                    int mismatchIndex = FindMismatchIndex(checkData.DischargeValues, checkData.BinValues, productCount);
                    checkPassed = mismatchIndex < 0;
                    flagResult = checkPassed ? inputs.FlagOkValue : inputs.FlagNgValue;
                    message = checkPassed
                        ? "成功！".ToLanguage()
                        : $"错误：第{mismatchIndex + 1}个产品的排料结果[{FormatValue(checkData.DischargeValues[mismatchIndex].Value)}]与分档结果[{FormatValue(checkData.BinValues[mismatchIndex].Value)}]不一致！".ToLanguage();
                }

                // 8. 回写标志位结果：OK=排料与分档一致，NG=不一致，异常=获取分档超时；后续由运控重置标志位并停机报警
                WriteFlag(deviceName, inputs.FlagAddress, flagResult, stationName);
                var writeEnd = DateTime.Now;

                if (!checkData.AccessOk)
                {
                    LogHelper.Warning($"分档校验访问异常: 工位={stationName}{failureSuffix}, 虚拟码=[{virtualCodeText}], 排料结果=[{dischargeText}], 分档结果=[{binText}], 标志位={flagResult}");
                }
                else if (!checkPassed)
                {
                    LogHelper.Warning($"分档校验不通过: 工位={stationName}, 虚拟码=[{virtualCodeText}], 排料结果=[{dischargeText}], 分档结果=[{binText}], 标志位={flagResult}");
                }

                LogHelper.Debug($"分档校验处理完成: 工位={stationName}, 标志位值={flagValue}, 虚拟码=[{virtualCodeText}], 虚拟码数量={checkData.VirtualCodes.Count(c => !string.IsNullOrWhiteSpace(c))}/{productCount}, 排料结果数量={checkData.DischargeValues.Count(v => v.HasValue)}/{productCount}, 分档结果数量={checkData.BinValues.Count(v => v.HasValue)}/{productCount}, 校验超时={resolveTimeoutMs}ms, 校验结果={(checkPassed ? "通过" : "不通过")}, 标志位={flagResult}");

                // 9. 写入分档校验运行日志（时间列表首元素为收到标志位时刻，其余为各阶段结束时刻，耗时由相邻时间刻在函数内计算）
                var logTimes = new List<DateTime> { flagReceiveTime, checkData.VirtualCodeEnd, checkData.DischargeEnd, checkData.ResolveEnd, writeEnd };
                SubmitRunLog(stationName, virtualCodeText, dischargeText, binText, message, logTimes);

                // 10. 输出：执行状态由 SetResultOK/NG 写入索引0；校验结果=索引1、消息=索引2、虚拟码=索引3、排料结果=索引4、分档结果=索引5
                Assign(1, new SwBooleanVariableValue(checkPassed));
                Assign(2, new SwTextVariableValue(message));
                Assign(3, new SwTextVariableValue(virtualCodeText));
                Assign(4, new SwTextVariableValue(dischargeText));
                Assign(5, new SwTextVariableValue(binText));
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error($"分档校验节点执行异常", ex);
                SetResultNG($"执行异常: {ex.Message}");
                return FailWithOutputs();
            }
        }

        /// <summary>
        /// 轮询标志位地址：值等于"读取数值"表示有分档校验请求；读取失败或值不匹配时按循环间隔延时后重读，直到有请求或取消。
        /// 此处只读取不清除，校验处理完成后回写 OK/NG/异常数值，标志位重置由运控处理。
        /// </summary>
        private bool WaitForCheckRequest(string deviceName, out double flagValue)
        {
            flagValue = 0;
            var inputs = AlgElementNode.Inputs;
            string address = inputs?.FlagAddress;
            if (string.IsNullOrWhiteSpace(address))
                return false;

            int readValue = inputs?.FlagReadValue ?? 1;
            int waitMs = (inputs?.FlagIntervalMs ?? 0) > 0 ? inputs.FlagIntervalMs : DEFAULT_FLAG_INTERVAL_MS;

            while (!Cancellation.IsCancellationRequested)
            {
                if (DeviceDriverHelper.TryReadRegister(deviceName, address, "ushort", out double value) && value == readValue)
                {
                    flagValue = value;
                    LogHelper.Debug($"分档校验请求有效: 设备={deviceName}, 地址={address}, 值={value}");
                    return true;
                }

                // 未读到有效请求，等待间隔后重读
                Cancellation.Token.WaitHandle.WaitOne(waitMs);
            }

            return false;
        }

        /// <summary>
        /// 在超时窗口内轮询虚拟码、排料结果与分档结果：三类数据均按下标定长返回（缺失位占位），保证与产品一一对应；
        /// 全部读全立即返回，超时或取消时返回已获取的部分结果。读取失败不单独判失败，统一由超时兜底。
        /// </summary>
        private (List<string> VirtualCodes, List<double?> DischargeValues, List<double?> BinValues, bool AccessOk,
                 DateTime VirtualCodeEnd, DateTime DischargeEnd, DateTime ResolveEnd)
            WaitForCheckData(string deviceName, WinSendBinCheckNodeVM inputs, int productCount, int timeoutMs)
        {
            var virtualCodes = new List<string>();
            var dischargeValues = new List<double?>();
            var binValues = new List<double?>();
            var virtualCodeEnd = DateTime.Now;
            var dischargeEnd = DateTime.Now;
            int validCodeCount = 0;

            int pollMs = inputs.FlagIntervalMs > 0 ? inputs.FlagIntervalMs : DEFAULT_FLAG_INTERVAL_MS;
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            // 轮询期间复用同一个 HttpClient，避免高频创建导致端口耗尽
            using var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(HTTP_TIMEOUT_MS) };

            while (true)
            {
                // 虚拟码定长返回（缺失位为空串占位），读取失败时整组为空串，保证下标与产品一一对应
                var currentCodes = ReadVirtualCodes(deviceName, inputs, productCount);
                int currentValidCount = currentCodes.Count(c => !string.IsNullOrWhiteSpace(c));
                if (currentValidCount > validCodeCount)
                {
                    virtualCodes = currentCodes;
                    validCodeCount = currentValidCount;
                    virtualCodeEnd = DateTime.Now;
                }

                int remainMs = timeoutMs - (int)stopwatch.ElapsedMilliseconds;
                if (validCodeCount > 0)
                {
                    // 排料结果由运控在置标志位前写入，未读到的位置为 null，在窗口内重试
                    var currentDischarge = ReadDischargeValues(deviceName, inputs, productCount);
                    if (currentDischarge.Count(v => v.HasValue) > dischargeValues.Count(v => v.HasValue))
                    {
                        dischargeValues = currentDischarge;
                        dischargeEnd = DateTime.Now;
                    }

                    if (remainMs > 0)
                    {
                        // 单次查询超时不超过剩余窗口，避免多产品逐个请求把实际等待拉长到超过配置超时
                        var currentBins = ResolveBinValues(client, virtualCodes, remainMs);
                        if (currentBins.Count(v => v.HasValue) > binValues.Count(v => v.HasValue))
                            binValues = currentBins;
                    }
                }

                if (validCodeCount >= productCount
                    && dischargeValues.Count(v => v.HasValue) >= productCount
                    && binValues.Count(v => v.HasValue) >= productCount)
                    break;

                remainMs = timeoutMs - (int)stopwatch.ElapsedMilliseconds;
                if (remainMs <= 0 || Cancellation.IsCancellationRequested)
                    break;

                Cancellation.Token.WaitHandle.WaitOne(Math.Min(pollMs, remainMs));
            }

            // 未读到的数据：对应阶段结束时间统一取轮询结束时刻
            var finishTime = DateTime.Now;
            if (virtualCodes.Count == 0)
                virtualCodeEnd = finishTime;
            if (dischargeValues.Count == 0)
                dischargeEnd = finishTime;

            bool accessOk = validCodeCount >= productCount
                && dischargeValues.Count(v => v.HasValue) >= productCount
                && binValues.Count(v => v.HasValue) >= productCount;

            return (virtualCodes, dischargeValues, binValues, accessOk, virtualCodeEnd, dischargeEnd, finishTime);
        }

        /// <summary>
        /// 回写标志位结果：2=校验通过，3=校验不通过或访问异常。重置动作由运控执行；写入失败仅告警，不阻断流程。
        /// </summary>
        private void WriteFlag(string deviceName, string address, int flag, string stationName)
        {
            if (string.IsNullOrWhiteSpace(address))
                return;

            if (DeviceDriverHelper.WriteRegister(deviceName, address, flag, "ushort"))
            {
                LogHelper.Debug($"标志位回写为{flag}: 工位={stationName}, 设备={deviceName}, 地址={address}");
                return;
            }

            LogHelper.Warning($"回写标志位失败: 工位={stationName}, 设备={deviceName}, 地址={address}, 目标值={flag}");
        }

        /// <summary>
        /// 按下标逐产品比对排料结果与分档结果，返回首个不一致产品的下标；全部一致返回 -1
        /// </summary>
        private static int FindMismatchIndex(IList<double?> dischargeValues, IList<double?> binValues, int productCount)
        {
            for (int i = 0; i < productCount; i++)
            {
                if (i >= dischargeValues.Count || i >= binValues.Count)
                    return i;

                if (!dischargeValues[i].HasValue || !binValues[i].HasValue)
                    return i;

                if (Math.Abs(dischargeValues[i].Value - binValues[i].Value) > COMPARE_EPSILON)
                    return i;
            }

            return -1;
        }

        /// <summary>
        /// 按指定类型从排料结果首地址连续读取 n 个产品的排料结果数值；
        /// 定长返回（缺失位为 null），保证下标与产品一一对应
        /// </summary>
        private static List<double?> ReadDischargeValues(string deviceName, WinSendBinCheckNodeVM inputs, int count)
        {
            var result = new List<double?>(count);
            if (string.IsNullOrWhiteSpace(inputs.DischargeAddress) || count < 1)
                return result;

            var values = DeviceDriverHelper.ReadRegister(new DeviceReadItem
            {
                DeviceDriveName = deviceName,
                Address = inputs.DischargeAddress,
                DataType = "ushort",
                DataLen = count
            });

            for (int i = 0; i < count; i++)
            {
                if (i >= values.Length || values[i] == null)
                {
                    result.Add(null);
                    continue;
                }

                var v = values[i];
                if (v is SwNumberVariableValue num)
                {
                    result.Add(num.Result);
                    continue;
                }

                result.Add(double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                    ? parsed
                    : (double?)null);
            }

            return result;
        }

        /// <summary>
        /// 按指定类型从虚拟码首地址连续读取 n 个产品的虚拟码，返回虚拟码列表。
        /// 数字类型单次连续读（首地址+数据长度+数据类型）；字符串类型按"字符长度"逐产品读定长文本。
        /// </summary>
        /// <summary>
        /// 按指定类型和地址间隔读取 n 个产品的虚拟码，返回虚拟码列表。
        /// 地址间隔 0 表示不启用间隔，按类型宽度连续读取（无符号/有符号整型 2 个地址，短整型 1 个地址）；
        /// 间隔 &gt; 0 时实际步长 = max(配置间隔, 类型占用地址数)。
        /// 数字类型统一走 IDeviceDriverManager.ReadNumbers 批量读取，失败自动降级为逐地址读取；
        /// 字符串类型按定长逐产品读，地址步长优先取配置间隔。
        /// </summary>
        private List<string> ReadVirtualCodes(string deviceName, WinSendBinCheckNodeVM inputs, int count)
        {
            if (string.IsNullOrWhiteSpace(inputs.VirtualCodeAddress) || count < 1)
                return new List<string>();

            // 地址间隔：0 表示不启用间隔（连续读取）；>0 为设备为每个虚拟码预留的寄存器数
            int addressInterval = inputs.VirtualCodeAddressInterval > 0 ? inputs.VirtualCodeAddressInterval : 0;

            bool isText = string.Equals(inputs.VirtualCodeType, "string", System.StringComparison.OrdinalIgnoreCase);
            if (isText)
                return ReadTextVirtualCodes(deviceName, inputs, count, addressInterval);

            // 类型占用地址数：整型占2个地址，短整型占1个地址
            int typeWidth = GetTypeRegisterWidth(inputs.VirtualCodeType);

            // 配置间隔小于类型占用地址数时，按类型宽度递增，避免虚拟码地址重叠
            int stride = Math.Max(addressInterval, typeWidth);
            if (addressInterval > 0 && addressInterval < typeWidth)
            {
                LogHelper.Debug($"虚拟码地址间隔小于类型占用地址数，已按类型宽度提升: 设备={deviceName}, 类型={inputs.VirtualCodeType}, 配置间隔={addressInterval}, 实际步长={stride}");
            }

            // 按实际步长生成地址列表，连续读取统一走 ReadNumbers 批量请求
            var addresses = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                addresses.Add(OffsetAddress(inputs.VirtualCodeAddress, i * stride));
            }

            var numbers = DeviceDriverHelper.ReadNumbers(deviceName, addresses, inputs.VirtualCodeType);

            // 定长返回，读取失败/空值保留空串占位，保证下标与产品一一对应
            var texts = new List<string>(count);
            if (numbers != null)
            {
                for (int i = 0; i < count; i++)
                {
                    texts.Add(i < numbers.Count && numbers[i] != null ? TrimNumberText(numbers[i].Result) : string.Empty);
                }

                return texts;
            }

            // 连续读取不可用时降级为逐地址读取，避免影响生产流程
            LogHelper.Warning($"连续读取不可用，降级为逐地址读取: 设备={deviceName}, 地址数={count}, 类型={inputs.VirtualCodeType}");
            for (int i = 0; i < count; i++)
            {
                var values = DeviceDriverHelper.ReadRegister(new DeviceReadItem
                {
                    DeviceDriveName = deviceName,
                    Address = OffsetAddress(inputs.VirtualCodeAddress, i * stride),
                    DataType = inputs.VirtualCodeType,
                    DataLen = 1
                });

                string text = string.Empty;
                if (values != null && values.Length > 0 && values[0] != null)
                {
                    var v = values[0];
                    text = v is SwNumberVariableValue num ? TrimNumberText(num.Result) : (v.ToString() ?? string.Empty);
                }
                // 定长返回，读取失败位保留空串占位，保证下标与产品一一对应
                texts.Add(text);
            }

            return texts;
        }

        /// <summary>
        /// 获取虚拟码类型占用的寄存器（地址）数：无符号/有符号整型 2 个地址，短整型 1 个地址。
        /// </summary>
        private static int GetTypeRegisterWidth(string dataType)
        {
            return dataType switch
            {
                "uint" or "int" => 2,
                _ => 1
            };
        }

        /// <summary>
        /// 字符串类型：每个产品为定长字符串（length 为字符个数）。
        /// 地址步长 = 间隔=0 时取 ceil(length/2)；间隔&gt;0 时取 max(间隔, ceil(length/2))，避免字符串地址重叠。
        /// </summary>
        private List<string> ReadTextVirtualCodes(string deviceName, WinSendBinCheckNodeVM inputs, int count, int addressInterval)
        {
            int length = inputs.VirtualCodeLength > 0 ? inputs.VirtualCodeLength : 4;
            int regsPerString = (int)Math.Ceiling(length / 2.0); // 一个寄存器 2 个字符
            int step = addressInterval > 0 ? Math.Max(addressInterval, regsPerString) : regsPerString;
            var texts = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                var values = DeviceDriverHelper.ReadRegister(new DeviceReadItem
                {
                    DeviceDriveName = deviceName,
                    Address = OffsetAddress(inputs.VirtualCodeAddress, i * step),
                    DataType = "string",
                    DataLen = length
                });

                string text = values.Length > 0 ? values[0]?.ToString() ?? string.Empty : string.Empty;
                // 定长返回，读取失败位保留空串占位，保证下标与产品一一对应
                texts.Add(text);
            }
            return texts;
        }

        /// <summary>
        /// 将读取到的数字值规范化为文本（去除多余尾零）
        /// </summary>
        private static string TrimNumberText(double value)
        {
            return value.ToString("0.############", CultureInfo.InvariantCulture);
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

        /// <summary>失败时统一输出失败状态(SetResultNG 写入索引0)、校验不通过(索引1)与空文本，并返回 Error</summary>
        private ExecutionResult FailWithOutputs()
        {
            Assign(1, new SwBooleanVariableValue(false));
            Assign(2, new SwTextVariableValue(string.Empty));
            Assign(3, new SwTextVariableValue(string.Empty));
            Assign(4, new SwTextVariableValue(string.Empty));
            Assign(5, new SwTextVariableValue(string.Empty));
            return ExecutionResult.Error;
        }

        /// <summary>
        /// 数值列表格式化为"、"分隔的整型文本（缺失位显示为 无，无数据返回"（无）"）
        /// </summary>
        private static string FormatValues(IList<double?> values)
        {
            return values == null || values.Count == 0
                ? "（无）"
                : string.Join("、", values.Select(v => v.HasValue ? FormatValue(v.Value) : "无"));
        }

        /// <summary>单个数值格式化为整型文本</summary>
        private static string FormatValue(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 按下标逐个虚拟码查询分档结果，返回与虚拟码一一对应的分档值列表：
        /// 每个虚拟码只取分档结果文本中的首个数值（文本含多个数值时告警并忽略多余值），查不到的位置为 null。
        /// remainingMs 为当前超时窗口的剩余时间：剩余不足时不再发起请求，未查询位按未取到处理。
        /// isDebug 取父类属性（透传到服务 isDebug 参数）。
        /// </summary>
        private List<double?> ResolveBinValues(HttpClient client, IList<string> virtualCodes, int remainingMs)
        {
            var result = new List<double?>(virtualCodes?.Count ?? 0);
            if (virtualCodes == null || virtualCodes.Count == 0)
                return result;

            var queryWatch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var code in virtualCodes)
            {
                if (string.IsNullOrWhiteSpace(code))
                {
                    result.Add(null);
                    continue;
                }

                // 剩余窗口耗尽后不再发起请求，保持与虚拟码下标对齐
                int leftMs = remainingMs - (int)queryWatch.ElapsedMilliseconds;
                if (leftMs <= 0)
                {
                    result.Add(null);
                    continue;
                }

                var values = ParseGradeText(QueryGradedResult(client, code, leftMs));
                if (values.Count > 1)
                    LogHelper.Warning($"虚拟码[{code}]的分档结果包含多个数值[{string.Join("、", values)}]，按首个数值与虚拟码对齐");

                result.Add(values.Count > 0 ? values[0] : (double?)null);
            }
            return result;
        }

        /// <summary>
        /// 以单个虚拟码为 key，POST 本地服务并返回 data.gradedResult 文本。
        /// 单次请求超时取"剩余窗口"与 HTTP 超时上限的较小值，避免请求整体超出节点配置的超时时间。
        /// </summary>
        private string QueryGradedResult(HttpClient client, string code, int remainingMs)
        {
            int requestTimeoutMs = Math.Max(1, Math.Min(remainingMs, HTTP_TIMEOUT_MS));
            try
            {
                var url = $"http://localhost:5000/api/result-output/result-output-get-cache-item?isDebug={(IsDebug ? "true" : "false")}&key={Uri.EscapeDataString(code)}";

                using var request = new HttpRequestMessage(HttpMethod.Post, url);
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(Cancellation.Token);
                timeoutCts.CancelAfter(requestTimeoutMs);
                using var response = client.Send(request, timeoutCts.Token); // 同步调用，保持节点 Run 流程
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
            catch (OperationCanceledException)
            {
                // 用户停止流程时不记录超时告警，避免与手动停止混淆
                if (!Cancellation.IsCancellationRequested)
                    LogHelper.Warning($"获取分档结果超时: key={code}, 超时={requestTimeoutMs}毫秒");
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
        /// 生成失败明细：按产品下标定位"虚拟码读取失败"的位置，以及具体虚拟码的"排料结果读取失败"/"分档结果获取失败"。
        /// virtualCodes 与 dischargeValues/binValues 按下标一一对应：虚拟码为空视为该位置虚拟码读取失败；
        /// 虚拟码存在但排料结果或分档值为空时，分别归入对应虚拟码的失败项；无失败时返回空串。
        /// </summary>
        private static string BuildFailureDetail(IList<string> virtualCodes, IList<double?> dischargeValues, IList<double?> binValues, int productCount)
        {
            var readFailPositions = new List<int>();
            var dischargeFailCodes = new List<string>();
            var binFailCodes = new List<string>();

            for (int i = 0; i < productCount; i++)
            {
                string code = virtualCodes != null && i < virtualCodes.Count ? virtualCodes[i] : string.Empty;
                if (string.IsNullOrWhiteSpace(code))
                {
                    readFailPositions.Add(i + 1);
                    continue;
                }

                bool hasDischarge = dischargeValues != null && i < dischargeValues.Count && dischargeValues[i].HasValue;
                if (!hasDischarge)
                    dischargeFailCodes.Add(code);

                bool hasBin = binValues != null && i < binValues.Count && binValues[i].HasValue;
                if (!hasBin)
                    binFailCodes.Add(code);
            }

            var parts = new List<string>();
            if (readFailPositions.Count > 0)
                parts.Add($"第{string.Join("、", readFailPositions)}个虚拟码读取失败");
            if (dischargeFailCodes.Count > 0)
                parts.Add($"虚拟码[{string.Join("、", dischargeFailCodes)}]排料结果读取失败");
            if (binFailCodes.Count > 0)
                parts.Add($"虚拟码[{string.Join("、", binFailCodes)}]分档结果获取失败");

            return string.Join("；", parts);
        }

        /// <summary>
        /// 写入分档校验运行日志（文件名：{分档校验} 运行日志 {HH}时.txt）。
        /// 传入一个时间列表：第 0 项为收到标志位（-----Start 时间戳），后续各项为各阶段结束时刻；
        /// 函数内用相邻时间刻计算耗时并拼接阶段行。
        /// 内容：-----Start / 各阶段耗时行 / 虚拟码 / 排料结果 / 分档结果 / 校验结果（含失败项描述） / -----End；行首带时间戳、行间空行分隔。
        /// </summary>
        private void SubmitRunLog(string stationName, string virtualCodeText, string dischargeText, string binText, string checkMessage, IList<DateTime> times)
        {
            // 阶段显示名，顺序与 times[1..] 一一对应
            string[] phaseNames = { "读取虚拟码", "读取排料结果", "获取分档结果", "回写标志位" };

            var dataTime = DateTime.Now;
            var endTime = DateTime.Now;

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
            entries.Add(new LogEntry { TimeValue = dataTime, Content = $"排料结果：{dischargeText}" });
            entries.Add(new LogEntry { TimeValue = dataTime, Content = $"分档结果：{binText}" });
            entries.Add(new LogEntry { TimeValue = dataTime, Content = $"校验结果：{checkMessage}" });
            entries.Add(new LogEntry { TimeValue = endTime, Content = "-----End" });

            var logRequest = new LogWriteRequest
            {
                StationName = stationName,
                LogType = LogTypeNames.BinCheckLog,
                OutputRootDirectory = LogElementNodeHelper.LogRootDirectory,
                Entries = entries
            };
            LogWriteManager.Instance.EnqueueTextLogWrite(logRequest);
        }
    }
}

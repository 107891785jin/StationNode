using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.Language;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Samsun.SGamma.Correspondence;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.Signals.SendBin
{
    /// <summary>
    /// 发送分档信号节点执行逻辑。
    /// 调用获取分档结果算法，自动识别对应工位的分档信号地址，
    /// 按顺序发送分档结果到 PLC 寄存器（ushort 类型），最后输出文本类型的分档结果。
    /// </summary>
    internal class SendBinSignalNodeStatement : BaseStatement
    {
        private SendBinSignalNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IVariableScope _variableScope;

        /// <summary>缓存的工位名</summary>
        private string _cachedStationName;

        /// <summary>分档信号地址序号提取正则（匹配 ]分档信号地址N 结尾）</summary>
        private static readonly Regex BinAddressIndexRegex = new Regex(@"\]分档信号地址(\d+)$", RegexOptions.Compiled);

        public SendBinSignalNodeStatement(SendBinSignalNode elementNode) : base(elementNode)
        {
            AlgElementNode = elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _variableScope = SdkServices.VariableScope;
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

                //同步节点名称
                string nodeName = "分档信号发送".ToLanguage();
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"发送分档信号节点解析上下文失败: {ex.Message}");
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
                // 1. 校验工位名
                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    return FailWithOutputs("无法获取工位名称".ToLanguage());
                }

                // 2. 获取分档结果数值列表
                List<double> binValues = LogElementNodeHelper.GetRecentBinValues(this.ElementNode);
                if (binValues == null || binValues.Count == 0)
                {
                    return FailWithOutputs("未获取到分档结果".ToLanguage());
                }

                // 3. 查找 [工位名]分档信号地址 变量并按数字后缀排序
                var addrVars = VariableHelper.FindGlobalVariables(stationName, "分档信号地址");
                if (addrVars == null || addrVars.Length == 0)
                {
                    return FailWithOutputs($"未找到工位[{stationName}]的分档信号地址变量".ToLanguage());
                }

                var sortedVars = addrVars
                    .Select(v => new { Var = v, Num = ExtractBinIndex(v.Name) })
                    .OrderBy(x => x.Num)
                    .Select(x => x.Var)
                    .ToList();

                // 4. 从工位设备配置读取设备名（未配置时回退到设备列表第一个）
                string deviceName = StationDeviceHelper.GetEffectiveDeviceName(stationName);
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    return FailWithOutputs($"工位[{stationName}]未配置设备且设备列表为空".ToLanguage());
                }

                // 5. 按顺序将分档结果写入对应的分档信号地址
                var addrVar = sortedVars[0];

                // 读取地址变量的值
                var value = _variableScope.WaitVariable(Cancellation, addrVar, 0);
                string address = value?.ToString() ?? string.Empty;

                var writeItem = new DeviceWriteItem
                {
                    DeviceDriveName = deviceName,
                    Address = address,
                    DataType = "ushort",
                    DataLen = binValues.Count
                };

                var writeValues = binValues
                     .Select(binValue => (IVariableValue)new SwNumberVariableValue(binValue))
                     .ToList()
                     .ToArray();


                if (!DeviceDriverHelper.WriteRegister(writeItem, writeValues))
                {
                    LogHelper.Warning($"写入分档信号失败: 工位={stationName}, 设备={deviceName}, 地址={address}, 值={binValues}");
                    return FailWithOutputs($"写入分档信号失败:  地址={address}，值={binValues}".ToLanguage());
                }

                // 7. 拼接分档结果文本
                string resultText = string.Join("、", binValues.Select(v => v.ToString("F0")));

                // 8. 输出：返回信息=索引1(成功"成功！")、分档结果=索引2
                Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
                Assign(2, new SwTextVariableValue($"（分档结果：{resultText}）"));

                LogHelper.Debug($"发送分档信号: 工位={stationName}, 设备={deviceName}, 分档结果={resultText}, 写入数量={writeValues.Length}");
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("发送分档信号节点执行异常", ex);
                return FailWithOutputs($"执行异常: {ex.Message}".ToLanguage());
            }
        }

        /// <summary>失败时统一设置 NG 状态并输出：返回信息=索引1(错误：原因！)、分档结果=索引2，返回 Error</summary>
        private ExecutionResult FailWithOutputs(string reason)
        {
            SetResultNG(reason);
            Assign(1, new SwTextVariableValue($"错误：{reason}！"));
            Assign(2, new SwTextVariableValue(string.Empty));
            return ExecutionResult.Error;
        }

        /// <summary>
        /// 从变量名中提取分档信号地址的数字序号（]分档信号地址N）
        /// </summary>
        private static int ExtractBinIndex(string name)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(name))
                    return 0;

                var match = BinAddressIndexRegex.Match(name);
                if (match.Success && int.TryParse(match.Groups[1].Value, out int num))
                    return num;
            }
            catch
            {
            }
            return 0;
        }
    }
}

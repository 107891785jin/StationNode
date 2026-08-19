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

namespace Samsun.SGamma.StationNode.Core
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
            _workflowDesigner = ContainerBuilderHelper.Resolve<IWorkflowDesigner>();
            _variableScope = ContainerBuilderHelper.Resolve<IVariableScope>();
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
                    SetResultNG("无法获取工位名称");
                    Assign(1, new SwTextVariableValue(string.Empty));
                    return ExecutionResult.Error;
                }

                // 2. 获取分档结果数值列表
                List<double> binValues = LogElementNodeHelper.GetRecentBinValues(this.ElementNode);
                if (binValues == null || binValues.Count == 0)
                {
                    SetResultNG("未获取到分档结果");
                    Assign(1, new SwTextVariableValue(string.Empty));
                    return ExecutionResult.Error;
                }

                // 3. 查找 [工位名]分档信号地址 变量并按数字后缀排序
                var addrVars = VariableHelper.FindGlobalVariables(stationName, "分档信号地址");
                if (addrVars == null || addrVars.Length == 0)
                {
                    SetResultNG($"未找到工位[{stationName}]的分档信号地址变量");
                    Assign(1, new SwTextVariableValue(string.Empty));
                    return ExecutionResult.Error;
                }

                var sortedVars = addrVars
                    .Select(v => new { Var = v, Num = ExtractBinIndex(v.Name) })
                    .OrderBy(x => x.Num)
                    .Select(x => x.Var)
                    .ToList();

                // 4. 从 Inputs 读取设备名
                string deviceName = AlgElementNode.Inputs?.DeviceName;
                if (string.IsNullOrWhiteSpace(deviceName))
                {
                    SetResultNG("未配置设备名称");
                    Assign(1, new SwTextVariableValue(string.Empty));
                    return ExecutionResult.Error;
                }

                // 5. 同步节点名称
                string nodeName = "发送分档信号".ToLanguage();
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;

                // 6. 按顺序将分档结果写入对应的分档信号地址
                int writeCount = Math.Min(binValues.Count, sortedVars.Count);
                bool allOk = true;
                for (int i = 0; i < writeCount; i++)
                {
                    var addrVar = sortedVars[i];

                    // 读取每个地址变量的值（文本类型，适配 DM1000 等格式）
                    var value = _variableScope.WaitVariable(Cancellation, addrVar, 0);
                    string address = value?.ToString() ?? string.Empty;

                    if (string.IsNullOrWhiteSpace(address))
                    {
                        allOk = false;
                        LogHelper.Warning($"分档信号地址无效: 工位={stationName}, 序号={i + 1}, 变量={addrVar.Name}");
                        continue;
                    }

                    if (!DeviceDriverHelper.WriteRegister(deviceName, address, binValues[i], "ushort"))
                    {
                        allOk = false;
                        LogHelper.Warning($"写入分档信号失败: 工位={stationName}, 序号={i + 1}, 设备={deviceName}, 地址={address}, 值={binValues[i]}");
                    }
                }

                // 7. 拼接分档结果文本
                string resultText = string.Join(",", binValues.Select(v => v.ToString("F0")));

                // 8. 输出分档结果到第二个输出变量
                Assign(1, new SwTextVariableValue(resultText));

                if (!allOk)
                {
                    SetResultNG($"部分分档信号写入失败: 工位={stationName}");
                    return ExecutionResult.Error;
                }

                LogHelper.Debug($"发送分档信号: 工位={stationName}, 设备={deviceName}, 分档结果={resultText}, 写入数量={writeCount}");
                SetResultOK();
                return ExecutionResult.Success;
            }
            catch (Exception ex)
            {
                LogHelper.Error("发送分档信号节点执行异常", ex);
                SetResultNG($"执行异常: {ex.Message}");
                Assign(1, new SwTextVariableValue(string.Empty));
                return ExecutionResult.Error;
            }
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

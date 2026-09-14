using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using Samsun.SGamma.Common.UI.Helpers;
using System;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 设置流程状态节点（统一）执行范围，参考信号判断/虚拟码设置节点的 Scope 模式。
    /// 开始流程：设置为 1；结束流程：第 1 个设置为 2，后续设置为 0；其他流程：设置为 0。
    /// 当目标状态为 1（开始流程）且当前工位为 MQ 类型时，执行环形阶段卡控：
    /// 轮询被卡阶段工位的流程状态，直到其 ≠1 才把当前工位流程状态置为 1 并跳过子节点；
    /// 若在阶段超时时间内一直 =1，则不置 1、执行子节点。
    /// </summary>
    public class SetProcessStatusNodeScope : StationScopeBase
    {
        private SetProcessStatusNode AlgElementNode { get; set; }
        private IWorkflowDesigner _workflowDesigner;
        private IGlobalVariableManager _globalVariableManager;
        private string _cachedTaskTreeName;
        private bool _cachedIsInitFlow;
        private string _cachedStationName;
        private ProcessType? _cachedProcessType;
        private int _cachedCurrentIndex;
        /// <summary>缓存的当前工位流程状态变量（非初始化流程时使用）</summary>
        private VariableDefine _cachedStatusVariable;

        public SetProcessStatusNodeScope()
            : base()
        {
        }

        public SetProcessStatusNodeScope(AElementNode elementNode) : base(elementNode)
        {
            AlgElementNode = (SetProcessStatusNode)elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _globalVariableManager = SdkServices.GlobalVariableManager;
            ResolveCachedContext();
        }

        public override object Clone()
        {
            SetProcessStatusNodeScope scope = new SetProcessStatusNodeScope(this.ElementNode);
            scope.Id = Id;
            foreach (IStatement statement in Statements)
            {
                scope.AddStatement((IStatement)statement.Clone());
            }

            return scope;
        }

        /// <summary>
        /// 在构造时一次性解析任务树及所有派生信息（流程名、是否初始化流程、工位名、流程类型、节点次序、状态变量等），避免每次执行都重复获取
        /// </summary>
        private void ResolveCachedContext()
        {
            try
            {
                var ident = NodeIdentifier.Resolve(_workflowDesigner, ElementNode);
                if (ident == null)
                    return;

                _cachedTaskTreeName = ident.TaskTreeName;
                _cachedIsInitFlow = _cachedTaskTreeName.Contains("初始化".ToLanguage());
                _cachedStationName = ident.StationName;
                _cachedProcessType = ident.ProcessType;
                _cachedCurrentIndex = ident.CurrentIndex;

                // 同步节点名称
                string nodeName;
                if (_cachedIsInitFlow)
                {
                    nodeName = "流程状态设置".ToLanguage() + "0";
                }
                else
                {
                    double targetStatus = ResolveTargetStatus(_cachedProcessType, _cachedCurrentIndex);
                    nodeName = "流程状态设置".ToLanguage() + (int)targetStatus;
                }
                if (AlgElementNode.Name != nodeName)
                    AlgElementNode.Name = nodeName;

                // 非初始化流程时预查找当前工位的状态变量
                if (!_cachedIsInitFlow && !string.IsNullOrWhiteSpace(_cachedStationName))
                {
                    var statusVars = VariableHelper.FindGlobalVariables(_cachedStationName, "流程状态".ToLanguage());
                    if (statusVars.Length > 0)
                        _cachedStatusVariable = statusVars[0];
                }
            }
            catch (Exception ex)
            {
                LogHelper.Warning($"设置流程状态节点解析上下文失败: {ex.Message}");
            }
        }

        public override EnumValidationStatus Validate()
        {
            this.ValidationScope.Define(this.OutputDefines, this.TaskId);
            return base.Validate();
        }

        public override ExecutionResult Run()
        {
            try
            {
                // 1. 使用构造时缓存的任务树信息
                if (_cachedTaskTreeName == null)
                {
                    return FailWithOutputs("无法获取任务树".ToLanguage());
                }

                // 初始化流程：将所有工位的流程状态全部重置为 0
                if (_cachedIsInitFlow)
                {
                    return ResetAllStationStatus();
                }

                string stationName = _cachedStationName;
                if (string.IsNullOrWhiteSpace(stationName))
                {
                    return FailWithOutputs("无法获取工位名称".ToLanguage());
                }

                // 2. 使用构造时缓存的流程类型与节点次序
                var processType = _cachedProcessType;
                int currentIndex = _cachedCurrentIndex;

                // 3. 根据流程类型和次序确定目标状态
                double targetStatus = ResolveTargetStatus(processType, currentIndex);

                // 4. 使用构造时缓存的状态变量并赋值
                if (_cachedStatusVariable == null)
                {
                    return FailWithOutputs($"未找到工位[{stationName}]的状态变量".ToLanguage());
                }

                // 5. MQ 卡控：目标为 1（开始流程）且当前工位为 MQ 类型
                if (targetStatus == 1 && StationMqHelper.IsMq(stationName))
                {
                    return RunMqCarding(stationName);
                }

                // 普通路径：写目标状态并正常返回（不执行子节点）
                VariableHelper.SetGlobalVariableValue(_cachedStatusVariable.Id, targetStatus, _cachedStatusVariable.VariableType);

                LogHelper.Debug($"设置流程状态: 工位={stationName}, 流程={processType}, 次序={currentIndex}, 目标值={targetStatus}");
                return Succeed();
            }
            catch (Exception ex)
            {
                LogHelper.Error("设置流程状态节点执行异常", ex);
                return FailWithOutputs("执行异常:".ToLanguage() + ex.Message);
            }
        }

        /// <summary>
        /// MQ 阶段卡控：查询当前工位对应的被卡阶段工位，轮询其流程状态。
        /// 被卡阶段 ≠1 → 把当前工位流程状态置 1 并正常返回（跳过子节点）；
        /// 超时仍 =1 → 不置 1、执行子节点。
        /// </summary>
        private ExecutionResult RunMqCarding(string stationName)
        {
            // 当前工位状态变量
            var selfVar = _cachedStatusVariable;
            string blocked = StationMqHelper.GetBlockedStageName(stationName);

            // 无被卡阶段（非MQ阶段列表/少于2阶段/未命中自身）：按普通路径直接置 1
            if (string.IsNullOrWhiteSpace(blocked))
            {
                return SetSelfToOne(selfVar, stationName);
            }

            // 被卡工位的流程状态变量
            var blockedVars = VariableHelper.FindGlobalVariables(blocked, "流程状态");
            if (blockedVars.Length == 0)
            {
                LogHelper.Warning($"MQ卡控：被卡工位[{blocked}]未找到流程状态变量，直接置 1");
                return SetSelfToOne(selfVar, stationName);
            }

            string blockedVarId = blockedVars[0].Id;
            int timeoutMs = StationMqHelper.GetTimeoutMs(stationName);
            long deadline = Environment.TickCount64 + timeoutMs;
            long cardStart = Environment.TickCount64;

            LogHelper.Debug($"MQ卡控开始: 当前工位={stationName}, 被卡工位={blocked}, 超时={timeoutMs}ms");

            // 参考信号判断节点：循环内用 Cancellation 响应停止，取消时可立即唤醒退出
            while (!Cancellation.IsCancellationRequested)
            {
                double value = VariableHelper.GetVariableNumberValue(blockedVarId);
                if (!double.IsNaN(value) && value != 1.0)
                {
                    // 被卡阶段已完成（≠1），置当前工位状态为 1，正常退出（跳过子节点）
                    LogHelper.Debug($"MQ卡控完成: 被卡工位[{blocked}]状态={value}, 置当前工位[{stationName}]=1");
                    LogWriteManager.Instance.CacheMqWaitTime(stationName, Environment.TickCount64 - cardStart);
                    return SetSelfToOne(selfVar, stationName);
                }

                if (Environment.TickCount64 >= deadline)
                {
                    // 超时仍 =1：不置当前工位为 1，执行子节点
                    LogHelper.Warning($"MQ卡控超时: 当前工位={stationName}, 被卡工位={blocked} 状态一直为 1");
                    LogWriteManager.Instance.CacheMqWaitTime(stationName, Environment.TickCount64 - cardStart);
                    SetResultNG($"MQ阶段卡控超时：{blocked}".ToLanguage());
                    Assign(1, new SwTextVariableValue($"错误：MQ阶段卡控超时：{blocked}（{timeoutMs / 1000}s）！".ToLanguage()));
                    return ExecuteChildrenCore();
                }

                Cancellation.Token.WaitHandle.WaitOne(50);
            }

            // 被取消：不置当前工位为 1，返回错误（不执行子节点）
            LogWriteManager.Instance.CacheMqWaitTime(stationName, Environment.TickCount64 - cardStart);
            SetResultNG("中途退出".ToLanguage());
            Assign(1, new SwTextVariableValue("错误：中途退出！".ToLanguage()));
            return ExecutionResult.Error;
        }

        /// <summary>将当前工位流程状态置 1，设置 OK 并正常返回（跳过子节点）</summary>
        private ExecutionResult SetSelfToOne(VariableDefine selfVar, string stationName)
        {
            if (selfVar != null)
                VariableHelper.SetGlobalVariableValue(selfVar.Id, 1.0, selfVar.VariableType);
            LogHelper.Debug($"设置流程状态: 工位={stationName}, MQ 卡控通过，目标值=1");
            return Succeed();
        }

        /// <summary>设置 OK 状态并输出：返回信息=索引1(成功"成功！")</summary>
        private ExecutionResult Succeed()
        {
            SetResultOK();
            Assign(1, new SwTextVariableValue("成功！".ToLanguage()));
            return ExecutionResult.Success;
        }

        /// <summary>失败时统一设置 NG 状态并输出：返回信息=索引1(错误：原因！)，返回 Error</summary>
        private ExecutionResult FailWithOutputs(string reason)
        {
            SetResultNG(reason);
            Assign(1, new SwTextVariableValue($"错误：{reason}！"));
            return ExecutionResult.Error;
        }

        /// <summary>
        /// 根据流程类型和节点次序确定目标状态值
        /// 开始流程：1
        /// 结束流程：第 1 个=2，后续=0
        /// 其他流程：0
        /// </summary>
        private static double ResolveTargetStatus(ProcessType? processType, int currentIndex)
        {
            if (processType == ProcessType.Start)
                return 1;

            if (processType == ProcessType.End)
                return currentIndex == 0 ? 2 : 0;

            return 0;
        }

        /// <summary>
        /// 初始化流程：将所有工位的流程状态变量全部重置为 0
        /// </summary>
        private ExecutionResult ResetAllStationStatus()
        {
            try
            {
                var allVars = _globalVariableManager.GlobalVariableDefines;
                if (allVars == null)
                {
                    return FailWithOutputs("无法获取全局变量列表".ToLanguage());
                }

                string statusKey = "流程状态".ToLanguage();
                int count = 0;
                foreach (var vd in allVars)
                {
                    if (string.IsNullOrWhiteSpace(vd.Name))
                        continue;

                    if (!vd.Name.Contains(statusKey))
                        continue;

                    VariableHelper.SetGlobalVariableValue(vd.Id, 0.0, vd.VariableType);
                    count++;
                }

                LogHelper.Debug($"初始化流程：已重置 {count} 个流程状态变量为 0");
                return Succeed();
            }
            catch (Exception ex)
            {
                LogHelper.Error("初始化流程重置状态异常", ex);
                return FailWithOutputs("执行异常:".ToLanguage() + ex.Message);
            }
        }
    }
}
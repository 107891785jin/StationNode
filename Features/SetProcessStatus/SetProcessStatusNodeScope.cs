using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Infrastructure.Logging;
using Samsun.SGamma.StationNode.Application.Interlocks;
using Samsun.SGamma.StationNode.Runtime.Execution;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.SDK.Expressions;
using Samsun.SGamma.Common.UI.Helpers;
using System;
using System.Collections.Generic;
using Samsun.SGamma.StationNode.Compatibility;


namespace Samsun.SGamma.StationNode.Features.SetProcessStatus
{
    /// <summary>
    /// 设置流程状态节点（统一）执行范围，参考信号判断/虚拟码设置节点的 Scope 模式。
    /// 开始流程：设置为 1；结束流程：第 1 个设置为 2，后续设置为 0；其他流程：设置为 0。
    /// 当目标状态为 1（开始流程）且当前工位配置了互斥流程时，执行成对互斥卡控（所有工位类型均参与）：
    /// 轮询互斥流程工位的流程状态，直到其 ≠1 才把当前工位流程状态置为 1 并跳过子节点；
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

        /// <summary>MQ 阶段卡控服务（业务互斥决策在 Application 层）</summary>
        private readonly IStationInterlockService _interlockService;

        public SetProcessStatusNodeScope()
            : base()
        {
            _interlockService = new MqStationInterlockService();
        }

        public SetProcessStatusNodeScope(AElementNode elementNode) : base(elementNode)
        {
            AlgElementNode = (SetProcessStatusNode)elementNode;
            _workflowDesigner = SdkServices.WorkflowDesigner;
            _globalVariableManager = SdkServices.GlobalVariableManager;
            _interlockService = new MqStationInterlockService();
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
                _cachedIsInitFlow = FlowNameMatcher.TaskNameContains(_cachedTaskTreeName, FlowNameMatcher.INIT);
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
                    var statusVars = VariableHelper.FindGlobalVariables(_cachedStationName, FlowNameMatcher.STATUS_VARIABLE);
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

                // 5. 目标为 1（开始流程）时执行互斥卡控；未配置互斥流程的工位由服务返回 NotRequired 走普通路径
                if (targetStatus == 1)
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
        /// 互斥卡控入口：委托 Application 层 <see cref="IStationInterlockService"/> 完成 MQ 阶段卡控决策，
        /// 本方法只负责把决策结果映射为 SGamma 输出与执行分支：
        /// NotRequired / Passed → 置当前工位状态为 1，正常返回（跳过子节点）；
        /// Timeout → 不置 1，执行子节点（子节点负责降级处理）；
        /// Cancelled / Error → 不置 1、不执行子节点，返回错误。
        /// </summary>
        private ExecutionResult RunMqCarding(string stationName)
        {
            var result = _interlockService.WaitForEnter(stationName, Cancellation.Token);

            switch (result.Status)
            {
                case StationInterlockStatus.Passed:
                    LogWriteManager.Instance.CacheMqWaitTime(stationName, result.WaitMilliseconds);
                    LogHelper.Debug($"MQ卡控通过: 当前工位={stationName}");
                    return SetSelfToOne(_cachedStatusVariable, stationName);

                case StationInterlockStatus.Timeout:
                    LogWriteManager.Instance.CacheMqWaitTime(stationName, result.WaitMilliseconds);
                    SetResultNG(result.Message.ToLanguage());
                    Assign(1, new SwTextVariableValue($"错误：{result.Message.ToLanguage()}！"));
                    return ExecuteChildrenCore();

                case StationInterlockStatus.Cancelled:
                    LogWriteManager.Instance.CacheMqWaitTime(stationName, result.WaitMilliseconds);
                    SetResultNG(result.Message?.ToLanguage() ?? "中途退出");
                    Assign(1, new SwTextVariableValue($"错误：{result.Message}！"));
                    return ExecutionResult.Error;

                case StationInterlockStatus.NotRequired:
                default:
                    // 未配置互斥流程或无需卡控：按普通路径写目标状态并正常返回
                    return SetSelfToOne(_cachedStatusVariable, stationName);
            }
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
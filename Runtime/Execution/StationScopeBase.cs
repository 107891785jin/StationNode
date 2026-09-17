using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.StationNode.Runtime.Execution
{
    /// <summary>
    /// 工位类 Scope 的共享子节点执行基类。
    /// 收敛 Detection/Status/SignalJudge 三个 Scope 各自复制粘贴的子节点执行逻辑，
    /// 修复了原实现中"错误状态反转"（真正 Error 时被误设为 OK）与非法 string.Format 占位符 {} 的问题。
    /// </summary>
    public abstract class StationScopeBase : BaseScope
    {
        protected StationScopeBase()
        {
        }

        protected StationScopeBase(AElementNode elementNode)
            : base(elementNode)
        {
        }

        /// <summary>
        /// 执行子节点并统一处理结果状态：逐个执行启用子节点，
        /// 失败/取消/跳过语义集中在此，最后按是否有错误设置 OK/NG。
        /// </summary>
        protected ExecutionResult ExecuteChildrenCore(bool checkSkipOnce = true)
        {
            ExecutionResult finalResult = ExecutionResult.Success;
            try
            {
                for (int i = 0; i < Statements.Count; i++)
                {
                    IStatement item = Statements[i];

                    if (Cancellation.IsCancellationRequested)
                    {
                        item?.ElementNode?.SetRunResultState(EnumRunResultState.Cancel);
                        SetResultNG("中途退出".ToLanguage());
                        return ExecutionResult.Error;
                    }

                    if (checkSkipOnce && IsSkipOnce())
                    {
                        return SetErrorMessage("外部原因，跳过本次执行操作。".ToLanguage());
                    }

                    if (!item.ElementNode.IsEnable)
                        continue;

                    ExecutionResult result = ExecuteStatement(item);

                    if (result.Status == EnumExecutionStatus.Skip)
                    {
                        LogHandler.Info(string.Format("执行({0})跳过，".ToLanguage(), item.Text));
                        continue;
                    }

                    if (result.Status != EnumExecutionStatus.Success)
                    {
                        SetResultNG();

                        for (int j = i + 1; j < Statements.Count; j++)
                            Statements[j].SetRunResultState(EnumRunResultState.None);

                        LogHandler.Error(string.Format("执行({0})中途退出，".ToLanguage(), item.Text));
                        return result;
                    }

                    if (result.IsError())
                        finalResult = ExecutionResult.Error;

                    // 每个成功执行的启用子节点执行完毕后触发钩子（子类可覆写注入逻辑）
                    OnChildExecuted(item);
                }

                if (finalResult.IsError())
                {
                    SetResultNG();
                }
                else
                {
                    SetResultOK();
                }

                return finalResult;
            }
            catch (Exception ex)
            {
                SetResultNG();
                Assign(1, new SwTextVariableValue("错误：子节点执行失败！".ToLanguage() + ex.Message));
                return ExecutionResult.Error;
            }
        }

        /// <summary>
        /// 每个成功执行的启用子节点执行完毕后的钩子（默认空实现，子类可覆写注入额外逻辑）。
        /// 注意：在子节点执行循环内部被调用，覆写时不得介入子节点执行流程本身。
        /// </summary>
        protected virtual void OnChildExecuted(IStatement item)
        {
        }
    }
}
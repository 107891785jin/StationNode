using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    /// <summary>
    /// 异常日志节点属性面板数据
    /// 触发异常/汇总异常/Mes异常/分档异常 模板支持引用文本变量追加异常信息
    /// </summary>
    public class WinExceptionNodeVM : DataModelParaBase
    {
        private string _ToolName;
        public string ToolName
        {
            get => _ToolName;
            set => Set(ref _ToolName, value);
        }

        /// <summary>
        /// 异常信息变量引用，用于在界面选择文本类型变量作为异常信息内容
        /// 仅对 触发异常/汇总异常/Mes异常/分档异常 模板生效
        /// </summary>
        private VariableDefine _ExceptionInfoVariable;
        public VariableDefine ExceptionInfoVariable
        {
            get => _ExceptionInfoVariable;
            set => Set(ref _ExceptionInfoVariable, value);
        }

        /// <summary>
        /// 已选异常信息变量的显示名称（用于界面展示）
        /// </summary>
        private string _ExceptionInfoDisplayName;
        public string ExceptionInfoDisplayName
        {
            get => _ExceptionInfoDisplayName;
            set => Set(ref _ExceptionInfoDisplayName, value);
        }

        public WinExceptionNodeVM()
        {
            ExceptionInfoVariable = new VariableDefine("异常信息", EnumVariableType.Text);
        }

        /// <summary>
        /// 拷贝构造，用于确认时生成新的输入参数
        /// </summary>
        public WinExceptionNodeVM(WinExceptionNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            ExceptionInfoDisplayName = vm.ExceptionInfoDisplayName;
            // 拷贝变量引用
            ExceptionInfoVariable = new VariableDefine("异常信息", EnumVariableType.Text);
            if (vm.ExceptionInfoVariable != null)
            {
                ExceptionInfoVariable.RefId = vm.ExceptionInfoVariable.RefId;
            }
        }
    }
}

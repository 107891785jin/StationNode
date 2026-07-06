using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    /// <summary>
    /// 警告日志节点属性面板数据，支持引用文本类型变量作为日志内容
    /// </summary>
    public class WinWarningNodeVM : DataModelParaBase
    {
        private string _ToolName;
        public string ToolName
        {
            get => _ToolName;
            set => Set(ref _ToolName, value);
        }

        /// <summary>
        /// 文本内容变量引用，用于在界面选择文本类型变量作为日志内容
        /// </summary>
        private VariableDefine _TextContentVariable;
        public VariableDefine TextContentVariable
        {
            get => _TextContentVariable;
            set => Set(ref _TextContentVariable, value);
        }

        /// <summary>
        /// 已选文本变量的显示名称（用于界面展示）
        /// </summary>
        private string _TextContentDisplayName;
        public string TextContentDisplayName
        {
            get => _TextContentDisplayName;
            set => Set(ref _TextContentDisplayName, value);
        }

        public WinWarningNodeVM()
        {
            TextContentVariable = new VariableDefine("文本内容", EnumVariableType.Text);
        }

        /// <summary>
        /// 拷贝构造，用于确认时生成新的输入参数
        /// </summary>
        public WinWarningNodeVM(WinWarningNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }
            ToolName = vm.ToolName;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
            TextContentDisplayName = vm.TextContentDisplayName;
            // 拷贝变量引用
            TextContentVariable = new VariableDefine("文本内容", EnumVariableType.Text);
            if (vm.TextContentVariable != null)
            {
                TextContentVariable.RefId = vm.TextContentVariable.RefId;
            }
        }
    }
}

using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.ProcessLog.Presentation
{
    /// <summary>
    /// 流程日志节点属性面板数据
    /// </summary>
    public class WinProcessNodeVM : DataModelParaBase
    {
        private string _ToolName;
        public string ToolName
        {
            get => _ToolName;
            set => Set(ref _ToolName, value);
        }

        private string _Label;
        public string Label
        {
            get => _Label;
            set => Set(ref _Label, value);
        }

        public WinProcessNodeVM()
        {

        }
        /// <summary>
        /// 拷贝构造，用于确认时生成新的输入参数
        /// </summary>
        public WinProcessNodeVM(WinProcessNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }

            ToolName = vm.ToolName;
            Label = vm.Label;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }
    }
}

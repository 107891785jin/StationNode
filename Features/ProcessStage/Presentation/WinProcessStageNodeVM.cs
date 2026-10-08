using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.ProcessStage.Presentation
{
    /// <summary>
    /// 流程阶段节点属性面板数据
    /// </summary>
    public class WinProcessStageNodeVM : DataModelParaBase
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

        public WinProcessStageNodeVM()
        {

        }

        /// <summary>
        /// 拷贝构造，用于确认时生成新的输入参数
        /// </summary>
        public WinProcessStageNodeVM(WinProcessStageNodeVM vm)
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
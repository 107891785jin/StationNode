using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.StationNode.Features.DetectionLog.Presentation
{
    /// <summary>
    /// 检测日志节点属性面板数据
    /// </summary>
    public class WinDetectionNodeVM : DataModelParaBase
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

        private int _loopCount = 1;
        /// <summary>循环执行子节点次数（默认 1 次；0 表示不执行该检测阶段）</summary>
        public int LoopCount
        {
            get => _loopCount;
            set => Set(ref _loopCount, value);
        }

        public WinDetectionNodeVM()
        {

        }

        /// <summary>
        /// 拷贝构造，用于确认时生成新的输入参数
        /// </summary>
        public WinDetectionNodeVM(WinDetectionNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }

            ToolName = vm.ToolName;
            Label = vm.Label;
            LoopCount = vm.LoopCount;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }
    }
}

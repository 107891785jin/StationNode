using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.SDK;

namespace Samsun.SGamma.StationNode.ViewModels
{
    public class WinDebugNodeVM : DataModelParaBase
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

        private string _Textstr;
        public string Textstr
        {
            get => _Textstr;
            set
            {
                Set(ref _Textstr, value);
                if (string.IsNullOrEmpty(value))
                    Textkey = null;
            }
        }

        private string _Textkey;
        public string Textkey
        {
            get => _Textkey;
            set => Set(ref _Textkey, value);
        }

        private bool _AsyncWrite = true;
        /// <summary>异步写入（默认开启，关闭后同步写入以防崩溃丢日志）</summary>
        public bool AsyncWrite
        {
            get => _AsyncWrite;
            set => Set(ref _AsyncWrite, value);
        }

        public WinDebugNodeVM()
        {
        }

        public WinDebugNodeVM(WinDebugNodeVM vm)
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
            Textkey = vm.Textkey;
            Textstr = vm.Textstr;
            AsyncWrite = vm.AsyncWrite;
        }
    }
}

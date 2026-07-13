using Samsun.SGamma.Common.UI.MVVM;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;

namespace Samsun.SGamma.FlowTools.LogElementNode.Views
{
    public partial class LogParamView
    {
        private readonly LogParamViewModel _viewModel = new();

        public LogParamView()
        {
            InitializeComponent();
            ModelProperty.SetViewModel(this, _viewModel);
        }
    }
}

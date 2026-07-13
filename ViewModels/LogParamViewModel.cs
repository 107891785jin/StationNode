using Samsun.SGamma.Common.UI.MVVM;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    public class LogParamViewModel : BindModel
    {
        public int SummaryTimeout
        {
            get => StartUp.ParamModel.SummaryTimeout;
            set => Set(ref StartUp.ParamModel.SummaryTimeout, value);
        }

        public int MesTimeout
        {
            get => StartUp.ParamModel.MesTimeout;
            set => Set(ref StartUp.ParamModel.MesTimeout, value);
        }

        public int GradeTimeout
        {
            get => StartUp.ParamModel.GradeTimeout;
            set => Set(ref StartUp.ParamModel.GradeTimeout, value);
        }
    }
}

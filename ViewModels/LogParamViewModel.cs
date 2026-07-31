using Samsun.SGamma.Common.UI.MVVM;
using Samsun.SGamma.FlowTools.LogElementNode.BackgroundThread;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    public class LogParamViewModel : BindModel
    {
        public int SummaryTimeout
        {
            get => StartUp.ParamModel.SummaryTimeout;
            set
            {
                int current = StartUp.ParamModel.SummaryTimeout;
                Set(ref current, value);
                StartUp.ParamModel.SummaryTimeout = current;
            }
        }

        public int MesTimeout
        {
            get => StartUp.ParamModel.MesTimeout;
            set
            {
                int current = StartUp.ParamModel.MesTimeout;
                Set(ref current, value);
                StartUp.ParamModel.MesTimeout = current;
            }
        }

        public int GradeTimeout
        {
            get => StartUp.ParamModel.GradeTimeout;
            set
            {
                int current = StartUp.ParamModel.GradeTimeout;
                Set(ref current, value);
                StartUp.ParamModel.GradeTimeout = current;
            }
        }
    }
}

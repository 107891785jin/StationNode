using Samsun.SGamma.Common.UI.MVVM;

namespace Samsun.SGamma.StationNode.Features.ResetProcess.Models
{
    /// <summary>
    /// 流程任务勾选项
    /// </summary>
    public class ProcessCheckItem : BindModel
    {
        private string taskName = string.Empty;

        /// <summary>任务名称</summary>
        public string TaskName
        {
            get => taskName;
            set => Set(ref taskName, value);
        }

        private string taskId = string.Empty;

        /// <summary>任务ID</summary>
        public string TaskId
        {
            get => taskId;
            set => Set(ref taskId, value);
        }

        private bool isChecked;

        /// <summary>是否勾选（勾选则重置该流程）</summary>
        public bool IsChecked
        {
            get => isChecked;
            set => Set(ref isChecked, value);
        }
    }
}

using Samsun.SGamma.FlowTools.Base;

namespace Samsun.SGamma.FlowTools.LogElementNode.ViewModels
{
    /// <summary>
    /// 耗时日志节点属性面板数据
    /// </summary>
    public class WinTimingNodeVM : DataModelParaBase
    {
        /// <summary>默认耗时分类集合（A-F）</summary>
        public static readonly string[] DefaultCategories = { "A", "B", "C", "D", "E", "F" };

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

        private string _Category;
        public string Category
        {
            get => _Category;
            set => Set(ref _Category, value);
        }

        #region 打印参数

        private bool _EnablePrint = true;
        public bool EnablePrint
        {
            get => _EnablePrint;
            set => Set(ref _EnablePrint, value);
        }

        #endregion

        public WinTimingNodeVM()
        {
            Label = string.Empty;
            Category = "A";
        }

        /// <summary>
        /// 拷贝构造，用于确认时生成新的输入参数
        /// </summary>
        public WinTimingNodeVM(WinTimingNodeVM vm)
        {
            if (vm == null)
            {
                return;
            }

            ToolName = vm.ToolName;
            Label = vm.Label;
            Category = vm.Category;
            EnablePrint = vm.EnablePrint;
            ImageSourceString = vm.ImageSourceString;
            Order = vm.Order;
            IsShows = vm.IsShows;
        }
    }
}

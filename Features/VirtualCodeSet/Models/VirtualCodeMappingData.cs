using Samsun.SGamma.Common.UI.MVVM;
using Samsun.SGamma.SDK;
using Samsun.SGamma.Language;

namespace Samsun.SGamma.StationNode.Features.VirtualCodeSet.Models
{
    /// <summary>
    /// 虚拟码映射项（左列：节点输出，右列：目标变量）
    /// </summary>
    public class VirtualCodeMappingData : BindModel
    {
        private string itemLabel = string.Empty;

        /// <summary>
        /// 行标签文本
        /// </summary>
        public string ItemLabel
        {
            get { return itemLabel; }
            set { Set(ref itemLabel, value); }
        }

        private string nodeOutputId = string.Empty;

        /// <summary>
        /// 右列 - 节点输出引用标识（key）
        /// </summary>
        public string NodeOutputId
        {
            get { return nodeOutputId; }
            set { Set(ref nodeOutputId, value); }
        }

        private string nodeOutputName = string.Empty;

        /// <summary>
        /// 右列 - 节点输出显示名称（name）
        /// 清空时自动清除 NodeOutputId
        /// </summary>
        public string NodeOutputName
        {
            get { return nodeOutputName; }
            set
            {
                Set(ref nodeOutputName, value);
                if (string.IsNullOrEmpty(value))
                    NodeOutputId = string.Empty;
            }
        }

        private string variableId = string.Empty;

        /// <summary>
        /// 左列 - 目标变量引用标识（key）
        /// </summary>
        public string VariableId
        {
            get { return variableId; }
            set { Set(ref variableId, value); }
        }

        private string variableName = string.Empty;

        /// <summary>
        /// 左列 - 目标变量显示名称（name）
        /// 清空时自动清除 VariableId 并重置 VariableType 为 Text
        /// </summary>
        public string VariableName
        {
            get { return variableName; }
            set
            {
                Set(ref variableName, value);
                if (string.IsNullOrEmpty(value))
                {
                    VariableId = string.Empty;
                    VariableType = EnumVariableType.Text;
                }
            }
        }

        private bool isSelected = false;

        /// <summary>
        /// 是否选中（用于多选删除）
        /// </summary>
        public bool IsSelected
        {
            get { return isSelected; }
            set { Set(ref isSelected, value); }
        }


        private EnumVariableType variableType = EnumVariableType.Text;

        /// <summary>
        /// 变量类型（用于过滤可选的变量）
        /// </summary>
        public EnumVariableType VariableType
        {
            get => variableType;
            set
            {
                var old = variableType;
                Set(ref variableType, value);
                if (old != value)
                {
                    OnPropertyChanged(nameof(VariableTypeText));
                }
            }
        }

        /// <summary>
        /// 变量类型显示文本
        /// </summary>
        public string VariableTypeText
        {
            get
            {
                return VariableType switch
                {
                    EnumVariableType.Text => "文本".ToLanguage(),
                    EnumVariableType.Number => "数字".ToLanguage(),
                    EnumVariableType.Boolean => "布尔".ToLanguage(),
                    _ => "未知".ToLanguage()
                };
            }
        }
    }
}

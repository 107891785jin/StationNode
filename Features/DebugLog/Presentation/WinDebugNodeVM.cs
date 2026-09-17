using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.SDK;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Features.DebugLog.Presentation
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

        // 使用 VariableValueInput 控件时，直接存完整的 VariableDefine，包含 Name/RefId/DefaultValue/IsRef 等完整信息
        private VariableDefine _VariableDefine = new VariableDefine("文本", EnumVariableType.Text)
        {
            IsRef = false
        };

        public VariableDefine VariableDefine
        {
            get => _VariableDefine;
            set => Set(ref _VariableDefine, value);
        }

        /// <summary>
        /// 文本内容只允许引用文本类型变量（供 VariableValueInput 过滤候选变量）
        /// </summary>
        private IList<EnumVariableType> _VariableTypes = new List<EnumVariableType> { EnumVariableType.Text };

        public IList<EnumVariableType> VariableTypes
        {
            get => _VariableTypes;
            set => Set(ref _VariableTypes, value);
        }

        // Textkey/Textstr 保留旧字段，兼容已有深度拷贝（实际不再使用，新逻辑直接用 VariableDefine）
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

        /// <summary>是否异步写入（关闭后同步写入防丢日志）</summary>
        private bool _IsAsync = true;
        public bool IsAsync
        {
            get => _IsAsync;
            set => Set(ref _IsAsync, value);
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
            IsAsync = vm.IsAsync;
            VariableDefine = vm.VariableDefine.Clone();
            VariableTypes = vm.VariableTypes;
        }
    }
}

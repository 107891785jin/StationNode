using Samsun.SGamma.FlowTools.Base;
using Samsun.SGamma.SDK;
using System.Collections.Generic;

namespace Samsun.SGamma.StationNode.Features.ExceptionLog.Presentation
{
    public class WinExceptionNodeVM : DataModelParaBase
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

        private VariableDefine _VariableDefine = new VariableDefine("异常信息", EnumVariableType.Text)
        {
            IsRef = false
        };

        public VariableDefine VariableDefine
        {
            get => _VariableDefine;
            set => Set(ref _VariableDefine, value);
        }

        /// <summary>
        /// 异常信息只允许引用文本类型变量（供 VariableValueInput 过滤候选变量）
        /// </summary>
        private IList<EnumVariableType> _VariableTypes = new List<EnumVariableType> { EnumVariableType.Text };

        public IList<EnumVariableType> VariableTypes
        {
            get => _VariableTypes;
            set => Set(ref _VariableTypes, value);
        }

        public WinExceptionNodeVM()
        {
        }

        public WinExceptionNodeVM(WinExceptionNodeVM vm)
        {
            if (vm != null)
            {
                ToolName = vm.ToolName;
                Label = vm.Label;
                ImageSourceString = vm.ImageSourceString;
                Order = vm.Order;
                IsShows = vm.IsShows;
                VariableDefine = vm.VariableDefine.Clone();
                VariableTypes = vm.VariableTypes;
            }
        }
    }
}

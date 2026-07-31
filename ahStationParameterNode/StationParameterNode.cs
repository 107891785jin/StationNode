using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;

namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 全局变量快捷设置节点：根据产品个数与工位名称列表，自动增删全局变量
    /// </summary>
    public class StationParameterNode : AElementNode
    {
        public const string StrNodeType = "StationParameterNode";

        public WinStationParameterVM Inputs { get; set; }

        public StationParameterNode()
        {
            DefaultName = "工位参数节点".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinStationParameterVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean),
                new VariableDefine("输出文本", EnumVariableType.Text)
            };
        }
    }
}

using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;

namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 流程日志节点定义
    /// </summary>
    public class PorcessLogNode : AElementNode
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "PorcessLogNode";

        /// <summary>输入参数</summary>
        public WinProcessNodeVM Inputs { get; set; }

        public PorcessLogNode()
        {
            DefaultName = "流程节点".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinProcessNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean),
                new VariableDefine("触发状态", EnumVariableType.Boolean ),
                new VariableDefine("连续触发异常", EnumVariableType.Boolean ),
                new VariableDefine("输出文本", EnumVariableType.Text)
            };
        }
    }
}

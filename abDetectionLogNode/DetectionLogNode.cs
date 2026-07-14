using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;

namespace Samsun.SGamma.FlowTools.LogElementNode.Models
{
    /// <summary>
    /// 检测日志节点定义
    /// </summary>
    public class DetectionLogNode : AElementNode
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "DetectionLogNode";

        /// <summary>输入参数</summary>
        public WinDetectionNodeVM Inputs { get; set; }

        public DetectionLogNode()
        {
            DefaultName = "检测节点".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinDetectionNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean),
                new VariableDefine("输出文本", EnumVariableType.Text)
            };
        }
    }
}

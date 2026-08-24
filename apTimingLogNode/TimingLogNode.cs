using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.ViewModels;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 耗时日志节点定义
    /// </summary>
    public class TimingLogNode : AElementNode
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "TimingLogNode";

        /// <summary>输入参数</summary>
        public WinTimingNodeVM Inputs { get; set; }

        public TimingLogNode()
        {
            DefaultName = NodeNames.Timing.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinTimingNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("输出文本".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

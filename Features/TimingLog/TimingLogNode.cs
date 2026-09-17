using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.TimingLog.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.TimingLog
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
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("打印内容".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

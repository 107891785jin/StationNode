using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Presentation;

namespace Samsun.SGamma.StationNode.Features.ProcessLog
{
    /// <summary>
    /// 流程日志节点定义
    /// </summary>
    public class ProcessLogNode : AElementNode
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "ProcessLogNode";

        /// <summary>输入参数</summary>
        public WinProcessNodeVM Inputs { get; set; }

        public ProcessLogNode()
        {
            DefaultName = NodeNames.ProcessLog.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinProcessNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("触发状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("触发状态信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("连续异常状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("连续触发异常信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("打印内容".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

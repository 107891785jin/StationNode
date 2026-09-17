using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.ResetProcess.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.ResetProcess
{
    /// <summary>
    /// 复位流程节点：根据填写的流程名称（#分隔），对匹配的流程执行 SkipOnce（漏触发或多触发复位）。
    /// </summary>
    public class ResetProcessNode : AElementNode
    {
        public const string StrNodeType = "ResetProcessNode";

        /// <summary>输入参数</summary>
        public WinResetProcessNodeVM Inputs { get; set; }

        public ResetProcessNode()
        {
            DefaultName = NodeNames.ResetProcess.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinResetProcessNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("复位的流程".ToLanguage(), EnumVariableType.Text),
            };
        }
    }
}

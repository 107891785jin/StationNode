using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.ProcessStage.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.ProcessStage
{
    /// <summary>
    /// 流程阶段节点（范围节点），承载结束流程中的业务阶段。
    /// 按节点在同类型节点中的放置顺序自动识别为 汇总/Mes/分档/输出，
    /// 阶段开始/结束日志由节点自动打印，替代原流程日志节点中手动添加的"X开始/X结束"节点，
    /// 减少流程日志节点数量。
    /// </summary>
    public class ProcessStageNode : AElementNode, IScopeElement
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "ProcessStageNode";

        /// <summary>输入参数</summary>
        public WinProcessStageNodeVM Inputs { get; set; }

        public ProcessStageNode()
        {
            DefaultName = NodeNames.ProcessStage.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            CanHasChildren = true;
            Inputs = new WinProcessStageNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("阶段名称".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}
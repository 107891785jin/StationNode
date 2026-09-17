using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.DetectionLog.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.DetectionLog
{
    /// <summary>
    /// 检测日志节点定义（范围节点）
    /// 记录节点开始执行时间作为阶段开始，结束执行时间作为阶段结束
    /// 参考状态判断节点，支持子节点
    /// </summary>
    public class DetectionLogNode : AElementNode, IScopeElement
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "DetectionLogNode";

        /// <summary>输入参数</summary>
        public WinDetectionNodeVM Inputs { get; set; }

        public DetectionLogNode()
        {
            DefaultName = NodeNames.DetectionStage.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            CanHasChildren = true;
            Inputs = new WinDetectionNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("循环次数".ToLanguage(), EnumVariableType.Number)
            };
        }
    }
}

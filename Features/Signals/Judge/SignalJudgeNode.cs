using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.Signals.Judge.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.Signals.Judge
{
    /// <summary>
    /// 信号判断节点（合并判断开始/结束信号）定义。
    /// 初始化时按流程类型识别：开始流程判断开始信号地址，结束流程判断结束信号地址。
    /// 匹配值固定为 1（ushort 类型）；非开始/结束流程直接执行子节点
    /// </summary>
    public class SignalJudgeNode : AElementNode, IScopeElement
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "SignalJudgeNode";

        /// <summary>输入参数</summary>
        public WinSignalJudgeNodeVM Inputs { get; set; }

        public SignalJudgeNode()
        {
            this.NodeType = StrNodeType;
            this.DefaultName = NodeNames.SignalJudge.ToLanguage();
            this.Name = "信号判断".ToLanguage();
            this.CanHasChildren = true;
            this.Inputs = new WinSignalJudgeNodeVM();

            this.OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("判断值".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("消息".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}
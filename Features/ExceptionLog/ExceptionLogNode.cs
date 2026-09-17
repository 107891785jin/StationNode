using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.ExceptionLog.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.ExceptionLog
{
    /// <summary>
    /// 异常日志节点定义
    /// 日志类型：异常日志
    /// 模板序列：开始信号3 → 开始信号4 → 结束信号3 → 结束信号4 → 触发异常 → 汇总异常 → Mes异常 → 分档异常 → 输出异常
    /// </summary>
    public class ExceptionLogNode : AElementNode
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "ExceptionLogNode";

        /// <summary>输入参数</summary>
        public WinExceptionNodeVM Inputs { get; set; }

        public ExceptionLogNode()
        {
            DefaultName = NodeNames.Exception.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinExceptionNodeVM();

            InputDefines = new VariableDefine[] { new VariableDefine("异常信息", EnumVariableType.Text) { IsRef = false } };

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("打印内容".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

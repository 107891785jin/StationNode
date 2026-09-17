using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.DebugLog.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.DebugLog
{
    /// <summary>
    /// 调试日志节点定义
    /// 日志类型：调试日志
    /// 支持在界面引用文本类型变量作为日志内容
    /// 多个调试节点按流程名分组，首节点输出Start，末节点输出End
    /// </summary>
    public class DebugLogNode : AElementNode
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "DebugLogNode";

        /// <summary>输入参数</summary>
        public WinDebugNodeVM Inputs { get; set; }

        public DebugLogNode()
        {
            DefaultName = NodeNames.Debug.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinDebugNodeVM();

            InputDefines = new VariableDefine[] { new VariableDefine("文本", EnumVariableType.Text) { IsRef = false } };

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("打印内容".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

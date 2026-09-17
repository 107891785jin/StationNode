using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.WarningLog.Presentation;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.WarningLog
{
    /// <summary>
    /// 警告日志节点定义
    /// 日志类型：警告日志
    /// 模板：触发异常
    /// 支持在界面引用文本类型变量作为日志内容
    /// </summary>
    public class WarningLogNode : AElementNode
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "WarningLogNode";

        /// <summary>输入参数</summary>
        public WinWarningNodeVM Inputs { get; set; }

        public WarningLogNode()
        {
            DefaultName = NodeNames.Warning.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinWarningNodeVM();

            InputDefines = new VariableDefine[] { new VariableDefine("文本", EnumVariableType.Text) { IsRef = false } };

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("输出文本".ToLanguage(), EnumVariableType.Text)
            };
        }
    }
}

using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.ViewModels;

namespace Samsun.SGamma.StationNode.Models
{
    /// <summary>
    /// 采集日志节点定义
    /// 采集触发时间并打印触发日志
    /// </summary>
    public class CollectionLogNode : AElementNode
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "CollectionLogNode";

        /// <summary>输入参数</summary>
        public WinCollectionNodeVM Inputs { get; set; }

        public CollectionLogNode()
        {
            DefaultName = "采集节点".ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            Inputs = new WinCollectionNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("执行状态", EnumVariableType.Boolean),
                new VariableDefine("触发时间", EnumVariableType.Datetime)
            };
        }
    }
}

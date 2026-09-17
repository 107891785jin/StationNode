using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.Status
{
    /// <summary>
    /// 状态节点定义
    /// 根据流程类型和节点次序，读取全局变量 [工位xxx]状态 的值，
    /// 满足条件时才执行子节点
    /// </summary>
    public class StatusNode : AElementNode, IScopeElement
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "StatusNode";

        public StatusNode()
        {
            this.NodeType = StrNodeType;
            this.DefaultName = NodeNames.StatusJudge.ToLanguage();
            this.Name = "流程状态判断节点".ToLanguage();
            this.CanHasChildren = true;

            this.OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("判断值".ToLanguage(), EnumVariableType.Boolean)
            };
        }
    }
}

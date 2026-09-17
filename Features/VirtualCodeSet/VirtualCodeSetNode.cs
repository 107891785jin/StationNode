using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using Samsun.SGamma.StationNode.Features.VirtualCodeSet.Presentation;
using System.Collections.Generic;
using System.Linq;
using Samsun.SGamma.StationNode.Models;

namespace Samsun.SGamma.StationNode.Features.VirtualCodeSet
{
    /// <summary>
    /// 设置全局变量节点定义
    /// </summary>
    public class VirtualCodeSetNode : AElementNode, IScopeElement
    {
        /// <summary>节点类型标识</summary>
        public const string StrNodeType = "VirtualCodeSetNode";

        /// <summary>输入参数</summary>
        public WinVirtualCodeSetNodeVM Inputs { get; set; }

        public VirtualCodeSetNode()
        {
            DefaultName = NodeNames.VirtualCodeSet.ToLanguage();
            NodeType = StrNodeType;
            this.Name = DefaultName;
            this.CanHasChildren = true;
            Inputs = new WinVirtualCodeSetNodeVM();

            OutputDefines = new VariableDefine[]
            {
                new VariableDefine("返回状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("返回信息".ToLanguage(), EnumVariableType.Text),
                new VariableDefine("虚拟码状态".ToLanguage(), EnumVariableType.Boolean),
                new VariableDefine("输出文本".ToLanguage(), EnumVariableType.Text)
            };
        }

        public override VariableDefine[] GetInputs()
        {
            List<VariableDefine> variableDefine = new List<VariableDefine>();
            if (Inputs.Mappings.Count <= 0) return variableDefine.ToArray();
            foreach (var item in Inputs.Mappings)
            {
                if (item.NodeOutputId == null)
                    continue;
                variableDefine.Add(new VariableDefine() { RefId = item.NodeOutputId, IsRef = true });
            }
            return variableDefine.ToArray();
            //return [.. base.GetInputs(), .. Inputs.TaskItems.Select(r => r.Invd)];
        }
    }
}

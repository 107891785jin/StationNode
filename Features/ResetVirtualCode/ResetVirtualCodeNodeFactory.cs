using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.ResetVirtualCode.Presentation;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Features.ResetVirtualCode
{
    /// <summary>
    /// 重置虚拟码节点工厂
    /// </summary>
    public class ResetVirtualCodeNodeFactory : IElementFactoryInterface
    {
        public bool CanShowToToolBar()
        {
            return true;
        }

        public IImageDraw? CreateElementDraw(AElementNode elementNode)
        {
            return null;
        }

        public AElementNode? CreateElementNode()
        {
            return new ResetVirtualCodeNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinResetVirtualCodeNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new ResetVirtualCodeNodeStatement((ResetVirtualCodeNode)elementNode);
            }
            else
            {
                return null;
            }
        }

        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.VirtualCodeReset} ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_ResetVirtualCode");
        }

        public string GetGroupName()
        {
            return "应用工具".ToLanguage();
        }

        public object GetGroupIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<Geometry>("Geometry_ApplicationTool");
        }

        public int GetIndex()
        {
            return 7;
        }

        public Type GetNodeType()
        {
            return typeof(ResetVirtualCodeNode);
        }

        public string GetTypeName()
        {
            return ResetVirtualCodeNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is ResetVirtualCodeNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            // 无需属性面板
        }
    }
}

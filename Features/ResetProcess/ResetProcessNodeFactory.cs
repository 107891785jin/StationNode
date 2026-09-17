using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.ResetProcess.Presentation;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Features.ResetProcess
{
    /// <summary>
    /// 复位流程节点工厂
    /// </summary>
    public class ResetProcessNodeFactory : IElementFactoryInterface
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
            return new ResetProcessNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinResetProcessNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new ResetProcessNodeStatement((ResetProcessNode)elementNode);
            }
            return null;
        }

        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.ResetProcess} ".ToLanguage()+ NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_ResetProcess");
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
            return 3;
        }

        public Type GetNodeType()
        {
            return typeof(ResetProcessNode);
        }

        public string GetTypeName()
        {
            return ResetProcessNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is ResetProcessNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}

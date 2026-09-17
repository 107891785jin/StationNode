using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.DetectionLog.Presentation;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Features.DetectionLog
{
    /// <summary>
    /// 检测日志节点工厂，通过 IElementFactoryInterface 约定式自动发现注册
    /// </summary>
    public class DetectionLogNodeFactory : IElementFactoryInterface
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
            return new DetectionLogNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinDetectionNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new DetectionLogNodeScope(elementNode);
            }
            else
            {
                return null;
            }
        }

        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.DetectionStage} ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_DetectionLog");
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
            return 2;
        }

        public Type GetNodeType()
        {
            return typeof(DetectionLogNode);
        }

        public string GetTypeName()
        {
            return DetectionLogNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is DetectionLogNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}

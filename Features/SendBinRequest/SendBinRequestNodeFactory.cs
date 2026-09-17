using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.SendBinRequest.Presentation;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Features.SendBinRequest
{
    /// <summary>
    /// 分档请求节点工厂
    /// </summary>
    public class SendBinRequestNodeFactory : IElementFactoryInterface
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
            return new SendBinRequestNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinSendBinRequestNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new SendBinRequestNodeStatement((SendBinRequestNode)elementNode);
            }
            return null;
        }

        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.SendBinRequest} ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            // 暂复用分档发送节点图标；如有独立图标资源可替换为 "Image_SendBinRequest"
            return ResourceHelper.GetResource<DrawingImage>("Image_SendBinSignal");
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
            return 14;
        }

        public Type GetNodeType()
        {
            return typeof(SendBinRequestNode);
        }

        public string GetTypeName()
        {
            return SendBinRequestNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is SendBinRequestNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}
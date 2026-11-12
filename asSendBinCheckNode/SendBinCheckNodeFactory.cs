using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Views;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 分档校验节点工厂
    /// </summary>
    public class SendBinCheckNodeFactory : IElementFactoryInterface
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
            return new SendBinCheckNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinSendBinCheckNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new SendBinCheckNodeStatement((SendBinCheckNode)elementNode);
            }
            return null;
        }

        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.SendBinCheck} ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_SendBinCheck");
        }

        public string GetGroupName()
        {
            return "应用工具".ToLanguage();
        }

        public object GetGroupIcon()
        {
            return ResourceHelper.GetResource<Geometry>("Geometry_ApplicationTool");
        }

        public int GetIndex()
        {
            return 14;
        }

        public Type GetNodeType()
        {
            return typeof(SendBinCheckNode);
        }

        public string GetTypeName()
        {
            return SendBinCheckNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is SendBinCheckNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}

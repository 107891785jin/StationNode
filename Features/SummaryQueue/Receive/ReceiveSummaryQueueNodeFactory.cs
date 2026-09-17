using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.SummaryQueue.Receive.Presentation;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Features.SummaryQueue.Receive
{
    /// <summary>
    /// 接收汇总队列节点工厂
    /// </summary>
    public class ReceiveSummaryQueueNodeFactory : IElementFactoryInterface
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
            return new ReceiveSummaryQueueNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinReceiveSummaryQueueNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new ReceiveSummaryQueueNodeStatement((ReceiveSummaryQueueNode)elementNode);
            }
            return null;
        }

        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.ReceiveSummaryQueue} ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_ReceiveSummaryQueue");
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
            return 9;
        }

        public Type GetNodeType()
        {
            return typeof(ReceiveSummaryQueueNode);
        }

        public string GetTypeName()
        {
            return ReceiveSummaryQueueNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is ReceiveSummaryQueueNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}

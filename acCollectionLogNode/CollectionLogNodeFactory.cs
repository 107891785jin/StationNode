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
    /// 采集日志节点工厂
    /// </summary>
    public class CollectionLogNodeFactory : IElementFactoryInterface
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
            return new CollectionLogNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinCollectionNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new CollectionLogNodeStatement((CollectionLogNode)elementNode);
            }
            return null;
        }

        public string GetDisplayName()
        {
            return $"[工位] 采集节点 {NodeVersionInfo.NodeVersion}".ToLanguage();
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_CollectionLog");
        }

        public string GetGroupName()
        {
            return "应用工具".ToLanguage();
        }

        public object GetGroupIcon()
        {
            return null;
        }

        public int GetIndex()
        {
            return 3;
        }

        public Type GetNodeType()
        {
            return typeof(CollectionLogNode);
        }

        public string GetTypeName()
        {
            return CollectionLogNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is CollectionLogNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = new CollectionLogNode();
            panel.ShowProperty();
        }
    }
}

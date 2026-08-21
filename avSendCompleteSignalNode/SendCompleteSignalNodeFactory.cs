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
    /// 发送完成信号节点工厂
    /// </summary>
    public class SendCompleteSignalNodeFactory : IElementFactoryInterface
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
            return new SendCompleteSignalNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinSendCompleteSignalNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new SendCompleteSignalNodeStatement((SendCompleteSignalNode)elementNode);
            }
            return null;
        }

        public string GetDisplayName()
        {
            return $"[工位] 发送完成信号节点 ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_SendCompleteSignal");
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
            return 12;
        }

        public Type GetNodeType()
        {
            return typeof(SendCompleteSignalNode);
        }

        public string GetTypeName()
        {
            return SendCompleteSignalNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is SendCompleteSignalNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}

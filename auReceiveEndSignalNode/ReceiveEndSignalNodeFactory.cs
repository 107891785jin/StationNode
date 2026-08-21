using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Views;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Core
{
    /// <summary>
    /// 判断结束信号节点工厂
    /// </summary>
    public class ReceiveEndSignalNodeFactory : IElementFactoryInterface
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
            return new ReceiveEndSignalNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinReceiveEndSignalNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new ReceiveEndSignalNodeScope((ReceiveEndSignalNode)elementNode);
            }
            else
            {
                return null;
            }
        }

        public string GetDisplayName()
        {
            return $"[工位] 判断结束信号 ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_ReceiveEndSignal");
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
            return 9;
        }

        public Type GetNodeType()
        {
            return typeof(ReceiveEndSignalNode);
        }

        public string GetTypeName()
        {
            return ReceiveEndSignalNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is ReceiveEndSignalNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}

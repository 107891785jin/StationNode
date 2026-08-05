using HandyControl.Tools;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.Views;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 警告日志节点工厂，负责创建警告日志节点、执行语句和属性面板
    /// </summary>
    public class WarningLogNodeFactory : IElementFactoryInterface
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
            return new WarningLogNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinWarningNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new WarningLogNodeStatement((WarningLogNode)elementNode);
            }
            return null;
        }

        public string GetDisplayName()
        {
            return $"[工位] 警告节点 {NodeVersionInfo.NodeVersion}".ToLanguage();
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_WarningLog");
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
            return typeof(WarningLogNode);
        }

        public string GetTypeName()
        {
            return WarningLogNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is WarningLogNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = new WarningLogNode();
            panel.ShowProperty();
        }
    }
}

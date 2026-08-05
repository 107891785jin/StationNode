using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Core;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.Views;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.FlowTools.LogElementNode.Factories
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
            return $"[工位] 虚拟码重置节点 {NodeVersionInfo.NodeVersion}".ToLanguage();
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_VirtualCodeSet");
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

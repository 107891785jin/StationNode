using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.Views;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    public class StationParameterNodeFactory : IElementFactoryInterface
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
            return new StationParameterNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinStationParameter();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
                return new StationParameterNodeStatement((StationParameterNode)elementNode);

            return null;
        }

        public string GetDisplayName()
        {
            return $"[工位] 参数节点 {NodeVersionInfo.NodeVersion}".ToLanguage();
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_GlobalVariableSetup");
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
            return 10;
        }

        public Type GetNodeType()
        {
            return typeof(StationParameterNode);
        }

        public string GetTypeName()
        {
            return StationParameterNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is StationParameterNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = new StationParameterNode();
            panel.ShowProperty();
        }
    }
}

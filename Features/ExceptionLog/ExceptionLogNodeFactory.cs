using HandyControl.Tools;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.ExceptionLog.Presentation;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Features.ExceptionLog
{
    /// <summary>
    /// 异常日志节点工厂，负责创建异常日志节点、执行语句和属性面板
    /// </summary>
    public class ExceptionLogNodeFactory : IElementFactoryInterface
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
            return new ExceptionLogNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinExceptionNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new ExceptionLogNodeStatement((ExceptionLogNode)elementNode);
            }
            return null;
        }

        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.Exception} ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_ExceptionLog");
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
            return 16;
        }

        public Type GetNodeType()
        {
            return typeof(ExceptionLogNode);
        }

        public string GetTypeName()
        {
            return ExceptionLogNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is ExceptionLogNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}

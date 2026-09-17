using HandyControl.Tools;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.ProcessLog.Presentation;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Features.ProcessLog
{
    /// <summary>
    /// 需修改整个项目的名称，查询TestNode后整个切换成自己节点的名称
    /// </summary>
    public class ProcessLogNodeFactory : IElementFactoryInterface
    {
        public bool CanShowToToolBar()
        {
            return true;
        }
        /// <summary>
        /// 需修改，如需在主界面上画图需要修改，请参考 ReferencePointImageDraw.cs
        /// </summary>
        /// <param name="elementNode"></param>
        /// <returns></returns>
        public IImageDraw? CreateElementDraw(AElementNode elementNode)
        {
            return null;
        }

        public AElementNode? CreateElementNode()
        {
            return new ProcessLogNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinProcessNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new ProcessLogNodeStatement((ProcessLogNode)elementNode);
            }
            else
            {
                return null;
            }
        }
        /// <summary>
        /// 需修改，改成需要的节点名字
        /// </summary>
        /// <returns></returns>
        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.ProcessLog} ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }
        /// <summary>
        /// 需修改，改成需要的节点图标
        /// </summary>
        /// <returns></returns>
        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_ProcessLog");
        }
        /// <summary>
        /// 需修改，改成需要的组名称
        /// </summary>
        /// <returns></returns>
        public string GetGroupName()
        {
            return "应用工具".ToLanguage();
        }
        /// <summary>
        /// 需修改，改成需要的组图标，如果现有的组，无需改
        /// </summary>
        /// <returns></returns>
        public object GetGroupIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<Geometry>("Geometry_ApplicationTool");
        }



        public int GetIndex()
        {
            return 1;
        }

        public Type GetNodeType()
        {
            return typeof(ProcessLogNode);
        }

        public string GetTypeName()
        {
            return ProcessLogNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is ProcessLogNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}

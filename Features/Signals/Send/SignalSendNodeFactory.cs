using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.Features.Signals.Send.Presentation;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows.Media;

namespace Samsun.SGamma.StationNode.Features.Signals.Send
{
    /// <summary>
    /// 信号发送节点工厂（合并发送开始/结束信号）
    /// </summary>
    public class SignalSendNodeFactory : IElementFactoryInterface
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
            return new SignalSendNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinSignalSendNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new SignalSendNodeStatement((SignalSendNode)elementNode);
            }
            else
            {
                return null;
            }
        }

        public string GetDisplayName()
        {
            return $"{NodeNames.DisplayStationPrefix}{NodeNames.SignalSend} ".ToLanguage() + NodeVersionInfo.NodeVersion;
        }

        public object GetIcon()
        {
            IconResourceHelper.EnsureLoaded();
            return ResourceHelper.GetResource<DrawingImage>("Image_SendStartSignal");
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
            return 12;
        }

        public Type GetNodeType()
        {
            return typeof(SignalSendNode);
        }

        public string GetTypeName()
        {
            return SignalSendNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is SignalSendNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();
        }
    }
}
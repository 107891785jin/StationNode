using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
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
    /// 设置全局变量节点工厂
    /// </summary>
    public class VirtualCodeSetNodeFactory : IElementFactoryInterface
    {
        private static bool _resourceLoaded;

        private static void LoadResource()
        {
            if (_resourceLoaded)
            {
                return;
            }

            try
            {
                var resourceDictionary = new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/Samsun.SGamma.FlowTools.LogElementNode;component/Resources/Icons.xaml", UriKind.Absolute)
                };
                Application.Current.Resources.MergedDictionaries.Add(resourceDictionary);
                _resourceLoaded = true;
            }
            catch
            {
            }
        }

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
            return new VirtualCodeSetNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinVirtualCodeSetNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new VirtualCodeSetNodeStatement((VirtualCodeSetNode)elementNode);
            }
            else
            {
                return null;
            }
        }

        public string GetDisplayName()
        {
            return "[工位] 虚拟码设置节点 V1.2".ToLanguage();
        }

        public object GetIcon()
        {
            LoadResource();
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
            return 0;
        }

        public Type GetNodeType()
        {
            return typeof(VirtualCodeSetNode);
        }

        public string GetTypeName()
        {
            return VirtualCodeSetNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is VirtualCodeSetNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = elementNode;
            panel.ShowProperty();

        }
    }
}

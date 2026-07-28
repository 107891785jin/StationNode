using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.FlowTools.LogElementNode.Models;
using Samsun.SGamma.FlowTools.LogElementNode.ViewModels;
using Samsun.SGamma.FlowTools.LogElementNode.Views;
using Samsun.SGamma.ImageControl;
using Samsun.SGamma.Language;
using Samsun.SGamma.SDK;
using System.Windows;
using System.Windows.Media;

namespace Samsun.SGamma.FlowTools.LogElementNode.Core
{
    /// <summary>
    /// 耗时日志节点工厂，通过 IElementFactoryInterface 约定式自动发现注册
    /// </summary>
    public class TimingLogNodeFactory : IElementFactoryInterface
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
            return new TimingLogNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinTimingNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new TimingLogNodeStatement((TimingLogNode)elementNode);
            }
            else
            {
                return null;
            }
        }

        public string GetDisplayName()
        {
            return "[工位] 耗时节点 V1.2".ToLanguage();
        }

        public object GetIcon()
        {
            LoadResource();
            return ResourceHelper.GetResource<DrawingImage>("Image_TimingLog");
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
            return typeof(TimingLogNode);
        }

        public string GetTypeName()
        {
            return TimingLogNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is TimingLogNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = new TimingLogNode();
            panel.ShowProperty();
        }
    }
}

using HandyControl.Tools;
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
    /// 需修改整个项目的名称，查询TestNode后整个切换成自己节点的名称
    /// </summary>
    public class PorcessLogNodeFactory : IElementFactoryInterface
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
            return new PorcessLogNode();
        }

        public IElementPropertyPanel CreateElementPropertyPanel()
        {
            return new WinProcessNode();
        }

        public IStatement? CreateStatement(AElementNode elementNode, Dictionary<string, ElementOutputInfo> elementOutputInfos)
        {
            if (IsElementNode(elementNode))
            {
                return new PorcessLogNodeStatement((PorcessLogNode)elementNode);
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
            return "流程节点 V1.1".ToLanguage();
        }
        /// <summary>
        /// 需修改，改成需要的节点图标
        /// </summary>
        /// <returns></returns>
        public object GetIcon()
        {
            LoadResource();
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
            return null;
        }



        public int GetIndex()
        {
            return 0;
        }

        public Type GetNodeType()
        {
            return typeof(PorcessLogNode);
        }

        public string GetTypeName()
        {
            return PorcessLogNode.StrNodeType;
        }

        public bool IsElementNode(AElementNode node)
        {
            return node is PorcessLogNode;
        }

        public void ShowPropertyPanel(AElementNode elementNode)
        {
            var panel = CreateElementPropertyPanel();
            panel.ElementNode = new PorcessLogNode();
            panel.ShowProperty();
        }
    }
}

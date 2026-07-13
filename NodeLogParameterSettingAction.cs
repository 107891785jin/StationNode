//using HandyControl.Tools;
//using Samsun.SGamma.FlowTools.LogElementNode.Views;
//using Samsun.SGamma.Language;
//using Samsun.SGamma.SDK;
//using System.Collections.Generic;
//using System.Windows.Media;

//namespace Samsun.SGamma.FlowTools.LogElementNode
//{
//    /// <summary>
//    /// 日志参数设置入口，实现 ISettingAction 接口
//    /// 在系统设置菜单中注册「日志参数」项
//    /// </summary>
//    internal class NodeLogParameterSettingAction : ISettingAction
//    {
//        public string Name => "LogParameterSetting";

//        public List<SettingMenuItem> GetMenuItems()
//        {
//            var menuItems = new List<SettingMenuItem>();
//            menuItems.Add(new SettingMenuItem
//            {
//                Header = "日志参数".ToLanguage(),
//                Icon = ResourceHelper.GetResource<Geometry>("Icon_NodeTools"),
//                Image = ResourceHelper.GetResource<DrawingImage>("Image_NodeTools"),
//                ParentHeader = "系统设置",
//                Tag = null,
//                CreateSettingControl = CreateLogParamControl
//            });

//            return menuItems;
//        }

//        private System.Windows.Controls.Control CreateLogParamControl()
//        {
//            return new LogParamView();
//        }
//    }
//}

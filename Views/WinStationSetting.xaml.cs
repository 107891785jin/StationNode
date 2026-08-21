using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System;
using System.Windows;
using System.Windows.Input;

namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 统一参数设置窗体：包含工位参数管理和日志参数配置
    /// </summary>
    public partial class WinStationSetting : Window
    {
        private WinStationSettingVM VM { get; set; }

        public WinStationSetting()
        {
            InitializeComponent();

            Title = $"工位设置 {NodeVersionInfo.NodeVersion}";

            VM = DataContext as WinStationSettingVM;
            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Owner = null;
            DataContext = null;
            VM = null;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // 加载日志参数
            VM.LoadLogParamsFromModel(StartUp.ParamModel);

            // 加载工位配置（从 IConfig 读取 JSON）
            LoadStationConfigs();
        }

        /// <summary>
        /// 从 IConfig 加载工位配置（JSON 序列化）
        /// </summary>
        private void LoadStationConfigs()
        {
            try
            {
                var config = ContainerBuilderHelper.Resolve<IConfig>();
                if (config == null)
                    return;

                string json = config.ReadConfig("工位参数", "工位配置", "");
                if (string.IsNullOrWhiteSpace(json))
                    return;

                var stations = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.List<StationConfigDto>>(json);
                if (stations == null)
                    return;

                VM.Stations.Clear();
                foreach (var s in stations)
                {
                    VM.Stations.Add(new StationInfo
                    {
                        Name = s.Name ?? string.Empty,
                        ProductCount = s.ProductCount < 1 ? 1 : s.ProductCount,
                        DetectionCount = s.DetectionCount < 1 ? 1 : s.DetectionCount
                    });
                }
                VM.RefreshIndices();
            }
            catch (Exception ex)
            {
                LogHelper.Error("加载工位配置失败", ex);
            }
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 1. 保存日志参数到全局模型
                VM.SaveLogParamsToModel(StartUp.ParamModel);

                // 2. 持久化日志参数到 IConfig
                SaveLogParamsToConfig();

                // 3. 持久化工位配置到 IConfig（不执行变量增删/流程补全）
                SaveStationConfigs();

                TipExtension.Success("保存成功！");
                Close();
            }
            catch (Exception ex)
            {
                LogHelper.Error("保存参数设置异常", ex);
                TipExtension.Error("保存异常：" + ex.Message);
            }
        }

        private void BtnUpdate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 1. 保存日志参数到全局模型
                VM.SaveLogParamsToModel(StartUp.ParamModel);

                // 2. 持久化日志参数到 IConfig
                SaveLogParamsToConfig();

                // 3. 持久化工位配置到 IConfig
                SaveStationConfigs();

                // 4. 执行工位参数更新（增删全局变量、队列组、流程补全）
                var stations = VM.ParseStationConfigs();
                if (stations.Count > 0)
                {
                    string result = StationParameterService.ApplyStationParameters(stations);
                    LogHelper.Info($"工位参数更新: {result}");
                    TipExtension.Success($"更新成功！{result}");
                }
                else
                {
                    TipExtension.Warning("未配置工位，无需更新");
                }

                Close();
            }
            catch (Exception ex)
            {
                LogHelper.Error("更新参数设置异常", ex);
                TipExtension.Error("更新异常：" + ex.Message);
            }
        }

        private void BtnOpenLogDir_Click(object sender, RoutedEventArgs e)
        {
            LogElementNodeHelper.OpenLogDirectory();
        }

        /// <summary>
        /// 持久化日志参数到 IConfig
        /// </summary>
        private void SaveLogParamsToConfig()
        {
            var config = ContainerBuilderHelper.Resolve<IConfig>();
            if (config == null)
                return;

            var model = StartUp.ParamModel;
            config.WriteConfig("日志参数", "流程日志启用", model.ProcessLogEnabled);
            config.WriteConfig("日志参数", "检测日志启用", model.DetectionLogEnabled);
            config.WriteConfig("日志参数", "耗时日志启用", model.TimingLogEnabled);
            config.WriteConfig("日志参数", "调试日志启用", model.DebugLogEnabled);
            config.WriteConfig("日志参数", "调试异步写入", model.DebugAsyncWrite);
            config.WriteConfig("日志参数", "汇总超时(毫秒)", model.SummaryTimeout);
            config.WriteConfig("日志参数", "Mes超时(毫秒)", model.MesTimeout);
            config.WriteConfig("日志参数", "分档超时(毫秒)", model.GradeTimeout);
            config.WriteConfig("日志参数", "输出超时(毫秒)", model.OutputTimeout);
            config.WriteConfig("日志参数", "触发监控启用", model.TriggerMonitorEnabled);
            config.WriteConfig("日志参数", "触发监控轮次", model.TriggerMonitorTotalRounds);
            config.WriteConfig("日志参数", "触发监控阈值", model.TriggerMonitorExceptionThreshold);
            config.WriteConfig("日志参数", "耗时打印阈值(ms)", model.TimingThresholdMs);
            config.WriteConfig("日志参数", "耗时统计间隔(次)", model.TimingStatisticsInterval);
        }

        /// <summary>
        /// 持久化工位配置到 IConfig（JSON 序列化）
        /// </summary>
        private void SaveStationConfigs()
        {
            var config = ContainerBuilderHelper.Resolve<IConfig>();
            if (config == null)
                return;

            var stations = VM.ParseStationConfigs();
            var dtoList = new System.Collections.Generic.List<StationConfigDto>();
            foreach (var s in stations)
            {
                dtoList.Add(new StationConfigDto { Name = s.Name, ProductCount = s.ProductCount, DetectionCount = s.DetectionCount });
            }

            string json = System.Text.Json.JsonSerializer.Serialize(dtoList);
            config.WriteConfig("工位参数", "工位配置", json);
        }

        /// <summary>
        /// 工位配置 DTO（用于 JSON 序列化）
        /// </summary>
        private class StationConfigDto
        {
            public string Name { get; set; }
            public int ProductCount { get; set; }
            public int DetectionCount { get; set; }
        }
    }
}

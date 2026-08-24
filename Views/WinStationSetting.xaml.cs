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

            // 设备列表由窗体加载时统一填充
            VM.DeviceList = DeviceDriverHelper.GetDeviceNames();

            // 加载"参数"界面工位设备配置：先读取当前工位（全局变量解析），再读取已保存的设备映射
            VM.LoadStationDevices();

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
                var config = SdkServices.Config;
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

                // 4. 持久化工位设备映射到 IConfig（供信号交互节点运行时读取）
                SaveDeviceConfigs();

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
                //// 1. 保存日志参数到全局模型
                //VM.SaveLogParamsToModel(StartUp.ParamModel);

                //// 2. 持久化日志参数到 IConfig
                //SaveLogParamsToConfig();

                // 3. 执行工位参数更新（新增逻辑：不删除已有变量/队列，仅对新增工位添加参数与流程）
                var stations = VM.ParseStationConfigs();
                if (stations.Count > 0)
                {
                    // 更新前先持久化工位设备映射（更新完成后工位配置会被清理，设备需保留供运行时读取）
                    SaveDeviceConfigs();

                    string result = StationParameterService.ApplyStationParameters(stations);
                    LogHelper.Info($"工位参数更新: {result}");
                    TipExtension.Success($"更新成功！{result}");

                    // 更新完成后不再保留工位参数配置
                    ClearStationConfigs();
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

        /// <summary>
        /// 持久化工位设备与信号监控延时映射到 IConfig（独立于工位配置，更新清理工位配置后仍保留）
        /// 数据来源："参数"界面工位设备配置（StationDevices）
        /// </summary>
        private void SaveDeviceConfigs()
        {
            var devices = VM.CollectStationDevices();
            if (devices.Count > 0)
                StationDeviceHelper.SaveDevices(devices);

            var monitorTimes = VM.CollectStationMonitorTimes();
            if (monitorTimes.Count > 0)
                StationDeviceHelper.SaveMonitorTimes(monitorTimes);
        }

        /// <summary>
        /// 清理工位参数配置：更新完成后不再保留
        /// </summary>
        private void ClearStationConfigs()
        {
            var config = SdkServices.Config;
            if (config != null)
                config.WriteConfig("工位参数", "工位配置", "");

            VM.Stations.Clear();
            VM.RefreshIndices();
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
            var config = SdkServices.Config;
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
        }

        /// <summary>
        /// 持久化工位配置到 IConfig（JSON 序列化）
        /// </summary>
        private void SaveStationConfigs()
        {
            var config = SdkServices.Config;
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

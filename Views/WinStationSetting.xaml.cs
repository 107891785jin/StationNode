using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.BackgroundThread;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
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

            // 加载"参数"界面工位设备配置：任务名(taskname)为工位来源，再读取已保存的设备映射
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

                var stations = JsonSerializer.Deserialize<List<StationConfigDto>>(json);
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
                // 0. 强制提交工位设备配置 DataGrid 中未完成的单元格编辑，确保编辑值已写入绑定源
                CommitDeviceGridEdits();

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
                // 1. 保存日志参数到全局模型（含检测日志开关跟随流程日志总开关，确保运行时读取的开关与界面一致）
                //VM.SaveLogParamsToModel(StartUp.ParamModel);

                // 2. 持久化日志参数到 IConfig
                //SaveLogParamsToConfig();

                // 3. 执行工位参数更新（新增逻辑：不删除已有变量/队列，仅对新增工位添加参数与流程）
                // 先提交工位管理表未完成的单元格编辑，确保产品数/检测数已写入绑定源后再解析
                CommitDeviceGridEdits();

                var stations = VM.ParseStationConfigs();

                bool hasChanges = false;
                string result = string.Empty;

                if (stations.Count > 0)
                {
                    // 持久化设备映射（更新完成后工位配置会被清理，设备需保留供运行时读取）
                    SaveDeviceConfigs();

                    (hasChanges, result) = StationParameterService.ApplyStationParameters(stations);
                    LogHelper.Info($"工位参数更新: {result}");
                    TipExtension.Success($"更新成功！{result}");

                    // 更新完成后不再保留工位参数配置
                    ClearStationConfigs();
                }
                else
                {
                    TipExtension.Warning("未配置工位，无需更新");
                }

                // 仅在确有变更时启动一次流程刷新，避免无变化（仅保存）时也触发运行副作用
                if (hasChanges)
                {
                    // 刷新主流程设计器流程列表：模拟“切换到其他界面再切回”，让新增/复制的流程立刻显示
                    RefreshWorkflowDesignerList();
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
        /// 刷新主界面流程设计器的流程列表。
        /// 主程序只有在从其他界面切换回流程设计面板时才重新加载流程树，
        /// 这里模拟“切到运行面板再切回流程设计面板”的动作来触发刷新，
        /// 使新增/复制的流程能立即出现在流程列表中。
        /// </summary>
        private void RefreshWorkflowDesignerList()
        {
            try
            {
                var mainWin = SdkServices.SGammaMainWin;
                if (mainWin == null)
                    return;

                // 先切到运行面板，再从流程设计面板切回，强制触发流程列表重新加载
                mainWin.ShowRunPanel();

                mainWin.ShowWorkflowDesignPanel();

            }
            catch (Exception ex)
            {
                LogHelper.Error("刷新流程列表失败", ex);
            }
        }

        /// <summary>
        /// 强制提交工位设置窗体中各 DataGrid 中尚未提交的单元格/行编辑，
        /// 确保产品数/检测数/设备/延时在读取绑定源之前已写入 DataContext 对象
        /// </summary>
        private void CommitDeviceGridEdits()
        {
            try
            {
                if (DeviceConfigGrid != null)
                {
                    DeviceConfigGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                    DeviceConfigGrid.CommitEdit(DataGridEditingUnit.Row, true);
                }

                if (StationParamGrid != null)
                {
                    StationParamGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                    StationParamGrid.CommitEdit(DataGridEditingUnit.Row, true);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("提交工位编辑失败", ex);
            }
        }

        /// <summary>
        /// 持久化工位设备与信号监控延时到 IConfig（以任务 id 为 key）
        /// 数据来源："参数"界面工位设备配置（StationDevices）
        /// </summary>
        private void SaveDeviceConfigs()
        {
            var records = VM.CollectStationDevices();
            if (records.Count > 0)
                StationDeviceHelper.SaveRecords(records);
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
        /// 持久化日志参数到 IConfig（委托给 LogParamModel.WriteTo，键名集中在 LogParamKeys）
        /// </summary>
        private void SaveLogParamsToConfig()
        {
            var config = SdkServices.Config;
            if (config == null)
                return;

            StartUp.ParamModel?.WriteTo(config);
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
            var dtoList = new List<StationConfigDto>();
            foreach (var s in stations)
            {
                dtoList.Add(new StationConfigDto { Name = s.Name, ProductCount = s.ProductCount, DetectionCount = s.DetectionCount });
            }

            string json = JsonSerializer.Serialize(dtoList);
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

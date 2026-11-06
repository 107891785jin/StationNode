using HandyControl.Tools;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.StationNode.ViewModels;
using Samsun.SGamma.SDK;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Samsun.SGamma.StationNode.Compatibility;
using Samsun.SGamma.Language;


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

            RefreshUITexts();
            LocalizationManager.CultureChanged += OnCultureChanged;

            VM = DataContext as WinStationSettingVM;
            Loaded += OnLoaded;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Unloaded += OnUnloaded;
        }

        /// <summary>
        /// 刷新界面文字（构造时与语言切换回调共用）：标题/页签/区块标题/字段标签/表头统一取 NodeNames（每次访问实时翻译）。
        /// </summary>
        private void RefreshUITexts()
        {
            Title = $"{NodeNames.StationParam} {NodeVersionInfo.NodeVersion}";
            ApplyLocalizedText();
        }

        /// <summary>
        /// 界面静态文字语言适配：页签/区块标题/字段标签/表头统一走 ToLanguage()，随语言字典切换。
        /// </summary>
        private void ApplyLocalizedText()
        {
            TitleText.Text = NodeNames.StationParam;
            TabParam.Header = NodeNames.TabParameter;
            TabDoc.Header = NodeNames.TabDoc;

            TxtLogSwitchTitle.Text = NodeNames.LogSwitchTitle;
            ChkProcessLog.Content = NodeNames.ProcessLogSwitch;
            ChkTimingLog.Content = NodeNames.TimingLogSwitch;
            ChkDebugLog.Content = NodeNames.DebugLogSwitch;
            BtnLogDir.Content = NodeNames.OpenLogDir;

            TxtTimeoutTitle.Text = NodeNames.TimeoutSectionTitle;
            TxtSummaryTimeout.Text = NodeNames.SummaryTimeoutText;
            TxtMesTimeout.Text = NodeNames.MesTimeoutText;
            TxtGradeTimeout.Text = NodeNames.GradeTimeoutText;
            TxtOutputTimeout.Text = NodeNames.OutputTimeoutText;

            TxtMonitorTitle.Text = NodeNames.TriggerMonitorTitle;
            ChkMonitorEnable.Content = NodeNames.Enable;
            TxtMonitorRounds.Text = NodeNames.MonitorRounds;
            TxtMonitorThreshold.Text = NodeNames.MonitorThreshold;

            TxtDeviceCfgTitle.Text = NodeNames.DeviceConfigTitle;
            TxtDeviceTip.Text = NodeNames.DeviceConfigTip;
            ColDevIndex.Header = NodeNames.IndexColumn;
            ColDevName.Header = NodeNames.StationNameColumn;
            ColDevType.Header = NodeNames.TypeColumn;
            ColDevDevice.Header = NodeNames.DeviceColumn;
            ColDevMonitor.Header = NodeNames.SignalMonitorColumn;
            ColDevMutual.Header = NodeNames.MutualFlowColumn;
            ColDevTimeout.Header = NodeNames.StageTimeoutColumn;
            BtnCancel.Content = NodeNames.Cancel;
            BtnSave.Content = NodeNames.Save;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            LocalizationManager.CultureChanged -= OnCultureChanged;

            Owner = null;
            DataContext = null;
            VM = null;
        }

        /// <summary>
        /// 语言切换回调：就地刷新全部界面文字。宿主逐个调用订阅者且各自捕获异常，本处理器异常不影响其他订阅者。
        /// </summary>
        private void OnCultureChanged(object sender, EventArgs e)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null)
                return;

            if (dispatcher.CheckAccess())
            {
                RefreshUITexts();
            }
            else
            {
                dispatcher.Invoke(RefreshUITexts);
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // 首次显示时再刷一次界面文字，覆盖"构造→显示"之间发生的语言切换
            RefreshUITexts();

            // 加载日志参数
            VM.LoadLogParamsFromModel(StartUp.ParamModel);

            // 设备列表由窗体加载时统一填充
            VM.DeviceList = DeviceDriverHelper.GetDeviceNames();

            // MQ 互斥流程下拉候选（项目已有工位）
            try
            {
                var existing = StationParameterService.GetStationsWithProcesses();
                if (existing != null)
                {
                    foreach (var s in existing)
                    {
                        if (!VM.ExistingStationOptions.Contains(s))
                            VM.ExistingStationOptions.Add(s);
                    }
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error("加载已有工位列表失败", ex);
            }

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

                // 5. 持久化工位 MQ 配置（类型/阶段/超时）到 IConfig
                SaveMqConfigs();

                TipExtension.Success("保存成功！");
                Close();
            }
            catch (Exception ex)
            {
                LogHelper.Error("保存参数设置异常", ex);
                TipExtension.Error("保存异常：" + ex.Message);
            }
        }

        /// <summary>
        /// 刷新主界面流程设计器的流程列表。
        /// 主程序只有在从其他界面切换回流程设计面板时才重新加载流程树，
        /// 通过"切到运行面板再切回流程设计面板"的动作来触发刷新，
        /// 使新增/复制的流程能立即出现在流程列表中。
        /// 刷新动作统一封装在 <see cref="CompositionRoot.WorkflowUiRefresher"/>。
        /// </summary>
        private void RefreshWorkflowDesignerList()
        {
            try
            {
                CompositionRoot.WorkflowUiRefresher.Refresh();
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
        /// 持久化工位 MQ 配置（类型/互斥流程/超时）到 IConfig
        /// 数据来源："参数"界面工位设备配置中的 MQ 行
        /// </summary>
        private void SaveMqConfigs()
        {
            StationMqHelper.SaveRecords(VM.CollectMqConfigs());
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

            var model = StartUp.ParamModel;
            if (model == null)
                return;

            model.WriteTo(config);

            // 同步运行内存，使流程日志开关保存后立即生效（无需重启程序）
            model.ProcessLogEnabled = VM.ProcessLogEnabled;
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

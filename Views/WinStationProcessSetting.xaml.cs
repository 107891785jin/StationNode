using Samsun.SGamma.Common;
using Samsun.SGamma.Common.UI.Extensions;
using Samsun.SGamma.Common.UI.Helpers;
using Samsun.SGamma.StationNode.Bootstrap;
using Samsun.SGamma.StationNode.Helpers;
using Samsun.SGamma.StationNode.ViewModels;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Samsun.SGamma.StationNode.Compatibility;
using Samsun.SGamma.StationNode.Models;
using Samsun.SGamma.Language;


namespace Samsun.SGamma.StationNode.Views
{
    /// <summary>
    /// 工位设置窗体：工位管理（新增/删除/产品数/检测数）+ 已有工位 + 模板工位。
    /// 底部仅 添加/取消；点"添加"保存模板工位，仅添加新增工位（已有工位仅提示跳过）。
    /// </summary>
    public partial class WinStationProcessSetting : Window
    {
        private WinStationSettingVM VM { get; set; }

        public WinStationProcessSetting()
        {
            InitializeComponent();

            RefreshUITexts();
            LocalizationManager.CultureChanged += OnCultureChanged;

            VM = DataContext as WinStationSettingVM;
            Loaded += OnLoaded;
            // 回车默认执行"添加"，退出当前单元格编辑时例外（此时回车先提交单元格）；
            // Esc 关闭窗口。
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Close();
                }
                else if (e.Key == Key.Enter && !IsEditingRow())
                {
                    e.Handled = true;
                    BtnUpdate_Click(s, e);
                }
            };
            Unloaded += OnUnloaded;
        }

        /// <summary>
        /// 界面静态文字语言适配：区块标题/按钮/表头/模板提示统一走 ToLanguage()。
        /// </summary>
        private void ApplyLocalizedText()
        {
            TxtTemplateTitle.Text = NodeNames.TemplateStation;
            TxtTemplateDesc.Text = NodeNames.TemplateDesc;
            TxtMgmtTitle.Text = NodeNames.StationManage;
            AddStationButton.Content = NodeNames.Add;
            BtnDeleteStations.Content = NodeNames.Delete;
            ColIndex.Header = NodeNames.IndexColumn;
            ColName.Header = NodeNames.StationNameColumn;
            ColProduct.Header = NodeNames.ProductCountColumn;
            ColDetect.Header = NodeNames.DetectionCountColumn;
            TxtGridDesc.Text = NodeNames.StationGridDesc;
            BtnCancel.Content = NodeNames.Cancel;
            BtnConfirmAdd.Content = NodeNames.AddConfirm;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            LocalizationManager.CultureChanged -= OnCultureChanged;

            Owner = null;
            DataContext = null;
            VM = null;
        }

        /// <summary>
        /// 刷新界面文字（构造时与语言切换回调共用）：标题/区块标题/按钮/表头统一取 NodeNames（每次访问实时翻译）。
        /// </summary>
        private void RefreshUITexts()
        {
            Title = $"{NodeNames.StationSetting} {NodeVersionInfo.NodeVersion}";
            ApplyLocalizedText();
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

            // 已有工位（紧凑文本展示）
            var stations = StationParameterService.GetStationsWithProcesses();
            ExistingStationText.Text = stations.Count == 0
                ? "（暂无已有工位）"
                : string.Join("、", stations);

            // 阶段工位下拉候选（已有工位 + 当前表格工位）
            VM?.ExistingStationOptions.Clear();
            foreach (var s in stations)
            {
                if (!VM.ExistingStationOptions.Contains(s))
                    VM.ExistingStationOptions.Add(s);
            }

            // 模板工位下拉
            foreach (var s in stations)
                TemplateComboBox.Items.Add(s);
            var savedOrAuto = StationParameterService.ReadSavedTemplateStation()
                           ?? StationParameterService.FindFirstFullTemplateStation();
            if (!string.IsNullOrEmpty(savedOrAuto) && TemplateComboBox.Items.Contains(savedOrAuto))
                TemplateComboBox.SelectedItem = savedOrAuto;
            else if (TemplateComboBox.Items.Count > 0)
                TemplateComboBox.SelectedIndex = 0;
        }

        private void OnDragWindow(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        /// <summary>
        /// 新增一行工位：加行后移出焦点，避免回车再次触发"新增"，使回车默认落到"添加"。
        /// </summary>
        private void BtnAddStation_Click(object sender, RoutedEventArgs e)
        {
            VM?.AddStation();
            Keyboard.ClearFocus();
        }

        /// <summary>
        /// 是否正处于 DataGrid 单元格/行编辑中（此时回车应提交编辑而非触发"添加"）
        /// </summary>
        private bool IsEditingRow()
        {
            return StationGrid?.CurrentItem != null && StationGrid.CurrentCell.IsValid && StationGrid.IsKeyboardFocusWithin;
        }

        /// <summary>
        /// 工位设置"添加"：保存当前模板工位；对工位列表去重——已有流程的工位仅提示跳过，
        /// 只添加真正新增的工位，不影响其他工位的添加。
        /// </summary>
        private void BtnUpdate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 1. 保存当前模板工位记录
                string template = TemplateComboBox.SelectedItem as string;
                StationParameterService.SaveTemplateStation(template);

                // 2. 提交工位管理表未完成编辑并解析
                StationGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                StationGrid.CommitEdit(DataGridEditingUnit.Row, true);
                var allStations = VM.ParseStationConfigs();

                // 3. 已有工位比对：仅跳过已有流程的工位，其余正常添加
                var existingNames = new HashSet<string>(
                    StationParameterService.GetStationsWithProcesses(), System.StringComparer.OrdinalIgnoreCase);
                var toAdd = allStations.Where(s => !existingNames.Contains(s.Name.Trim())).ToList();
                var skipped = allStations.Where(s => existingNames.Contains(s.Name.Trim()))
                                         .Select(s => s.Name.Trim()).ToList();

                if (toAdd.Count == 0)
                {
                    string msg = skipped.Count > 0
                        ? $"已有工位不进行添加：{string.Join("、", skipped)}"
                        : "未配置新增工位，无需添加";
                    TipExtension.Warning(msg);
                    Close();
                    return;
                }

                // 4. 仅对新增工位应用工位参数（模板为空时由服务自动识别首个全包含 开始/结束/检测 的工位）
                var (hasChanges, result) = StationParameterService.ApplyStationParameters(toAdd, template);
                LogHelper.Info($"工位设置添加: {result}");

                if (skipped.Count > 0)
                    TipExtension.Warning($"新增成功！{result}（已有工位不进行添加：{string.Join("、", skipped)}）");
                else
                    TipExtension.Success($"添加成功！{result}");

                if (hasChanges)
                    RefreshWorkflowDesignerList();

                Close();
            }
            catch (System.Exception ex)
            {
                LogHelper.Error("工位设置添加异常", ex);
                TipExtension.Error("添加异常：" + ex.Message);
            }
        }

        private void RefreshWorkflowDesignerList()
        {
            try
            {
                CompositionRoot.WorkflowUiRefresher.Refresh();
            }
            catch (System.Exception ex)
            {
                LogHelper.Error("刷新流程列表失败", ex);
            }
        }
    }
}
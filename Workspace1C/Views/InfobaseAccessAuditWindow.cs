#if WINDOWS
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Окно «Аудит паролей и входов» (пункт 1 бесплатной редакции, Windows/WPF):
    /// читающий аудит пользователей отмеченных баз (без пароля, администраторы,
    /// доступные из списка выбора, отключённые, давно не входившие), фильтры, сводка
    /// и экспорт CSV. Логика — в <see cref="InfobaseAccessAuditViewModel"/>.
    /// </summary>
    public sealed class InfobaseAccessAuditWindow : Window
    {
        private readonly InfobaseAccessAuditViewModel _vm;

        public InfobaseAccessAuditWindow(InfobaseAccessAuditViewModel vm)
        {
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;
            WpfUi.SetupWindow(this, "AccessAudit.Title", 1200, 760);

            var root = new Grid { Margin = new Thickness(16) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.7, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---- Слева: базы ----
            var left = WpfUi.Rows(0, 0, -1, 0);
            left.Children.Add(WpfUi.Section("AccessAudit.Bases"));
            var searchRow = WpfUi.Wrap(WpfUi.Label("Extensions.Search"),
                WpfUi.BoundTextBox(nameof(InfobaseAccessAuditViewModel.SearchText), 180),
                WpfUi.Button("Extensions.CheckAll", (_, _) => _vm.SetAllChecked(true), 90),
                WpfUi.Button("Extensions.UncheckAll", (_, _) => _vm.SetAllChecked(false), 90));
            WpfUi.Place(left, searchRow, 1);
            var bases = WpfUi.Grid(_vm.Targets);
            bases.Columns.Add(WpfUi.CheckColumn(nameof(ExtensionTargetRow.IsChecked)));
            bases.Columns.Add(WpfUi.Column("Extensions.ColBase", nameof(ExtensionTargetRow.Name), new DataGridLength(2, DataGridLengthUnitType.Star)));
            bases.Columns.Add(WpfUi.Column("Extensions.ColStatus", nameof(ExtensionTargetRow.Status), new DataGridLength(1, DataGridLengthUnitType.Star)));
            WpfUi.Place(left, bases, 2);
            WpfUi.Place(left, WpfUi.BoundText(nameof(InfobaseAccessAuditViewModel.CheckedSummary)), 3);
            WpfUi.Place(root, left, 0, 0);

            // ---- Справа: параметры, фильтры, результаты ----
            var right = WpfUi.Rows(0, 0, 0, -1, 0, -0.5);
            var hint = WpfUi.BoundText(nameof(InfobaseAccessAuditViewModel.PlatformHint), 11);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 8);
            WpfUi.Place(right, hint, 0);

            var optionsPanel = new StackPanel();
            optionsPanel.Children.Add(WpfUi.Section("AccessAudit.OptionsSection"));
            optionsPanel.Children.Add(WpfUi.Wrap(
                WpfUi.BoundCheckBox("AccessAudit.CheckPasswordless", nameof(InfobaseAccessAuditViewModel.CheckPasswordless)),
                WpfUi.BoundCheckBox("AccessAudit.CheckAdministrators", nameof(InfobaseAccessAuditViewModel.CheckAdministrators)),
                WpfUi.BoundCheckBox("AccessAudit.CheckVisibleInList", nameof(InfobaseAccessAuditViewModel.CheckVisibleInList)),
                WpfUi.BoundCheckBox("AccessAudit.CheckDisabled", nameof(InfobaseAccessAuditViewModel.CheckDisabled)),
                WpfUi.BoundCheckBox("AccessAudit.CheckStaleLogin", nameof(InfobaseAccessAuditViewModel.CheckStaleLogin))));
            optionsPanel.Children.Add(WpfUi.Wrap(
                WpfUi.Label("AccessAudit.StaleDays"),
                WpfUi.BoundTextBox(nameof(InfobaseAccessAuditViewModel.StaleDaysText), 70),
                WpfUi.Label("AccessAudit.AdminRoles"),
                WpfUi.BoundTextBox(nameof(InfobaseAccessAuditViewModel.AdminRolesText), 380)));
            WpfUi.Place(right, WpfUi.Card(optionsPanel), 1);

            var filters = WpfUi.Wrap(
                WpfUi.Label("AccessAudit.FilterSeverity"),
                WpfUi.BoundCombo(_vm.SeverityFilterOptions, nameof(InfobaseAccessAuditViewModel.SeverityFilterIndex), 130),
                WpfUi.Label("AccessAudit.FilterCategory"),
                WpfUi.BoundCombo(_vm.CategoryFilterOptions, nameof(InfobaseAccessAuditViewModel.CategoryFilterIndex), 170),
                WpfUi.Label("AccessAudit.FilterBase"),
                WpfUi.BoundCombo(_vm.BaseFilterOptions, nameof(InfobaseAccessAuditViewModel.BaseFilterIndex), 220),
                WpfUi.Label("AccessAudit.FilterUser"),
                WpfUi.BoundTextBox(nameof(InfobaseAccessAuditViewModel.SearchText), 160));
            WpfUi.Place(right, filters, 2);

            var findingsPanel = WpfUi.Rows(0, -1, 0, 0);
            findingsPanel.Children.Add(WpfUi.Section("AccessAudit.FindingsSection"));
            var grid = WpfUi.Grid(_vm.Findings);
            grid.Columns.Add(WpfUi.Column("AccessAudit.ColBase", nameof(AccessAuditRow.InfobaseName), new DataGridLength(1.4, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("AccessAudit.ColUser", nameof(AccessAuditRow.UserName), new DataGridLength(1.2, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("AccessAudit.ColFullName", nameof(AccessAuditRow.FullName), new DataGridLength(1.4, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("AccessAudit.ColCategory", nameof(AccessAuditRow.CategoryText), new DataGridLength(1, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("AccessAudit.ColSeverity", nameof(AccessAuditRow.SeverityText), new DataGridLength(0.8, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("AccessAudit.ColDetail", nameof(AccessAuditRow.DetailText), new DataGridLength(2, DataGridLengthUnitType.Star)));
            WpfUi.Place(findingsPanel, grid, 1);
            WpfUi.Place(findingsPanel, WpfUi.BoundText(nameof(InfobaseAccessAuditViewModel.SummaryText), 12, secondary: false), 2);
            // Оговорка «проверка не выполнена» (журнал недоступен) — только когда есть такие базы.
            var skipped = WpfUi.BoundText(nameof(InfobaseAccessAuditViewModel.StaleSkippedText), 11, secondary: false);
            skipped.TextWrapping = TextWrapping.Wrap;
            skipped.SetBinding(UIElement.VisibilityProperty,
                new Binding(nameof(InfobaseAccessAuditViewModel.HasStaleSkipped))
                {
                    Converter = new BooleanToVisibilityConverter()
                });
            WpfUi.Place(findingsPanel, skipped, 3);
            WpfUi.Place(right, findingsPanel, 3);

            WpfUi.Place(right, WpfUi.ReadOnlyText(nameof(InfobaseAccessAuditViewModel.LogText)), 5);
            WpfUi.Place(root, right, 0, 2);

            // ---- Низ ----
            var run = WpfUi.Button("AccessAudit.Run", async (_, _) => await _vm.RunAsync(), 200, accent: true);
            run.SetBinding(IsEnabledProperty, new Binding(nameof(InfobaseAccessAuditViewModel.CanRun)));
            var export = WpfUi.Button("AccessAudit.ExportCsv", (_, _) => OnExport(), 160);
            export.SetBinding(IsEnabledProperty, new Binding(nameof(InfobaseAccessAuditViewModel.HasReportData)));
            var cancel = WpfUi.Button("Common.Cancel", (_, _) => _vm.Cancel(), 110);
            cancel.SetBinding(IsEnabledProperty, new Binding(nameof(InfobaseAccessAuditViewModel.IsBusy)));
            var close = WpfUi.Button("Common.Close", (_, _) => Close(), 110);
            close.IsCancel = true;
            var bottom = WpfUi.ButtonRow(run, export, cancel, close);
            bottom.HorizontalAlignment = HorizontalAlignment.Right;
            bottom.Margin = new Thickness(0, 12, 0, 0);
            WpfUi.Place(root, bottom, 1, 0, 3);

            Content = root;
            Closed += (_, _) => _vm.Cancel();
        }

        private static IDialogService Dialogs => AppServices.GetRequiredService<IDialogService>();

        private void OnExport()
        {
            var title = LocalizationManager.T("AccessAudit.ExportTitle");
            var fileName = $"access-audit-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
            var path = Dialogs.SaveFileDialog(title, fileName, LocalizationManager.T("AccessAudit.CsvFilter"));
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                _vm.ExportCsv(path);
                Dialogs.ShowInfo(string.Format(LocalizationManager.T("AccessAudit.ExportDone"), path), Title);
            }
            catch (Exception ex)
            {
                Dialogs.ShowWarning(string.Format(LocalizationManager.T("AccessAudit.ExportFailed"), ex.Message), Title);
            }
        }
    }
}
#endif

#if LINUX
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Окно «Аудит паролей и входов» (пункт 1 бесплатной редакции, Avalonia/Linux) —
    /// пара WPF-окна. COM-коннектора 1С на Linux нет, поэтому подсказка объясняет
    /// ограничение, а кнопка запуска недоступна.
    /// </summary>
    public sealed class InfobaseAccessAuditWindow : ModalWindowBase
    {
        private static readonly double[] FindingColumns = { -1.4, -1.2, -1.4, -1, -0.8, -2 };

        private readonly InfobaseAccessAuditViewModel _vm;

        public InfobaseAccessAuditWindow(InfobaseAccessAuditViewModel vm)
        {
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;
            Title = LocalizationManager.T("AccessAudit.Title");
            Width = 1200;
            Height = 760;
            MinWidth = 960;
            MinHeight = 600;
            FontSize = 13;
            CanResize = true;

            var root = new Grid
            {
                Margin = new Thickness(16),
                ColumnDefinitions = AvaloniaUi.Columns(-0.7, 16, -1.6),
                RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
            };

            // ---- Слева: базы ----
            var left = AvaloniaUi.Rows(0, 0, -1, 0);
            AvaloniaUi.Place(left, AvaloniaUi.Section("AccessAudit.Bases"), 0);
            AvaloniaUi.Place(left, AvaloniaUi.Wrap(
                AvaloniaUi.Label("Extensions.Search"),
                AvaloniaUi.BoundTextBox(nameof(InfobaseAccessAuditViewModel.SearchText), 180),
                AvaloniaUi.Button("Extensions.CheckAll", (_, _) => _vm.SetAllChecked(true), 90),
                AvaloniaUi.Button("Extensions.UncheckAll", (_, _) => _vm.SetAllChecked(false), 90)), 1);
            var targets = new ListBox { ItemsSource = _vm.Targets };
            targets.ItemTemplate = new FuncDataTemplate<ExtensionTargetRow>((_, _) => BuildTargetRow());
            AvaloniaUi.Place(left, targets, 2);
            AvaloniaUi.Place(left, AvaloniaUi.BoundText(nameof(InfobaseAccessAuditViewModel.CheckedSummary)), 3);
            AvaloniaUi.Place(root, left, 0, 0);

            // ---- Справа ----
            var right = AvaloniaUi.Rows(0, 0, 0, -1, 0, -0.5);
            var hint = AvaloniaUi.BoundText(nameof(InfobaseAccessAuditViewModel.PlatformHint), 11);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 8);
            AvaloniaUi.Place(right, hint, 0);

            var optionsPanel = new StackPanel();
            optionsPanel.Children.Add(AvaloniaUi.Section("AccessAudit.OptionsSection"));
            optionsPanel.Children.Add(AvaloniaUi.Wrap(
                AvaloniaUi.BoundCheckBox("AccessAudit.CheckPasswordless", nameof(InfobaseAccessAuditViewModel.CheckPasswordless)),
                AvaloniaUi.BoundCheckBox("AccessAudit.CheckAdministrators", nameof(InfobaseAccessAuditViewModel.CheckAdministrators)),
                AvaloniaUi.BoundCheckBox("AccessAudit.CheckVisibleInList", nameof(InfobaseAccessAuditViewModel.CheckVisibleInList)),
                AvaloniaUi.BoundCheckBox("AccessAudit.CheckDisabled", nameof(InfobaseAccessAuditViewModel.CheckDisabled)),
                AvaloniaUi.BoundCheckBox("AccessAudit.CheckStaleLogin", nameof(InfobaseAccessAuditViewModel.CheckStaleLogin))));
            optionsPanel.Children.Add(AvaloniaUi.Wrap(
                AvaloniaUi.Label("AccessAudit.StaleDays"),
                AvaloniaUi.BoundTextBox(nameof(InfobaseAccessAuditViewModel.StaleDaysText), 70),
                AvaloniaUi.Label("AccessAudit.AdminRoles"),
                AvaloniaUi.BoundTextBox(nameof(InfobaseAccessAuditViewModel.AdminRolesText), 380)));
            AvaloniaUi.Place(right, AvaloniaUi.Card(optionsPanel), 1);

            var filters = AvaloniaUi.Wrap(
                AvaloniaUi.Label("AccessAudit.FilterSeverity"),
                AvaloniaUi.BoundCombo(_vm.SeverityFilterOptions, nameof(InfobaseAccessAuditViewModel.SeverityFilterIndex), 130),
                AvaloniaUi.Label("AccessAudit.FilterCategory"),
                AvaloniaUi.BoundCombo(_vm.CategoryFilterOptions, nameof(InfobaseAccessAuditViewModel.CategoryFilterIndex), 170),
                AvaloniaUi.Label("AccessAudit.FilterBase"),
                AvaloniaUi.BoundCombo(_vm.BaseFilterOptions, nameof(InfobaseAccessAuditViewModel.BaseFilterIndex), 220),
                AvaloniaUi.Label("AccessAudit.FilterUser"),
                AvaloniaUi.BoundTextBox(nameof(InfobaseAccessAuditViewModel.SearchText), 160));
            AvaloniaUi.Place(right, filters, 2);

            var findingsPanel = AvaloniaUi.Rows(0, 0, -1, 0, 0);
            AvaloniaUi.Place(findingsPanel, AvaloniaUi.Section("AccessAudit.FindingsSection"), 0);
            AvaloniaUi.Place(findingsPanel, AvaloniaUi.Header(new[]
            {
                "AccessAudit.ColBase", "AccessAudit.ColUser", "AccessAudit.ColFullName",
                "AccessAudit.ColCategory", "AccessAudit.ColSeverity", "AccessAudit.ColDetail"
            }, FindingColumns), 1);
            var findings = new ListBox { ItemsSource = _vm.Findings };
            findings.ItemTemplate = new FuncDataTemplate<AccessAuditRow>((_, _) => BuildFindingRow());
            AvaloniaUi.Place(findingsPanel, findings, 2);
            AvaloniaUi.Place(findingsPanel, AvaloniaUi.BoundText(nameof(InfobaseAccessAuditViewModel.SummaryText), 12, secondary: false), 3);
            // Оговорка «проверка не выполнена» (журнал недоступен) — только когда есть такие базы.
            var skipped = AvaloniaUi.BoundText(nameof(InfobaseAccessAuditViewModel.StaleSkippedText), 11, secondary: false);
            skipped.TextWrapping = TextWrapping.Wrap;
            skipped.Bind(IsVisibleProperty, new Avalonia.Data.Binding(nameof(InfobaseAccessAuditViewModel.HasStaleSkipped)));
            AvaloniaUi.Place(findingsPanel, skipped, 4);
            AvaloniaUi.Place(right, findingsPanel, 3);

            AvaloniaUi.Place(right, AvaloniaUi.ReadOnlyText(nameof(InfobaseAccessAuditViewModel.LogText)), 5);
            AvaloniaUi.Place(root, right, 0, 2);

            // ---- Низ ----
            var run = AvaloniaUi.Button("AccessAudit.Run", async (_, _) => await _vm.RunAsync(), 200, accent: true);
            run.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(InfobaseAccessAuditViewModel.CanRun)));
            var export = AvaloniaUi.Button("AccessAudit.ExportCsv", (_, _) => OnExport(), 160);
            export.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(InfobaseAccessAuditViewModel.HasReportData)));
            var cancel = AvaloniaUi.Button("Common.Cancel", (_, _) => _vm.Cancel(), 110);
            cancel.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(InfobaseAccessAuditViewModel.IsBusy)));
            var close = AvaloniaUi.Button("Common.Close", (_, _) => Close(), 110);
            close.IsCancel = true;
            var bottom = AvaloniaUi.ButtonRow(run, export, cancel, close);
            bottom.HorizontalAlignment = HorizontalAlignment.Right;
            bottom.Margin = new Thickness(0, 12, 0, 0);
            AvaloniaUi.Place(root, bottom, 1, 0, 3);

            Content = root;
            Closed += (_, _) => _vm.Cancel();
        }

        private static Control BuildTargetRow()
        {
            var check = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            check.Bind(Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new Avalonia.Data.Binding(nameof(ExtensionTargetRow.IsChecked)) { Mode = Avalonia.Data.BindingMode.TwoWay });
            var name = AvaloniaUi.CellBound(nameof(ExtensionTargetRow.Name), 1, bold: true);
            var status = AvaloniaUi.CellBound(nameof(ExtensionTargetRow.Status), 2);
            status.Opacity = 0.75;
            var grid = new Grid { ColumnDefinitions = AvaloniaUi.Columns(32, -2, -1), Height = 28 };
            grid.Children.Add(check);
            grid.Children.Add(name);
            grid.Children.Add(status);
            return grid;
        }

        private static Control BuildFindingRow()
        {
            var grid = new Grid { ColumnDefinitions = AvaloniaUi.Columns(FindingColumns), Height = 26 };
            grid.Children.Add(AvaloniaUi.CellBound(nameof(AccessAuditRow.InfobaseName), 0));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(AccessAuditRow.UserName), 1, bold: true));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(AccessAuditRow.FullName), 2));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(AccessAuditRow.CategoryText), 3));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(AccessAuditRow.SeverityText), 4));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(AccessAuditRow.DetailText), 5));
            return grid;
        }

        private static IDialogService Dialogs => AppServices.GetRequiredService<IDialogService>();

        private void OnExport()
        {
            var title = Title ?? LocalizationManager.T("AccessAudit.ExportTitle");
            var fileName = $"access-audit-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
            var path = Dialogs.SaveFileDialog(LocalizationManager.T("AccessAudit.ExportTitle"), fileName,
                LocalizationManager.T("AccessAudit.CsvFilter"));
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                _vm.ExportCsv(path);
                Dialogs.ShowInfo(string.Format(LocalizationManager.T("AccessAudit.ExportDone"), path), title);
            }
            catch (Exception ex)
            {
                Dialogs.ShowWarning(string.Format(LocalizationManager.T("AccessAudit.ExportFailed"), ex.Message), title);
            }
        }
    }
}
#endif

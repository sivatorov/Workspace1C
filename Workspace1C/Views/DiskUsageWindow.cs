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
    /// Окно «Что заняло диск» (пункт 3 бесплатной редакции, Windows/WPF): замер
    /// размеров кэша 1С, журнала регистрации, каталога копий, временных файлов и
    /// самой базы; сравнение с прошлым снимком; только чтение — ничего не удаляет.
    /// Логика — в <see cref="DiskUsageViewModel"/>.
    /// </summary>
    public sealed class DiskUsageWindow : Window
    {
        private readonly DiskUsageViewModel _vm;

        public DiskUsageWindow(DiskUsageViewModel vm)
        {
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;
            WpfUi.SetupWindow(this, "DiskUsage.Title", 1000, 680);

            var root = new Grid { Margin = new Thickness(16) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.7, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.9, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---- Слева: базы ----
            var left = WpfUi.Rows(0, 0, -1);
            left.Children.Add(WpfUi.Section("DiskUsage.Bases"));
            var scanAllCheck = new CheckBox
            {
                Content = LocalizationManager.T("DiskUsage.ScanAllBases"),
                Margin = new Thickness(0, 0, 0, 8),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            scanAllCheck.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new Binding(nameof(DiskUsageViewModel.ScanAllBases)) { Mode = BindingMode.TwoWay });
            WpfUi.Place(left, scanAllCheck, 1);
            var bases = WpfUi.Grid(_vm.Targets);
            bases.Columns.Add(WpfUi.Column("Extensions.ColBase", nameof(ExtensionTargetRow.Name), new DataGridLength(1, DataGridLengthUnitType.Star)));
            bases.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
                new Binding(nameof(DiskUsageViewModel.SelectedTarget)) { Mode = BindingMode.TwoWay });
            bases.SetBinding(IsEnabledProperty, new Binding(nameof(DiskUsageViewModel.IsSingleBaseSelectionEnabled)));
            Loaded += (_, _) =>
            {
                if (_vm.SelectedTarget is not null)
                    bases.ScrollIntoView(_vm.SelectedTarget);
            };
            WpfUi.Place(left, bases, 2);
            WpfUi.Place(root, left, 0, 0);

            // ---- Справа ----
            var right = WpfUi.Rows(0, 0, -1, 0, -0.4);
            var hint = WpfUi.BoundText(nameof(DiskUsageViewModel.Hint), 11);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 8);
            WpfUi.Place(right, hint, 0);

            var previous = WpfUi.BoundText(nameof(DiskUsageViewModel.PreviousText), 11);
            previous.TextWrapping = TextWrapping.Wrap;
            previous.Margin = new Thickness(0, 0, 0, 8);
            WpfUi.Place(right, previous, 1);

            var resultsPanel = WpfUi.Rows(0, -1, 0);
            resultsPanel.Children.Add(WpfUi.Section("DiskUsage.ResultsSection"));
            var grid = WpfUi.Grid(_vm.Rows);
            grid.Columns.Add(WpfUi.Column("DiskUsage.ColSection", nameof(DiskUsageRow.SectionText), new DataGridLength(1, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("DiskUsage.ColItem", nameof(DiskUsageRow.Title), new DataGridLength(1.4, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("DiskUsage.ColSize", nameof(DiskUsageRow.SizeText), new DataGridLength(0.8, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("DiskUsage.ColPrevious", nameof(DiskUsageRow.PreviousText), new DataGridLength(0.8, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("DiskUsage.ColDelta", nameof(DiskUsageRow.DeltaText), new DataGridLength(0.9, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("DiskUsage.ColChange", nameof(DiskUsageRow.ChangeText), new DataGridLength(0.8, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("DiskUsage.ColPath", nameof(DiskUsageRow.Path), new DataGridLength(1.6, DataGridLengthUnitType.Star)));
            grid.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
                new Binding(nameof(DiskUsageViewModel.SelectedRow)) { Mode = BindingMode.TwoWay });
            grid.MouseDoubleClick += (_, _) => OnOpenFolder();
            grid.ToolTip = LocalizationManager.T("DiskUsage.PathHint");
            WpfUi.Place(resultsPanel, grid, 1);
            var summary = WpfUi.BoundText(nameof(DiskUsageViewModel.SummaryText), 13, secondary: false);
            summary.TextWrapping = TextWrapping.Wrap;
            summary.Margin = new Thickness(0, 6, 0, 0);
            WpfUi.Place(resultsPanel, summary, 2);
            WpfUi.Place(right, resultsPanel, 2);

            WpfUi.Place(right, WpfUi.ReadOnlyText(nameof(DiskUsageViewModel.LogText)), 4);
            WpfUi.Place(root, right, 0, 2);

            // ---- Низ ----
            var run = WpfUi.Button("DiskUsage.Run", async (_, _) => await _vm.RunAsync(), 180, accent: true);
            run.SetBinding(IsEnabledProperty, new Binding(nameof(DiskUsageViewModel.CanRun)));
            var openFolder = WpfUi.Button("DiskUsage.OpenFolder", (_, _) => OnOpenFolder(), 150);
            openFolder.SetBinding(IsEnabledProperty, new Binding(nameof(DiskUsageViewModel.CanOpenFolder)));
            var cleanCache = WpfUi.Button("DiskUsage.OpenCacheClean", (_, _) => _vm.RequestOpenCacheClean(), 165);
            cleanCache.SetBinding(IsEnabledProperty, new Binding(nameof(DiskUsageViewModel.CanOpenCacheClean)));
            var export = WpfUi.Button("DiskUsage.ExportCsv", (_, _) => OnExport(), 160);
            export.SetBinding(IsEnabledProperty, new Binding(nameof(DiskUsageViewModel.CanExport)));
            var cancel = WpfUi.Button("Common.Cancel", (_, _) => _vm.Cancel(), 110);
            cancel.SetBinding(IsEnabledProperty, new Binding(nameof(DiskUsageViewModel.IsBusy)));
            var close = WpfUi.Button("Common.Close", (_, _) => Close(), 110);
            close.IsCancel = true;
            var bottom = WpfUi.ButtonRow(run, openFolder, cleanCache, export, cancel, close);
            bottom.HorizontalAlignment = HorizontalAlignment.Right;
            bottom.Margin = new Thickness(0, 12, 0, 0);
            WpfUi.Place(root, bottom, 1, 0, 3);

            Content = root;
            Closed += (_, _) => _vm.Cancel();
        }

        private static IDialogService Dialogs => AppServices.GetRequiredService<IDialogService>();

        private void OnOpenFolder()
        {
            if (!_vm.TryOpenSelectedFolder(out var err) && !string.IsNullOrWhiteSpace(err))
                Dialogs.ShowWarning(err, Title);
        }

        private void OnExport()
        {
            var title = LocalizationManager.T("DiskUsage.ExportTitle");
            var fileName = $"disk-usage-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
            var path = Dialogs.SaveFileDialog(title, fileName, LocalizationManager.T("DiskUsage.CsvFilter"));
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                _vm.ExportCsv(path);
                Dialogs.ShowInfo(string.Format(LocalizationManager.T("DiskUsage.ExportDone"), path), Title);
            }
            catch (Exception ex)
            {
                Dialogs.ShowWarning(string.Format(LocalizationManager.T("DiskUsage.ExportFailed"), ex.Message), Title);
            }
        }
    }
}
#endif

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
    /// Окно «Что заняло диск» (пункт 3 бесплатной редакции, Avalonia/Linux) —
    /// пара WPF-окна. Замеры кэша, журналов, копий, временных файлов и базы —
    /// кроссплатформенные; функция только читающая.
    /// </summary>
    public sealed class DiskUsageWindow : ModalWindowBase
    {
        private static readonly double[] ResultColumns = { -0.9, -1.2, -0.7, -0.7, -0.8, -0.7, -1.5 };

        private readonly DiskUsageViewModel _vm;

        public DiskUsageWindow(DiskUsageViewModel vm)
        {
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;
            Title = LocalizationManager.T("DiskUsage.Title");
            Width = 1000;
            Height = 680;
            MinWidth = 860;
            MinHeight = 520;
            FontSize = 13;
            CanResize = true;

            var root = new Grid
            {
                Margin = new Thickness(16),
                ColumnDefinitions = AvaloniaUi.Columns(-0.7, 16, -1.9),
                RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
            };

            // ---- Слева: базы ----
            var left = AvaloniaUi.Rows(0, 0, -1);
            AvaloniaUi.Place(left, AvaloniaUi.Section("DiskUsage.Bases"), 0);
            var scanAllCheck = new CheckBox
            {
                Content = LocalizationManager.T("DiskUsage.ScanAllBases"),
                Margin = new Thickness(0, 0, 0, 8)
            };
            scanAllCheck.Bind(Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new Avalonia.Data.Binding(nameof(DiskUsageViewModel.ScanAllBases)) { Mode = Avalonia.Data.BindingMode.TwoWay });
            AvaloniaUi.Place(left, scanAllCheck, 1);
            var bases = new ListBox { ItemsSource = _vm.Targets };
            bases.Bind(Avalonia.Controls.Primitives.SelectingItemsControl.SelectedItemProperty,
                new Avalonia.Data.Binding(nameof(DiskUsageViewModel.SelectedTarget)) { Mode = Avalonia.Data.BindingMode.TwoWay });
            bases.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(DiskUsageViewModel.IsSingleBaseSelectionEnabled)));
            bases.ItemTemplate = new FuncDataTemplate<ExtensionTargetRow>((_, _) =>
                AvaloniaUi.CellBound(nameof(ExtensionTargetRow.Name), 0, bold: true));
            Opened += (_, _) =>
            {
                if (_vm.SelectedTarget is not null)
                    bases.ScrollIntoView(_vm.SelectedTarget);
            };
            AvaloniaUi.Place(left, bases, 2);
            AvaloniaUi.Place(root, left, 0, 0);

            // ---- Справа ----
            var right = AvaloniaUi.Rows(0, 0, -1, 0, -0.4);
            var hint = AvaloniaUi.BoundText(nameof(DiskUsageViewModel.Hint), 11);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 8);
            AvaloniaUi.Place(right, hint, 0);

            var previous = AvaloniaUi.BoundText(nameof(DiskUsageViewModel.PreviousText), 11);
            previous.TextWrapping = TextWrapping.Wrap;
            previous.Margin = new Thickness(0, 0, 0, 8);
            AvaloniaUi.Place(right, previous, 1);

            var resultsPanel = AvaloniaUi.Rows(0, 0, -1, 0);
            AvaloniaUi.Place(resultsPanel, AvaloniaUi.Section("DiskUsage.ResultsSection"), 0);
            AvaloniaUi.Place(resultsPanel, AvaloniaUi.Header(new[]
            {
                "DiskUsage.ColSection", "DiskUsage.ColItem", "DiskUsage.ColSize",
                "DiskUsage.ColPrevious", "DiskUsage.ColDelta", "DiskUsage.ColChange", "DiskUsage.ColPath"
            }, ResultColumns), 1);
            var rows = new ListBox { ItemsSource = _vm.Rows };
            rows.Bind(Avalonia.Controls.Primitives.SelectingItemsControl.SelectedItemProperty,
                new Avalonia.Data.Binding(nameof(DiskUsageViewModel.SelectedRow)) { Mode = Avalonia.Data.BindingMode.TwoWay });
            rows.DoubleTapped += (_, _) => OnOpenFolder();
            ToolTip.SetTip(rows, LocalizationManager.T("DiskUsage.PathHint"));
            rows.ItemTemplate = new FuncDataTemplate<DiskUsageRow>((_, _) => BuildResultRow());
            AvaloniaUi.Place(resultsPanel, rows, 2);
            var summary = AvaloniaUi.BoundText(nameof(DiskUsageViewModel.SummaryText), 13, secondary: false);
            summary.TextWrapping = TextWrapping.Wrap;
            summary.Margin = new Thickness(0, 6, 0, 0);
            AvaloniaUi.Place(resultsPanel, summary, 3);
            AvaloniaUi.Place(right, resultsPanel, 2);

            AvaloniaUi.Place(right, AvaloniaUi.ReadOnlyText(nameof(DiskUsageViewModel.LogText)), 4);
            AvaloniaUi.Place(root, right, 0, 2);

            // ---- Низ ----
            var run = AvaloniaUi.Button("DiskUsage.Run", async (_, _) => await _vm.RunAsync(), 180, accent: true);
            run.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(DiskUsageViewModel.CanRun)));
            var openFolder = AvaloniaUi.Button("DiskUsage.OpenFolder", (_, _) => OnOpenFolder(), 150);
            openFolder.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(DiskUsageViewModel.CanOpenFolder)));
            var cleanCache = AvaloniaUi.Button("DiskUsage.OpenCacheClean", (_, _) => _vm.RequestOpenCacheClean(), 165);
            cleanCache.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(DiskUsageViewModel.CanOpenCacheClean)));
            var export = AvaloniaUi.Button("DiskUsage.ExportCsv", (_, _) => OnExport(), 160);
            export.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(DiskUsageViewModel.CanExport)));
            var cancel = AvaloniaUi.Button("Common.Cancel", (_, _) => _vm.Cancel(), 110);
            cancel.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(DiskUsageViewModel.IsBusy)));
            var close = AvaloniaUi.Button("Common.Close", (_, _) => Close(), 110);
            close.IsCancel = true;
            var bottom = AvaloniaUi.ButtonRow(run, openFolder, cleanCache, export, cancel, close);
            bottom.HorizontalAlignment = HorizontalAlignment.Right;
            bottom.Margin = new Thickness(0, 12, 0, 0);
            AvaloniaUi.Place(root, bottom, 1, 0, 3);

            Content = root;
            Closed += (_, _) => _vm.Cancel();
        }

        private static Control BuildResultRow()
        {
            var grid = new Grid { ColumnDefinitions = AvaloniaUi.Columns(ResultColumns), Height = 26 };
            grid.Children.Add(AvaloniaUi.CellBound(nameof(DiskUsageRow.SectionText), 0));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(DiskUsageRow.Title), 1, bold: true));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(DiskUsageRow.SizeText), 2));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(DiskUsageRow.PreviousText), 3));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(DiskUsageRow.DeltaText), 4));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(DiskUsageRow.ChangeText), 5));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(DiskUsageRow.Path), 6));
            return grid;
        }

        private static IDialogService Dialogs => AppServices.GetRequiredService<IDialogService>();

        private void OnOpenFolder()
        {
            if (!_vm.TryOpenSelectedFolder(out var err) && !string.IsNullOrWhiteSpace(err))
                Dialogs.ShowWarning(err, Title ?? LocalizationManager.T("DiskUsage.Title"));
        }

        private void OnExport()
        {
            var title = Title ?? LocalizationManager.T("DiskUsage.ExportTitle");
            var fileName = $"disk-usage-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
            var path = Dialogs.SaveFileDialog(LocalizationManager.T("DiskUsage.ExportTitle"), fileName,
                LocalizationManager.T("DiskUsage.CsvFilter"));
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                _vm.ExportCsv(path);
                Dialogs.ShowInfo(string.Format(LocalizationManager.T("DiskUsage.ExportDone"), path), title);
            }
            catch (Exception ex)
            {
                Dialogs.ShowWarning(string.Format(LocalizationManager.T("DiskUsage.ExportFailed"), ex.Message), title);
            }
        }
    }
}
#endif

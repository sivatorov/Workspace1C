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
    /// Окно «Экспресс-проверка базы и сервера» (пункт 2 бесплатной редакции, Avalonia/Linux) —
    /// пара WPF-окна. Проверки платформы, служб, портов, диска и копий выполняются
    /// кроссплатформенно; на Linux доступны все проверки, кроме COM-зависимых (их здесь нет).
    /// </summary>
    public sealed class ServerCheckWindow : ModalWindowBase
    {
        private static readonly double[] ResultColumns = { -1.2, -0.8, -1.2, -2 };

        private readonly ServerCheckViewModel _vm;

        public ServerCheckWindow(ServerCheckViewModel vm)
        {
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;
            Title = LocalizationManager.T("ServerCheck.Title");
            Width = 1100;
            Height = 720;
            MinWidth = 900;
            MinHeight = 560;
            FontSize = 13;
            CanResize = true;

            var root = new Grid
            {
                Margin = new Thickness(16),
                ColumnDefinitions = AvaloniaUi.Columns(-0.7, 16, -1.6),
                RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }
            };

            // ---- Слева: базы ----
            var left = AvaloniaUi.Rows(0, -1);
            AvaloniaUi.Place(left, AvaloniaUi.Section("ServerCheck.Bases"), 0);
            var bases = new ListBox { ItemsSource = _vm.Targets };
            bases.Bind(Avalonia.Controls.Primitives.SelectingItemsControl.SelectedItemProperty,
                new Avalonia.Data.Binding(nameof(ServerCheckViewModel.SelectedTarget)) { Mode = Avalonia.Data.BindingMode.TwoWay });
            bases.ItemTemplate = new FuncDataTemplate<ExtensionTargetRow>((_, _) =>
                AvaloniaUi.CellBound(nameof(ExtensionTargetRow.Name), 0, bold: true));
            AvaloniaUi.Place(left, bases, 1);
            AvaloniaUi.Place(root, left, 0, 0);

            // ---- Справа ----
            var right = AvaloniaUi.Rows(0, 0, -1, 0, -0.4);
            var hint = AvaloniaUi.BoundText(nameof(ServerCheckViewModel.Hint), 11);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 8);
            AvaloniaUi.Place(right, hint, 0);

            var optionsPanel = new StackPanel();
            optionsPanel.Children.Add(AvaloniaUi.Section("ServerCheck.OptionsSection"));
            optionsPanel.Children.Add(AvaloniaUi.Wrap(
                AvaloniaUi.Label("ServerCheck.MinFreeGb"),
                AvaloniaUi.BoundTextBox(nameof(ServerCheckViewModel.MinFreeGbText), 70),
                AvaloniaUi.Label("ServerCheck.MaxBackupDays"),
                AvaloniaUi.BoundTextBox(nameof(ServerCheckViewModel.MaxBackupDaysText), 70)));
            optionsPanel.Children.Add(AvaloniaUi.Wrap(
                AvaloniaUi.Label("ServerCheck.ServiceFilters"),
                AvaloniaUi.BoundTextBox(nameof(ServerCheckViewModel.ServiceFiltersText), 520)));
            AvaloniaUi.Place(right, AvaloniaUi.Card(optionsPanel), 1);

            var resultsPanel = AvaloniaUi.Rows(0, 0, -1, 0);
            AvaloniaUi.Place(resultsPanel, AvaloniaUi.Section("ServerCheck.ResultsSection"), 0);
            AvaloniaUi.Place(resultsPanel, AvaloniaUi.Header(new[]
            {
                "ServerCheck.ColItem", "ServerCheck.ColStatus", "ServerCheck.ColMeasured", "ServerCheck.ColAdvice"
            }, ResultColumns), 1);
            var rows = new ListBox { ItemsSource = _vm.Rows };
            rows.ItemTemplate = new FuncDataTemplate<ServerCheckRow>((_, _) => BuildResultRow());
            AvaloniaUi.Place(resultsPanel, rows, 2);
            var overall = AvaloniaUi.BoundText(nameof(ServerCheckViewModel.OverallText), 13, secondary: false);
            overall.Margin = new Thickness(0, 6, 0, 0);
            AvaloniaUi.Place(resultsPanel, overall, 3);
            AvaloniaUi.Place(right, resultsPanel, 2);

            AvaloniaUi.Place(right, AvaloniaUi.ReadOnlyText(nameof(ServerCheckViewModel.LogText)), 4);
            AvaloniaUi.Place(root, right, 0, 2);

            // ---- Низ ----
            var run = AvaloniaUi.Button("ServerCheck.Run", async (_, _) => await _vm.RunAsync(), 180, accent: true);
            run.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(ServerCheckViewModel.CanRun)));
            var export = AvaloniaUi.Button("ServerCheck.ExportHtml", (_, _) => OnExport(), 160);
            export.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(ServerCheckViewModel.CanExport)));
            var cancel = AvaloniaUi.Button("Common.Cancel", (_, _) => _vm.Cancel(), 110);
            cancel.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(ServerCheckViewModel.IsBusy)));
            var close = AvaloniaUi.Button("Common.Close", (_, _) => Close(), 110);
            close.IsCancel = true;
            var bottom = AvaloniaUi.ButtonRow(run, export, cancel, close);
            bottom.HorizontalAlignment = HorizontalAlignment.Right;
            bottom.Margin = new Thickness(0, 12, 0, 0);
            AvaloniaUi.Place(root, bottom, 1, 0, 3);

            Content = root;
            Closed += (_, _) => _vm.Cancel();
        }

        private static Control BuildResultRow()
        {
            var grid = new Grid { ColumnDefinitions = AvaloniaUi.Columns(ResultColumns), Height = 26 };
            grid.Children.Add(AvaloniaUi.CellBound(nameof(ServerCheckRow.Title), 0, bold: true));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(ServerCheckRow.StatusText), 1));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(ServerCheckRow.Measured), 2));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(ServerCheckRow.Advice), 3));
            return grid;
        }

        private static IDialogService Dialogs => AppServices.GetRequiredService<IDialogService>();

        private void OnExport()
        {
            var title = Title ?? LocalizationManager.T("ServerCheck.ExportTitle");
            var fileName = $"server-check-{DateTime.Now:yyyyMMdd-HHmmss}.html";
            var path = Dialogs.SaveFileDialog(LocalizationManager.T("ServerCheck.ExportTitle"), fileName,
                LocalizationManager.T("ServerCheck.HtmlFilter"));
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                _vm.ExportHtml(path);
                Dialogs.ShowInfo(string.Format(LocalizationManager.T("ServerCheck.ExportDone"), path), title);
            }
            catch (Exception ex)
            {
                Dialogs.ShowWarning(string.Format(LocalizationManager.T("ServerCheck.ExportFailed"), ex.Message), title);
            }
        }
    }
}
#endif

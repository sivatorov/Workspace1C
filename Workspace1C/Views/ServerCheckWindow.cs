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
    /// Окно «Экспресс-проверка базы и сервера» (пункт 2 бесплатной редакции, Windows/WPF):
    /// один запуск по выбранной базе — версии платформы, службы и порты, свободное место,
    /// давность копий, публикации; статус и рекомендации; HTML-отчёт.
    /// Логика — в <see cref="ServerCheckViewModel"/>.
    /// </summary>
    public sealed class ServerCheckWindow : Window
    {
        private readonly ServerCheckViewModel _vm;

        public ServerCheckWindow(ServerCheckViewModel vm)
        {
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;
            WpfUi.SetupWindow(this, "ServerCheck.Title", 1100, 720);

            var root = new Grid { Margin = new Thickness(16) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.7, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---- Слева: базы ----
            var left = WpfUi.Rows(0, -1);
            left.Children.Add(WpfUi.Section("ServerCheck.Bases"));
            var bases = WpfUi.Grid(_vm.Targets);
            bases.Columns.Add(WpfUi.Column("Extensions.ColBase", nameof(ExtensionTargetRow.Name), new DataGridLength(1, DataGridLengthUnitType.Star)));
            bases.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty,
                new Binding(nameof(ServerCheckViewModel.SelectedTarget)) { Mode = BindingMode.TwoWay });
            WpfUi.Place(left, bases, 1);
            WpfUi.Place(root, left, 0, 0);

            // ---- Справа ----
            var right = WpfUi.Rows(0, 0, -1, 0, -0.4);
            var hint = WpfUi.BoundText(nameof(ServerCheckViewModel.Hint), 11);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 8);
            WpfUi.Place(right, hint, 0);

            var optionsPanel = new StackPanel();
            optionsPanel.Children.Add(WpfUi.Section("ServerCheck.OptionsSection"));
            optionsPanel.Children.Add(WpfUi.Wrap(
                WpfUi.Label("ServerCheck.MinFreeGb"),
                WpfUi.BoundTextBox(nameof(ServerCheckViewModel.MinFreeGbText), 70),
                WpfUi.Label("ServerCheck.MaxBackupDays"),
                WpfUi.BoundTextBox(nameof(ServerCheckViewModel.MaxBackupDaysText), 70)));
            optionsPanel.Children.Add(WpfUi.Wrap(
                WpfUi.Label("ServerCheck.ServiceFilters"),
                WpfUi.BoundTextBox(nameof(ServerCheckViewModel.ServiceFiltersText), 520)));
            WpfUi.Place(right, WpfUi.Card(optionsPanel), 1);

            var resultsPanel = WpfUi.Rows(0, -1, 0);
            resultsPanel.Children.Add(WpfUi.Section("ServerCheck.ResultsSection"));
            var grid = WpfUi.Grid(_vm.Rows);
            grid.Columns.Add(WpfUi.Column("ServerCheck.ColItem", nameof(ServerCheckRow.Title), new DataGridLength(1.2, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("ServerCheck.ColStatus", nameof(ServerCheckRow.StatusText), new DataGridLength(0.8, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("ServerCheck.ColMeasured", nameof(ServerCheckRow.Measured), new DataGridLength(1.2, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("ServerCheck.ColAdvice", nameof(ServerCheckRow.Advice), new DataGridLength(2, DataGridLengthUnitType.Star)));
            WpfUi.Place(resultsPanel, grid, 1);
            var overall = WpfUi.BoundText(nameof(ServerCheckViewModel.OverallText), 13, secondary: false);
            overall.Margin = new Thickness(0, 6, 0, 0);
            WpfUi.Place(resultsPanel, overall, 2);
            WpfUi.Place(right, resultsPanel, 2);

            WpfUi.Place(right, WpfUi.ReadOnlyText(nameof(ServerCheckViewModel.LogText)), 4);
            WpfUi.Place(root, right, 0, 2);

            // ---- Низ ----
            var run = WpfUi.Button("ServerCheck.Run", async (_, _) => await _vm.RunAsync(), 180, accent: true);
            run.SetBinding(IsEnabledProperty, new Binding(nameof(ServerCheckViewModel.CanRun)));
            var export = WpfUi.Button("ServerCheck.ExportHtml", (_, _) => OnExport(), 160);
            export.SetBinding(IsEnabledProperty, new Binding(nameof(ServerCheckViewModel.CanExport)));
            var cancel = WpfUi.Button("Common.Cancel", (_, _) => _vm.Cancel(), 110);
            cancel.SetBinding(IsEnabledProperty, new Binding(nameof(ServerCheckViewModel.IsBusy)));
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
            var title = LocalizationManager.T("ServerCheck.ExportTitle");
            var fileName = $"server-check-{DateTime.Now:yyyyMMdd-HHmmss}.html";
            var path = Dialogs.SaveFileDialog(title, fileName, LocalizationManager.T("ServerCheck.HtmlFilter"));
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                _vm.ExportHtml(path);
                Dialogs.ShowInfo(string.Format(LocalizationManager.T("ServerCheck.ExportDone"), path), Title);
            }
            catch (Exception ex)
            {
                Dialogs.ShowWarning(string.Format(LocalizationManager.T("ServerCheck.ExportFailed"), ex.Message), Title);
            }
        }
    }
}
#endif

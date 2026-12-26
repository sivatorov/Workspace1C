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
    /// Окно «Права пользователя» (пункт 4 бесплатной редакции, Windows/WPF): чтение
    /// пользователей и их ролей отмеченных баз через COM, сравнение ролей двух
    /// пользователей и экспорт CSV. Функция только читающая. Логика —
    /// в <see cref="UserRightsViewModel"/>.
    /// </summary>
    public sealed class UserRightsWindow : Window
    {
        private readonly UserRightsViewModel _vm;

        public UserRightsWindow(UserRightsViewModel vm)
        {
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;
            WpfUi.SetupWindow(this, "UserRights.Title", 1200, 780);

            var root = new Grid { Margin = new Thickness(16) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.7, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---- Слева: базы ----
            var left = WpfUi.Rows(0, 0, -1, 0);
            left.Children.Add(WpfUi.Section("UserRights.Bases"));
            WpfUi.Place(left, WpfUi.Wrap(
                WpfUi.Button("Extensions.CheckAll", (_, _) => _vm.SetAllChecked(true), 90),
                WpfUi.Button("Extensions.UncheckAll", (_, _) => _vm.SetAllChecked(false), 90)), 1);
            var bases = WpfUi.Grid(_vm.Targets);
            bases.Columns.Add(WpfUi.CheckColumn(nameof(ExtensionTargetRow.IsChecked)));
            bases.Columns.Add(WpfUi.Column("Extensions.ColBase", nameof(ExtensionTargetRow.Name), new DataGridLength(2, DataGridLengthUnitType.Star)));
            WpfUi.Place(left, bases, 2);
            WpfUi.Place(left, WpfUi.BoundText(nameof(UserRightsViewModel.CheckedSummary)), 3);
            WpfUi.Place(root, left, 0, 0);

            // ---- Справа: подсказка, фильтр, таблица, сравнение, журнал ----
            var right = WpfUi.Rows(0, 0, -1, 0, -0.4);
            var hint = WpfUi.BoundText(nameof(UserRightsViewModel.PlatformHint), 11);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 8);
            WpfUi.Place(right, hint, 0);

            WpfUi.Place(right, WpfUi.Wrap(
                WpfUi.Label("UserRights.FilterUser"),
                WpfUi.BoundTextBox(nameof(UserRightsViewModel.SearchText), 220)), 1);

            var usersPanel = WpfUi.Rows(0, -1, 0);
            usersPanel.Children.Add(WpfUi.Section("UserRights.ResultsSection"));
            var grid = WpfUi.Grid(_vm.Rows);
            grid.Columns.Add(WpfUi.Column("UserRights.ColBase", nameof(UserRightsRow.InfobaseName), new DataGridLength(1.1, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("UserRights.ColUser", nameof(UserRightsRow.UserName), new DataGridLength(1.0, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("UserRights.ColFullName", nameof(UserRightsRow.FullName), new DataGridLength(1.2, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("UserRights.ColRoles", nameof(UserRightsRow.RolesText), new DataGridLength(1.8, DataGridLengthUnitType.Star)));
            grid.Columns.Add(WpfUi.Column("UserRights.ColAccessGroups", nameof(UserRightsRow.AccessGroupsText), new DataGridLength(1.4, DataGridLengthUnitType.Star)));
            WpfUi.Place(usersPanel, grid, 1);
            WpfUi.Place(usersPanel, WpfUi.BoundText(nameof(UserRightsViewModel.SummaryText), 12, secondary: false), 2);
            WpfUi.Place(right, usersPanel, 2);

            var cmpPanel = new StackPanel();
            cmpPanel.Children.Add(WpfUi.Section("UserRights.CompareSection"));
            cmpPanel.Children.Add(WpfUi.Wrap(
                WpfUi.Label("UserRights.UserA"),
                WpfUi.BoundCombo(_vm.UserChoices, nameof(UserRightsViewModel.UserAIndex), 240),
                WpfUi.Label("UserRights.UserB"),
                WpfUi.BoundCombo(_vm.UserChoices, nameof(UserRightsViewModel.UserBIndex), 240)));
            var cmpSummary = WpfUi.BoundText(nameof(UserRightsViewModel.ComparisonSummary), 12, secondary: false);
            cmpSummary.Margin = new Thickness(0, 4, 0, 2);
            cmpPanel.Children.Add(cmpSummary);
            cmpPanel.Children.Add(WpfUi.BoundText(nameof(UserRightsViewModel.CommonText), 11));
            cmpPanel.Children.Add(WpfUi.BoundText(nameof(UserRightsViewModel.LeftOnlyText), 11));
            cmpPanel.Children.Add(WpfUi.BoundText(nameof(UserRightsViewModel.RightOnlyText), 11));
            cmpPanel.Children.Add(WpfUi.BoundText(nameof(UserRightsViewModel.CommonGroupsText), 11));
            cmpPanel.Children.Add(WpfUi.BoundText(nameof(UserRightsViewModel.LeftOnlyGroupsText), 11));
            cmpPanel.Children.Add(WpfUi.BoundText(nameof(UserRightsViewModel.RightOnlyGroupsText), 11));
            WpfUi.Place(right, WpfUi.Card(cmpPanel), 3);

            WpfUi.Place(right, WpfUi.ReadOnlyText(nameof(UserRightsViewModel.LogText)), 4);
            WpfUi.Place(root, right, 0, 2);

            // ---- Низ ----
            var run = WpfUi.Button("UserRights.Run", async (_, _) => await _vm.RunAsync(), 200, accent: true);
            run.SetBinding(IsEnabledProperty, new Binding(nameof(UserRightsViewModel.CanRun)));
            var export = WpfUi.Button("UserRights.ExportCsv", (_, _) => OnExport(), 160);
            export.SetBinding(IsEnabledProperty, new Binding(nameof(UserRightsViewModel.CanExport)));
            var cancel = WpfUi.Button("Common.Cancel", (_, _) => _vm.Cancel(), 110);
            cancel.SetBinding(IsEnabledProperty, new Binding(nameof(UserRightsViewModel.IsBusy)));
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
            var title = LocalizationManager.T("UserRights.ExportTitle");
            var fileName = $"user-rights-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
            var path = Dialogs.SaveFileDialog(title, fileName, LocalizationManager.T("UserRights.CsvFilter"));
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                _vm.ExportCsv(path);
                Dialogs.ShowInfo(string.Format(LocalizationManager.T("UserRights.ExportDone"), path), Title);
            }
            catch (Exception ex)
            {
                Dialogs.ShowWarning(string.Format(LocalizationManager.T("UserRights.ExportFailed"), ex.Message), Title);
            }
        }
    }
}
#endif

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
    /// Окно «Права пользователя» (пункт 4 бесплатной редакции, Avalonia/Linux) — пара
    /// WPF-окна. COM-коннектора 1С на Linux нет, поэтому подсказка объясняет
    /// ограничение, а кнопка чтения недоступна.
    /// </summary>
    public sealed class UserRightsWindow : ModalWindowBase
    {
        private static readonly double[] UserColumns = { -1.1, -1.0, -1.2, -1.8, -1.4 };

        private readonly UserRightsViewModel _vm;

        public UserRightsWindow(UserRightsViewModel vm)
        {
            _vm = vm ?? throw new ArgumentNullException(nameof(vm));
            DataContext = _vm;
            Title = LocalizationManager.T("UserRights.Title");
            Width = 1200;
            Height = 780;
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
            AvaloniaUi.Place(left, AvaloniaUi.Section("UserRights.Bases"), 0);
            AvaloniaUi.Place(left, AvaloniaUi.Wrap(
                AvaloniaUi.Button("Extensions.CheckAll", (_, _) => _vm.SetAllChecked(true), 90),
                AvaloniaUi.Button("Extensions.UncheckAll", (_, _) => _vm.SetAllChecked(false), 90)), 1);
            var targets = new ListBox { ItemsSource = _vm.Targets };
            targets.ItemTemplate = new FuncDataTemplate<ExtensionTargetRow>((_, _) => BuildTargetRow());
            AvaloniaUi.Place(left, targets, 2);
            AvaloniaUi.Place(left, AvaloniaUi.BoundText(nameof(UserRightsViewModel.CheckedSummary)), 3);
            AvaloniaUi.Place(root, left, 0, 0);

            // ---- Справа ----
            var right = AvaloniaUi.Rows(0, 0, -1, 0, -0.4);
            var hint = AvaloniaUi.BoundText(nameof(UserRightsViewModel.PlatformHint), 11);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(0, 0, 0, 8);
            AvaloniaUi.Place(right, hint, 0);

            AvaloniaUi.Place(right, AvaloniaUi.Wrap(
                AvaloniaUi.Label("UserRights.FilterUser"),
                AvaloniaUi.BoundTextBox(nameof(UserRightsViewModel.SearchText), 220)), 1);

            var usersPanel = AvaloniaUi.Rows(0, 0, -1, 0);
            AvaloniaUi.Place(usersPanel, AvaloniaUi.Section("UserRights.ResultsSection"), 0);
            AvaloniaUi.Place(usersPanel, AvaloniaUi.Header(new[]
            {
                "UserRights.ColBase", "UserRights.ColUser", "UserRights.ColFullName", "UserRights.ColRoles", "UserRights.ColAccessGroups"
            }, UserColumns), 1);
            var users = new ListBox { ItemsSource = _vm.Rows };
            users.ItemTemplate = new FuncDataTemplate<UserRightsRow>((_, _) => BuildUserRow());
            AvaloniaUi.Place(usersPanel, users, 2);
            AvaloniaUi.Place(usersPanel, AvaloniaUi.BoundText(nameof(UserRightsViewModel.SummaryText), 12, secondary: false), 3);
            AvaloniaUi.Place(right, usersPanel, 2);

            var cmpPanel = new StackPanel();
            cmpPanel.Children.Add(AvaloniaUi.Section("UserRights.CompareSection"));
            cmpPanel.Children.Add(AvaloniaUi.Wrap(
                AvaloniaUi.Label("UserRights.UserA"),
                AvaloniaUi.BoundCombo(_vm.UserChoices, nameof(UserRightsViewModel.UserAIndex), 240),
                AvaloniaUi.Label("UserRights.UserB"),
                AvaloniaUi.BoundCombo(_vm.UserChoices, nameof(UserRightsViewModel.UserBIndex), 240)));
            var cmpSummary = AvaloniaUi.BoundText(nameof(UserRightsViewModel.ComparisonSummary), 12, secondary: false);
            cmpSummary.Margin = new Thickness(0, 4, 0, 2);
            cmpPanel.Children.Add(cmpSummary);
            cmpPanel.Children.Add(AvaloniaUi.BoundText(nameof(UserRightsViewModel.CommonText), 11));
            cmpPanel.Children.Add(AvaloniaUi.BoundText(nameof(UserRightsViewModel.LeftOnlyText), 11));
            cmpPanel.Children.Add(AvaloniaUi.BoundText(nameof(UserRightsViewModel.RightOnlyText), 11));
            cmpPanel.Children.Add(AvaloniaUi.BoundText(nameof(UserRightsViewModel.CommonGroupsText), 11));
            cmpPanel.Children.Add(AvaloniaUi.BoundText(nameof(UserRightsViewModel.LeftOnlyGroupsText), 11));
            cmpPanel.Children.Add(AvaloniaUi.BoundText(nameof(UserRightsViewModel.RightOnlyGroupsText), 11));
            AvaloniaUi.Place(right, AvaloniaUi.Card(cmpPanel), 3);

            AvaloniaUi.Place(right, AvaloniaUi.ReadOnlyText(nameof(UserRightsViewModel.LogText)), 4);
            AvaloniaUi.Place(root, right, 0, 2);

            // ---- Низ ----
            var run = AvaloniaUi.Button("UserRights.Run", async (_, _) => await _vm.RunAsync(), 200, accent: true);
            run.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(UserRightsViewModel.CanRun)));
            var export = AvaloniaUi.Button("UserRights.ExportCsv", (_, _) => OnExport(), 160);
            export.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(UserRightsViewModel.CanExport)));
            var cancel = AvaloniaUi.Button("Common.Cancel", (_, _) => _vm.Cancel(), 110);
            cancel.Bind(IsEnabledProperty, new Avalonia.Data.Binding(nameof(UserRightsViewModel.IsBusy)));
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
            var grid = new Grid { ColumnDefinitions = AvaloniaUi.Columns(32, -2), Height = 28 };
            grid.Children.Add(check);
            grid.Children.Add(name);
            return grid;
        }

        private static Control BuildUserRow()
        {
            var grid = new Grid { ColumnDefinitions = AvaloniaUi.Columns(UserColumns), Height = 26 };
            grid.Children.Add(AvaloniaUi.CellBound(nameof(UserRightsRow.InfobaseName), 0));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(UserRightsRow.UserName), 1, bold: true));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(UserRightsRow.FullName), 2));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(UserRightsRow.RolesText), 3));
            grid.Children.Add(AvaloniaUi.CellBound(nameof(UserRightsRow.AccessGroupsText), 4));
            return grid;
        }

        private static IDialogService Dialogs => AppServices.GetRequiredService<IDialogService>();

        private void OnExport()
        {
            var title = Title ?? LocalizationManager.T("UserRights.ExportTitle");
            var fileName = $"user-rights-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
            var path = Dialogs.SaveFileDialog(LocalizationManager.T("UserRights.ExportTitle"), fileName,
                LocalizationManager.T("UserRights.CsvFilter"));
            if (string.IsNullOrWhiteSpace(path))
                return;
            try
            {
                _vm.ExportCsv(path);
                Dialogs.ShowInfo(string.Format(LocalizationManager.T("UserRights.ExportDone"), path), title);
            }
            catch (Exception ex)
            {
                Dialogs.ShowWarning(string.Format(LocalizationManager.T("UserRights.ExportFailed"), ex.Message), title);
            }
        }
    }
}
#endif

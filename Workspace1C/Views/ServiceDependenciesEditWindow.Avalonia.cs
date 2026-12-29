#if LINUX
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Workspace1C.Controls;
using Workspace1C.Localization;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Окно редактирования зависимостей службы (issue #221, Avalonia/Linux).
    /// Выполнено по образцу <see cref="ServiceGroupEditWindow"/>: наследник
    /// <see cref="ModalWindowBase"/>, вся логика — в чистой
    /// <see cref="ServiceDependenciesEditViewModel"/>.
    /// </summary>
    public sealed class ServiceDependenciesEditWindow : ModalWindowBase
    {
        private readonly ServiceDependenciesEditViewModel _vm;

        public ServiceDependenciesEditWindow(
            string serviceName,
            string displayName,
            IReadOnlyList<string> currentDependencies,
            IReadOnlyList<string> allServices,
            IReadOnlyDictionary<string, List<string>>? allDependencies,
            string? currentAlias = null)
        {
            Title = LocalizationManager.T("Services.Dependencies.Title");
            Width = 760;
            Height = 560;
            MinWidth = 640;
            MinHeight = 420;
            FontSize = 13;

            _vm = new ServiceDependenciesEditViewModel(
                serviceName, displayName, currentDependencies, allServices, allDependencies, currentAlias);
            DataContext = _vm;
            _vm.CloseRequested += OnVmCloseRequested;

            // ---- Первая строка: «Сохранить» / «Отмена». ----
            var saveButton = BuildActionButton(
                LocalizationManager.T("Common.Save"), () => _vm.SaveCommand.Execute(null), "IconCheck");
            saveButton.MinWidth = 110;
            saveButton.Bind(Button.CommandProperty, new Binding("SaveCommand"));
            var cancelButton = BuildActionButton(
                LocalizationManager.T("Common.Cancel"), () => _vm.CancelCommand.Execute(null), "IconClose");
            cancelButton.MinWidth = 110;
            cancelButton.Bind(Button.CommandProperty, new Binding("CancelCommand"));

            var buttonsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Margin = new Thickness(0, 0, 0, 10),
                Children = { saveButton, cancelButton }
            };

            // ---- Имя редактируемой службы и пояснение. ----
            var serviceHeader = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 0, 4),
                Children =
                {
                    new TextBlock
                    {
                        Text = LocalizationManager.T("Services.Dependencies.ServiceLabel"),
                        Opacity = 0.7
                    },
                    new TextBlock
                    {
                        Text = _vm.DisplayName,
                        FontWeight = FontWeight.SemiBold
                    }
                }
            };
            var aliasBox = new TextBox
            {
                Watermark = LocalizationManager.T("Services.Dependencies.AliasPlaceholder"),
                Height = 30
            };
            aliasBox.Bind(TextBox.TextProperty, new Binding("Alias", BindingMode.TwoWay));
            aliasBox.Styled(ControlThemes.ModernTextBox);
            var aliasGrid = new Grid
            {
                Margin = new Thickness(0, 2, 0, 6),
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(new GridLength(1, GridUnitType.Star))
                }
            };
            var aliasLabel = new TextBlock
            {
                Text = LocalizationManager.T("Services.Dependencies.AliasLabel"),
                Opacity = 0.7,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(aliasLabel, 0);
            Grid.SetColumn(aliasBox, 1);
            aliasGrid.Children.Add(aliasLabel);
            aliasGrid.Children.Add(aliasBox);

            var hintText = new TextBlock
            {
                Text = LocalizationManager.T("Services.Dependencies.Hint"),
                FontSize = 12,
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            };
            var infoPanel = new StackPanel
            {
                Spacing = 0,
                Margin = new Thickness(0, 0, 0, 12),
                Children = { serviceHeader, aliasGrid, hintText }
            };

            // ---- Кнопки «вверх/вниз» и стрелки между списками. ----
            var moveUpButton = BuildIconButton("IconArrowUp", LocalizationManager.T("Services.MoveUp"),
                () => _vm.MoveUpCommand.Execute(null), "@InfoBrush");
            moveUpButton.Bind(Button.CommandProperty, new Binding("MoveUpCommand"));
            var moveDownButton = BuildIconButton("IconArrowDown", LocalizationManager.T("Services.MoveDown"),
                () => _vm.MoveDownCommand.Execute(null), "@InfoBrush");
            moveDownButton.Bind(Button.CommandProperty, new Binding("MoveDownCommand"));

            var moveLeftButton = BuildIconButton("IconArrowLeft", LocalizationManager.T("Services.MoveLeft"),
                () => _vm.MoveLeftCommand.Execute(null), "@SuccessBrush");
            moveLeftButton.Bind(Button.CommandProperty, new Binding("MoveLeftCommand"));
            var moveRightButton = BuildIconButton("IconArrowRight", LocalizationManager.T("Services.MoveRight"),
                () => _vm.MoveRightCommand.Execute(null), "@ErrorBrush");
            moveRightButton.Bind(Button.CommandProperty, new Binding("MoveRightCommand"));

            var depsHeader = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(0, 0, 0, 6),
                Children =
                {
                    moveUpButton,
                    moveDownButton,
                    new TextBlock
                    {
                        Text = LocalizationManager.T("Services.Dependencies.ListHeader"),
                        FontWeight = FontWeight.SemiBold,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(4, 0, 0, 0)
                    }
                }
            };
            var availableHeader = new TextBlock
            {
                Text = LocalizationManager.T("Services.Dependencies.AvailableHeader"),
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            };

            // ---- Два списка: слева зависимости, справа доступные службы. ----
            var depsList = new ListBox();
            depsList.Bind(ItemsControl.ItemsSourceProperty, new Binding("Dependencies"));
            depsList.Bind(SelectingItemsControl.SelectedItemProperty, new Binding("SelectedDependency", BindingMode.TwoWay));
            ApplyRowStyle(depsList);

            var availableList = new ListBox();
            availableList.Bind(ItemsControl.ItemsSourceProperty, new Binding("AvailableServices"));
            availableList.Bind(SelectingItemsControl.SelectedItemProperty, new Binding("SelectedAvailable", BindingMode.TwoWay));
            ApplyRowStyle(availableList);

            var middleButtons = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(10, 0),
                Children = { moveLeftButton, moveRightButton }
            };

            var listsGrid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                    new ColumnDefinition(GridLength.Auto),
                    new ColumnDefinition(new GridLength(1, GridUnitType.Star))
                },
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(new GridLength(1, GridUnitType.Star))
                }
            };
            Grid.SetRow(depsHeader, 0);
            Grid.SetColumn(depsHeader, 0);
            Grid.SetRow(availableHeader, 0);
            Grid.SetColumn(availableHeader, 2);
            Grid.SetRow(depsList, 1);
            Grid.SetColumn(depsList, 0);
            Grid.SetRow(middleButtons, 1);
            Grid.SetColumn(middleButtons, 1);
            Grid.SetRow(availableList, 1);
            Grid.SetColumn(availableList, 2);
            listsGrid.Children.Add(depsHeader);
            listsGrid.Children.Add(availableHeader);
            listsGrid.Children.Add(depsList);
            listsGrid.Children.Add(middleButtons);
            listsGrid.Children.Add(availableList);

            var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
            DockPanel.SetDock(buttonsRow, Dock.Top);
            DockPanel.SetDock(infoPanel, Dock.Top);
            root.Children.Add(buttonsRow);
            root.Children.Add(infoPanel);
            root.Children.Add(listsGrid);
            Content = root;
        }

        /// <summary>Результат «Сохранить»: список зависимостей в порядке запуска или null.</summary>
        public IReadOnlyList<string>? Result => _vm.Result;

        /// <summary>Показывает окно модально (синхронно).</summary>
        public bool ShowSync(Window? owner = null) => ShowDialogSync(owner);

        private void OnVmCloseRequested()
        {
            DialogResult = _vm.IsSaved;
            Close();
        }

        /// <summary>Заданный пользователем псевдоним службы (пусто — использовать системное имя).</summary>
        public string Alias => _vm.Alias.Trim();

        private static Button BuildActionButton(string text, Action onClick, string? iconKey = null)
        {
            var button = new Button
            {
                Content = iconKey is null
                    ? new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }
                    : IconHelper.IconAndTextForButton(iconKey, text, UiMetrics.IconControl),
                Padding = new Thickness(14, 5)
            };
            button.Styled(ControlThemes.ModernButton);
            ThemeBrushes.Bind(button, Button.BackgroundProperty, "ItemHoverBrush");
            // Issue #241: контрастный текст на светлом фоне ItemHoverBrush.
            ThemeBrushes.Bind(button, Button.ForegroundProperty, "TextPrimaryBrush");
            button.Click += (_, _) => onClick();
            return button;
        }

        private static Button BuildIconButton(string icon, string tooltip, Action onClick, string iconColorHex)
        {
            var button = new Button
            {
                Content = icon.StartsWith("Icon", StringComparison.Ordinal)
                    ? IconHelper.MakeIcon(icon, UiMetrics.IconControl,
                        Themes.ThemeBrushes.FromSpec(iconColorHex))
                    : new TextBlock
                    {
                        Text = icon,
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        FontSize = UiMetrics.IconControl,
                        Foreground = Themes.ThemeBrushes.FromSpec(iconColorHex)
                    },
                Width = 34,
                Height = 30,
                Padding = new Thickness(0)
            };
            ToolTip.SetTip(button, tooltip);
            button.Styled(ControlThemes.ModernButton);
            ThemeBrushes.Bind(button, Button.BackgroundProperty, "ItemHoverBrush");
            button.Click += (_, _) => onClick();
            return button;
        }

        private static void ApplyRowStyle(ListBox list)
        {
            list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
            {
                Setters =
                {
                    new Setter(ListBoxItem.MinHeightProperty, 26d),
                    new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 2)),
                    new Setter(ListBoxItem.VerticalContentAlignmentProperty, VerticalAlignment.Center)
                }
            });
        }
    }
}
#endif

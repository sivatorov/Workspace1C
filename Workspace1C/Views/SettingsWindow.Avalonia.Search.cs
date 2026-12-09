#if LINUX
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Workspace1C.Controls;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.Themes;

namespace Workspace1C
{
    /// <summary>
    /// Поиск по настройкам (issue #201) для версии под Avalonia/Linux: поле ввода,
    /// всплывающий список совпадений и навигация к найденной настройке.
    ///
    /// Логика каталога и фильтра — в общем чистом сервисе
    /// <see cref="SettingsSearchIndex"/>/<see cref="SettingsSearchFilter"/>.
    /// Здесь — только платформенная часть: переключение вкладок и фокус.
    /// </summary>
    public partial class SettingsWindow
    {
        private TextBox? _settingsSearchBox;
        private ListBox? _settingsSearchResults;
        private Popup? _settingsSearchPopup;
        private TextBlock? _settingsSearchNoResults;
        private Button? _settingsSearchClearButton;

        /// <summary>
        /// Строит строку поиска (поле ввода + счётчик «ничего не найдено» +
        /// всплывающий список совпадений) для верхней строки окна.
        /// </summary>
        private Control BuildSettingsSearchBar()
        {
            _settingsSearchBox = new TextBox
            {
                Height = 34,
                Watermark = LocalizationManager.T("Settings.Search.Placeholder"),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _settingsSearchBox.TextChanged += (_, _) => UpdateSettingsSearchResults();
            // Очистка поиска по Esc (issue #207): при непустом тексте очищаем запрос и
            // помечаем клавишу обработанной, чтобы ModalWindowBase (CloseOnEscape) не
            // закрыл окно; при пустом поле Esc идёт обычным маршрутом (закрытие окна).
            _settingsSearchBox.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && !string.IsNullOrEmpty(_settingsSearchBox.Text))
                {
                    _settingsSearchBox.Text = string.Empty;
                    e.Handled = true;
                }
            };

            _settingsSearchResults = new ListBox
            {
                MaxHeight = 318,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            ThemeBrushes.Bind(_settingsSearchResults, ListBox.BackgroundProperty, "CardBackgroundColorBrush");
            _settingsSearchResults.ItemTemplate = new FuncDataTemplate<SettingsSearchResult>((item, _) =>
            {
                var row = new StackPanel { Margin = new Thickness(4, 3) };
                var title = new TextBlock { Text = item.Title, FontWeight = FontWeight.SemiBold };
                ThemeBrushes.Bind(title, TextBlock.ForegroundProperty, "TextPrimaryBrush");
                // Вторая строка — полный путь настройки (issue #201).
                var path = new TextBlock { Text = item.Path, FontSize = 11 };
                ThemeBrushes.Bind(path, TextBlock.ForegroundProperty, "TextSecondaryBrush");
                row.Children.Add(title);
                row.Children.Add(path);
                return row;
            });
            _settingsSearchResults.SelectionChanged += (_, _) =>
            {
                if (_settingsSearchResults.SelectedItem is SettingsSearchResult result)
                {
                    NavigateToSearchTarget(result.TargetTabKey, result.ControlName);
                    if (_settingsSearchPopup != null)
                        _settingsSearchPopup.IsOpen = false;
                }
            };

            var popupBorder = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                MaxHeight = 320,
                MinWidth = 480,
                Child = _settingsSearchResults
            };
            ThemeBrushes.Bind(popupBorder, Border.BackgroundProperty, "CardBackgroundBrush");
            ThemeBrushes.Bind(popupBorder, Border.BorderBrushProperty, "BorderBrushColor");

            _settingsSearchPopup = new Popup
            {
                PlacementTarget = _settingsSearchBox,
                Placement = PlacementMode.Bottom,
                IsOpen = false,
                Child = popupBorder
            };

            _settingsSearchNoResults = new TextBlock
            {
                Text = LocalizationManager.T("Settings.Search.NoResults"),
                IsVisible = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            ThemeBrushes.Bind(_settingsSearchNoResults, TextBlock.ForegroundProperty, "TextSecondaryBrush");

            // Кнопка очистки поля поиска (issue #207): «✕» справа от поля, видна
            // только при непустом тексте; по нажатию очищает запрос и возвращает фокус.
            _settingsSearchClearButton = new Button
            {
                Content = IconHelper.MakeIcon("IconClose", UiMetrics.IconInline, "TextSecondaryBrush"),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 0),
                Cursor = new Cursor(StandardCursorType.Hand),
                VerticalAlignment = VerticalAlignment.Center,
                IsVisible = false
            };
            ToolTip.SetTip(_settingsSearchClearButton, LocalizationManager.T("Settings.Search.Clear"));
            _settingsSearchClearButton.Click += (_, _) =>
            {
                if (_settingsSearchBox is null)
                    return;
                _settingsSearchBox.Text = string.Empty;
                _settingsSearchBox.Focus();
            };

            // Поле поиска и кнопка очистки — одна ячейка: поле растягивается,
            // кнопка прижата вправо и занимает место только когда видима.
            var searchBoxHost = new Grid();
            searchBoxHost.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            searchBoxHost.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(_settingsSearchBox, 0);
            Grid.SetColumn(_settingsSearchClearButton, 1);
            searchBoxHost.Children.Add(_settingsSearchBox);
            searchBoxHost.Children.Add(_settingsSearchClearButton);

            var bar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            bar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(searchBoxHost, 0);
            Grid.SetColumn(_settingsSearchNoResults, 1);
            bar.Children.Add(searchBoxHost);
            bar.Children.Add(_settingsSearchNoResults);
            // Popup добавляется в дерево, но отображается как оверлей у поля поиска.
            Grid.SetColumn(_settingsSearchPopup, 0);
            bar.Children.Add(_settingsSearchPopup);
            return bar;
        }

        /// <summary>
        /// Обновляет результаты поиска по текущему запросу. Пустой запрос очищает
        /// список и прячет попап (issue #201: «пустой запрос → пусто»).
        /// </summary>
        private void UpdateSettingsSearchResults()
        {
            if (_settingsSearchBox is null || _settingsSearchResults is null)
                return;

            var query = _settingsSearchBox.Text;
            var hasQuery = !string.IsNullOrWhiteSpace(query);

            // Кнопка очистки видна только при непустом запросе (issue #207).
            if (_settingsSearchClearButton is not null)
                _settingsSearchClearButton.IsVisible = hasQuery;

            if (!hasQuery)
            {
                _settingsSearchResults.ItemsSource = null;
                if (_settingsSearchPopup != null)
                    _settingsSearchPopup.IsOpen = false;
                if (_settingsSearchNoResults != null)
                    _settingsSearchNoResults.IsVisible = false;
                return;
            }

            var matches = SettingsSearchFilter.Search(query, SettingsSearchIndex.Entries);
            var results = SettingsSearchIndex.ToResults(matches);

            _settingsSearchResults.ItemsSource = results;
            if (_settingsSearchPopup != null)
                _settingsSearchPopup.IsOpen = results.Count > 0;
            if (_settingsSearchNoResults != null)
                _settingsSearchNoResults.IsVisible = results.Count == 0;
        }

        /// <summary>
        /// Переходит к целевой верхней и под-вкладке и фокусирует контрол
        /// настройки. Навигация описывается картой <see cref="SettingsSearchIndex.Targets"/>.
        /// </summary>
        private void NavigateToSearchTarget(string targetKey, string? controlName)
        {
            if (!SettingsSearchIndex.Targets.TryGetValue(targetKey, out var target))
                return;

            var topTab = ResolveTopTab(target.TopTabName);
            if (_settingsTabs != null && topTab != null)
                _settingsTabs.SelectedItem = topTab;

            var subTabs = ResolveSubTab(target.SubTabControlName);
            if (subTabs != null && target.SubTabIndex >= 0 && target.SubTabIndex < subTabs.Items.Count)
                subTabs.SelectedIndex = target.SubTabIndex;

            // Третий уровень: вложенная под-вкладка (BehaviorSubTabs) внутри
            // «Поведение и язык» — «Поведение приложения» / «Запуск и трей».
            var nestedTabs = ResolveNestedSubTab(target.NestedSubTabControlName);
            if (nestedTabs != null &&
                target.NestedSubTabIndex >= 0 && target.NestedSubTabIndex < nestedTabs.Items.Count)
            {
                nestedTabs.SelectedIndex = target.NestedSubTabIndex;
            }

            // Фокус целевого контрола — best-effort: большинство контролов
            // Avalonia-окна строятся в коде без имени, поэтому ищем по имени.
            if (!string.IsNullOrEmpty(controlName) &&
                this.FindControl<Control>(controlName) is { } element)
            {
                element.Focus();
            }
        }

        private TabItem? ResolveTopTab(string name) => name switch
        {
            "TabGeneralItem" => _tabGeneral,
            "TabDisplayItem" => _tabDisplay,
            "TabThemesItem" => _tabThemes,
            "TabAppearanceItem" => _tabAppearance,
            "TabHotkeysItem" => _tabHotkeys,
            "TabUtilitiesMenuItem" => _tabUtilitiesMenu,
            "TabPlatformsItem" => _tabPlatforms,
            "TabIbasesItem" => _tabIbases,
            "TabBasesItem" => _tabBases,
            "TabLoggingItem" => _tabLogging,
            "TabAboutItem" => _tabAbout,
            _ => null
        };

        private TabControl? ResolveSubTab(string? name) => name switch
        {
            "GeneralSubTabs" => _generalSubTabs,
            "DisplaySubTabs" => _displaySubTabs,
            "BasesSubTabs" => _basesSubTabs,
            _ => null
        };

        private TabControl? ResolveNestedSubTab(string? name) => name switch
        {
            "BehaviorSubTabs" => _behaviorSubTabs,
            _ => null
        };
    }
}
#endif

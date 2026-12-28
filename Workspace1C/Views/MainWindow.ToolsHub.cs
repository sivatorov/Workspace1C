#if WINDOWS
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C;

/// <summary>
/// Немодальное окно «Инструменты и ПРО» в стиле Концепта 8 (WPF, #229):
/// открывается отдельной компактной кнопкой в панели команд, не сужает строку поиска
/// и позволяет работать со списком баз и каталогом инструментов одновременно.
/// </summary>
public partial class MainWindow
{
    private Window? _toolsHubWindow;
    private string _toolsHubSearchQuery = string.Empty;
    private string _toolsHubEdition = ToolsHubCatalog.FilterAll;
    private TextBox? _toolsHubSearchBox;
    private TextBlock? _toolsHubSearchPlaceholder;
    private StackPanel? _toolsHubScenariosHost;
    private Button? _toolsFilterAllBtn;
    private Button? _toolsFilterFreeBtn;
    private Button? _toolsFilterProBtn;

    private MainViewModel? ResolveToolsHubVm() => DataContext as MainViewModel ?? _viewModel;

    private void OnOpenToolsHub_Click(object sender, RoutedEventArgs e) => OpenToolsHubWindow();

    private void OpenToolsHubWindow()
    {
        if (_toolsHubWindow is { IsLoaded: true })
        {
            if (_toolsHubWindow.WindowState == WindowState.Minimized)
                _toolsHubWindow.WindowState = WindowState.Normal;
            _toolsHubWindow.Activate();
            _toolsHubSearchBox?.Focus();
            return;
        }

        var hostGrid = new Grid();
        hostGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        hostGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var headerHost = new Border
        {
            Padding = new Thickness(18, 14, 18, 12),
            BorderThickness = new Thickness(0, 0, 0, 1)
        };
        headerHost.SetResourceReference(Border.BackgroundProperty, "ContentBackgroundBrush");
        headerHost.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");
        Grid.SetRow(headerHost, 0);

        var cardsHost = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(18, 12, 18, 18)
        };
        _toolsHubScenariosHost = cardsHost;

        BuildToolsHubHeader(headerHost);
        RebuildToolsHubCards();

        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = cardsHost
        };
        scroll.SetResourceReference(ScrollViewer.BackgroundProperty, "ContentBackgroundBrush");
        Grid.SetRow(scroll, 1);

        hostGrid.Children.Add(headerHost);
        hostGrid.Children.Add(scroll);

        var win = new Window
        {
            Title = LocalizationManager.T("Main.ToolsHubTab"),
            Width = 930,
            Height = 680,
            MinWidth = 660,
            MinHeight = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            Content = hostGrid
        };
        win.SetResourceReference(Window.BackgroundProperty, "ContentBackgroundBrush");

        void OnThemeChanged(object? s, EventArgs a)
        {
            UpdateToolsHubFilterButtons();
            RebuildToolsHubCards();
        }
        void OnLangChanged(object? s, EventArgs a)
        {
            win.Title = LocalizationManager.T("Main.ToolsHubTab");
            BuildToolsHubHeader(headerHost);
            RebuildToolsHubCards();
        }

        ThemeManager.ThemeChanged += OnThemeChanged;
        LocalizationManager.Instance.LanguageChanged += OnLangChanged;

        win.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                win.Close();
                args.Handled = true;
            }
            else if (args.Key == Key.Enter && _toolsHubSearchBox is { IsKeyboardFocused: true })
            {
                var first = ToolsHubCatalog.GetScenarios(false, _toolsHubSearchQuery, _toolsHubEdition)
                    .SelectMany(s => s.Items).FirstOrDefault();
                if (first is not null)
                {
                    ToolsHubCatalog.RecordUsage(first.Id);
                    ResolveToolsHubVm()?.ExecuteToolHubItem(first);
                    RebuildToolsHubCards();
                    args.Handled = true;
                }
            }
        };
        win.Closed += (_, _) =>
        {
            ThemeManager.ThemeChanged -= OnThemeChanged;
            LocalizationManager.Instance.LanguageChanged -= OnLangChanged;
            _toolsHubWindow = null;
        };

        _toolsHubWindow = win;
        win.Show();
        _toolsHubSearchBox?.Focus();
    }

    private void BuildToolsHubHeader(Border headerHost)
    {
        // Верхняя полоса: поиск по задачам + фильтр Все / Бесплатно / PRO
        var topGrid = new Grid();
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchBorder = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 4, 8, 4),
            Margin = new Thickness(0, 0, 12, 0),
            MinHeight = 36
        };
        searchBorder.SetResourceReference(Border.BackgroundProperty, "CardBackgroundBrush");
        searchBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");

        var searchInner = new Grid();
        searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchIcon = new Path
        {
            Data = Geometry.Parse("M9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.44,13.73L14.71,14H15.5L20.5,19L19,20.5L14,15.5V14.71L13.73,14.44C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3M9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5Z"),
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        searchIcon.SetResourceReference(Shape.FillProperty, "TextSecondaryBrush");
        Grid.SetColumn(searchIcon, 0);

        var clearSearchBtn = new Button
        {
            Content = "×",
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 0, 6, 0),
            FontSize = 15,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = string.IsNullOrEmpty(_toolsHubSearchQuery) ? Visibility.Collapsed : Visibility.Visible,
            ToolTip = LocalizationManager.T("Main.ClearSearch")
        };
        clearSearchBtn.Template = CreateRoundedButtonTemplate(6);
        clearSearchBtn.SetResourceReference(Button.ForegroundProperty, "TextSecondaryBrush");

        var searchBoxHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
        _toolsHubSearchPlaceholder = new TextBlock
        {
            Text = LocalizationManager.T("ToolsHub.SearchPlaceholder"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Opacity = 0.65,
            Visibility = string.IsNullOrEmpty(_toolsHubSearchQuery) ? Visibility.Visible : Visibility.Collapsed
        };
        _toolsHubSearchPlaceholder.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

        _toolsHubSearchBox = new TextBox
        {
            Style = null,
            Template = CreateBorderlessTextBoxTemplate(),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontSize = 13,
            Padding = new Thickness(0, 4, 0, 4),
            VerticalContentAlignment = VerticalAlignment.Center,
            Text = _toolsHubSearchQuery,
            ToolTip = LocalizationManager.T("ToolsHub.SearchPlaceholder")
        };
        _toolsHubSearchBox.SetResourceReference(TextBox.ForegroundProperty, "TextPrimaryBrush");
        _toolsHubSearchBox.SetResourceReference(TextBox.CaretBrushProperty, "TextPrimaryBrush");
        _toolsHubSearchBox.GotKeyboardFocus += (_, _) => searchBorder.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        _toolsHubSearchBox.LostKeyboardFocus += (_, _) => searchBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");
        _toolsHubSearchBox.TextChanged += (_, _) =>
        {
            _toolsHubSearchQuery = _toolsHubSearchBox.Text ?? string.Empty;
            var isEmpty = string.IsNullOrEmpty(_toolsHubSearchQuery);
            if (_toolsHubSearchPlaceholder is not null)
                _toolsHubSearchPlaceholder.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
            clearSearchBtn.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
            if (ResolveToolsHubVm() is { } m)
                m.ToolsHubSearchText = _toolsHubSearchQuery;
            RebuildToolsHubCards();
        };
        searchBoxHost.Children.Add(_toolsHubSearchPlaceholder);
        searchBoxHost.Children.Add(_toolsHubSearchBox);
        Grid.SetColumn(searchBoxHost, 1);

        clearSearchBtn.Click += (_, _) =>
        {
            if (_toolsHubSearchBox is not null)
            {
                _toolsHubSearchBox.Text = string.Empty;
                _toolsHubSearchBox.Focus();
            }
        };
        Grid.SetColumn(clearSearchBtn, 2);

        searchInner.Children.Add(searchIcon);
        searchInner.Children.Add(searchBoxHost);
        searchInner.Children.Add(clearSearchBtn);
        searchBorder.Child = searchInner;
        Grid.SetColumn(searchBorder, 0);

        // Переключатель Все / Бесплатно / PRO
        var filterHost = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3),
            VerticalAlignment = VerticalAlignment.Center
        };
        filterHost.SetResourceReference(Border.BackgroundProperty, "CardBackgroundBrush");
        filterHost.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");

        var filterPanel = new StackPanel { Orientation = Orientation.Horizontal };
        _toolsFilterAllBtn = CreateToolsHubFilterButton(ToolsHubCatalog.FilterAll, "ToolsHub.FilterAll");
        _toolsFilterFreeBtn = CreateToolsHubFilterButton(ToolsHubCatalog.FilterFree, "ToolsHub.FilterFree");
        _toolsFilterProBtn = CreateToolsHubFilterButton(ToolsHubCatalog.FilterPro, "ToolsHub.FilterPro");
        filterPanel.Children.Add(_toolsFilterAllBtn);
        filterPanel.Children.Add(_toolsFilterFreeBtn);
        filterPanel.Children.Add(_toolsFilterProBtn);
        filterHost.Child = filterPanel;
        Grid.SetColumn(filterHost, 1);

        topGrid.Children.Add(searchBorder);
        topGrid.Children.Add(filterHost);

        var headerStack = new StackPanel { Orientation = Orientation.Vertical };
        headerStack.Children.Add(topGrid);
        var hintText = new TextBlock
        {
            Text = LocalizationManager.T("ToolsHub.EnterHint"),
            FontSize = 11,
            Opacity = 0.65,
            Margin = new Thickness(2, 6, 0, 0)
        };
        hintText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        headerStack.Children.Add(hintText);

        headerHost.Child = headerStack;

        UpdateToolsHubFilterButtons();
    }

    private static ControlTemplate CreateBorderlessTextBoxTemplate()
    {
        var tpl = new ControlTemplate(typeof(TextBox));
        var host = new FrameworkElementFactory(typeof(ScrollViewer));
        host.Name = "PART_ContentHost";
        host.SetValue(ScrollViewer.FocusableProperty, false);
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        tpl.VisualTree = host;
        return tpl;
    }

    private Button CreateToolsHubFilterButton(string filterKey, string labelKey)
    {
        var btn = new Button
        {
            Content = LocalizationManager.T(labelKey),
            Tag = filterKey,
            Padding = new Thickness(11, 5, 11, 5),
            Margin = new Thickness(1, 0, 1, 0),
            BorderThickness = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Cursor = Cursors.Hand
        };
        btn.Template = CreateRoundedButtonTemplate(6);
        btn.Click += (_, _) =>
        {
            _toolsHubEdition = filterKey;
            if (ResolveToolsHubVm() is { } vm)
                vm.ToolsHubEditionFilter = filterKey;
            UpdateToolsHubFilterButtons();
            RebuildToolsHubCards();
        };
        return btn;
    }

    private static ControlTemplate CreateRoundedButtonTemplate(double radius)
    {
        var tpl = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
        });
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
        });
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        tpl.VisualTree = border;
        return tpl;
    }

    private void UpdateToolsHubFilterButtons()
    {
        var active = _toolsHubEdition;
        var counts = ToolsHubCatalog.GetCounts(isLinux: false, search: _toolsHubSearchQuery);
        if (_toolsFilterAllBtn is not null)
            _toolsFilterAllBtn.Content = $"{LocalizationManager.T("ToolsHub.FilterAll")} ({counts.All})";
        if (_toolsFilterFreeBtn is not null)
            _toolsFilterFreeBtn.Content = $"{LocalizationManager.T("ToolsHub.FilterFree")} ({counts.Free})";
        if (_toolsFilterProBtn is not null)
            _toolsFilterProBtn.Content = $"{LocalizationManager.T("ToolsHub.FilterPro")} ({counts.Pro})";

        foreach (var btn in new[] { _toolsFilterAllBtn, _toolsFilterFreeBtn, _toolsFilterProBtn })
        {
            if (btn is null) continue;
            var isCur = string.Equals(btn.Tag as string, active, StringComparison.OrdinalIgnoreCase);
            if (isCur)
            {
                btn.SetResourceReference(Button.BackgroundProperty, "AccentBrush");
                btn.SetResourceReference(Button.ForegroundProperty, "TextOnAccentBrush");
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.SetResourceReference(Button.ForegroundProperty, "TextSecondaryBrush");
            }
        }
    }

    private void RebuildToolsHubCards()
    {
        if (_toolsHubScenariosHost is null)
            return;
        _toolsHubScenariosHost.Children.Clear();

        var scenarios = ToolsHubCatalog.GetScenarios(
            isLinux: false,
            search: _toolsHubSearchQuery,
            editionFilter: _toolsHubEdition);

        if (scenarios.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = LocalizationManager.T("ToolsHub.Empty"),
                FontSize = 13,
                Margin = new Thickness(4, 16, 4, 4)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            _toolsHubScenariosHost.Children.Add(empty);
            return;
        }

        var isDark = ThemeManager.CurrentFullTheme?.IsDark == true;
        UpdateToolsHubFilterButtons();

        // Секция «Недавние инструменты» (только при пустом поиске и наличии истории).
        if (string.IsNullOrWhiteSpace(_toolsHubSearchQuery))
        {
            var recent = ToolsHubCatalog.GetRecentItems(isLinux: false, editionFilter: _toolsHubEdition, max: 3);
            if (recent.Count > 0)
            {
                var recHeader = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 2, 0, 8),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var recTitle = new TextBlock
                {
                    Text = LocalizationManager.T("ToolsHub.RecentSection"),
                    FontSize = 13.5,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                recTitle.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
                recHeader.Children.Add(recTitle);
                _toolsHubScenariosHost.Children.Add(recHeader);

                var recWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                foreach (var item in recent)
                    recWrap.Children.Add(BuildToolHubCard(item, isDark));
                _toolsHubScenariosHost.Children.Add(recWrap);
            }
        }

        foreach (var scenario in scenarios)
        {
            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 8),
                VerticalAlignment = VerticalAlignment.Center
            };

            var accentBrush = ParseFrozenBrush(scenario.AccentHex);
            var hIcon = new Path
            {
                Data = Geometry.Parse(scenario.SvgPathData),
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Fill = accentBrush,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var hTitle = new TextBlock
            {
                Text = scenario.GetTitle(),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            hTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

            var countBadge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 1, 7, 1),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = scenario.Items.Count.ToString(),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold
                }
            };
            countBadge.SetResourceReference(Border.BackgroundProperty, "CardBackgroundBrush");
            ((TextBlock)countBadge.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");

            header.Children.Add(hIcon);
            header.Children.Add(hTitle);
            header.Children.Add(countBadge);
            _toolsHubScenariosHost.Children.Add(header);

            var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var item in scenario.Items)
                wrap.Children.Add(BuildToolHubCard(item, isDark));

            _toolsHubScenariosHost.Children.Add(wrap);
        }
    }

    private Border BuildToolHubCard(ToolHubItem item, bool isDark)
    {
        var card = new Border
        {
            Width = 268,
            MinHeight = 112,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(13, 11, 13, 11),
            Margin = new Thickness(0, 0, 10, 10),
            Cursor = Cursors.Hand
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBackgroundBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");

        card.MouseEnter += (_, _) => card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        card.MouseLeave += (_, _) => card.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");
        card.MouseLeftButtonUp += (_, _) =>
        {
            ToolsHubCatalog.RecordUsage(item.Id);
            ResolveToolsHubVm()?.ExecuteToolHubItem(item);
            RebuildToolsHubCards();
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var topRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var iconTint = ParseFrozenBrush(item.AccentHex);
        var iconBgHex = isDark ? "#232B3A" : "#EEF2F7";
        var iconBadge = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Background = ParseFrozenBrush(iconBgHex),
            Child = new Path
            {
                Data = Geometry.Parse(item.SvgPathData),
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Fill = iconTint,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(iconBadge, 0);

        var editionBadge = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 2, 8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
            Background = ParseFrozenBrush(item.IsPro
                ? (isDark ? "#33260F" : "#FFFBEB")
                : (isDark ? "#102E24" : "#ECFDF5")),
            BorderBrush = ParseFrozenBrush(item.IsPro
                ? (isDark ? "#785314" : "#FDE68A")
                : (isDark ? "#1D6B50" : "#A7F3D0")),
            Child = new TextBlock
            {
                Text = LocalizationManager.T(item.IsPro ? "ToolsHub.BadgePro" : "ToolsHub.BadgeFree"),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = ParseFrozenBrush(item.IsPro
                    ? (isDark ? "#FBBF24" : "#B45309")
                    : (isDark ? "#34D399" : "#047857"))
            }
        };
        Grid.SetColumn(editionBadge, 2);

        topRow.Children.Add(iconBadge);
        topRow.Children.Add(editionBadge);
        Grid.SetRow(topRow, 0);

        var title = new TextBlock
        {
            Text = item.GetTitle(),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4)
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetRow(title, 1);

        var desc = new TextBlock
        {
            Text = item.GetDescription(),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        desc.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetRow(desc, 2);

        var footer = new Grid();
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var osText = new TextBlock
        {
            Text = item.WindowsOnly ? LocalizationManager.T("ToolsHub.WindowsOnly") : "Windows + Linux",
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.75
        };
        osText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetColumn(osText, 0);

        var openText = new TextBlock
        {
            Text = LocalizationManager.T("ToolsHub.OpenAction"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        openText.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        Grid.SetColumn(openText, 1);

        footer.Children.Add(osText);
        footer.Children.Add(openText);
        Grid.SetRow(footer, 3);

        root.Children.Add(topRow);
        root.Children.Add(title);
        root.Children.Add(desc);
        root.Children.Add(footer);
        card.Child = root;
        return card;
    }
}
#endif

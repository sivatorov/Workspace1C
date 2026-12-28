#if LINUX
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ShapePath = Avalonia.Controls.Shapes.Path;
using Workspace1C.Localization;
using Workspace1C.Services;
using Workspace1C.Themes;

namespace Workspace1C;

/// <summary>
/// Немодальное окно «Инструменты и ПРО» в стиле Концепта 8 (Avalonia/Linux, #229):
/// паритет с WPF-версией (MainWindow.ToolsHub.cs).
/// </summary>
public partial class MainWindow
{
    private Window? _avaloniaToolsHubWindow;
    private string _avaloniaToolsHubSearchQuery = string.Empty;
    private string _avaloniaToolsHubEdition = ToolsHubCatalog.FilterAll;
    private StackPanel? _avaloniaToolsHubScenariosHost;
    private Button? _avaloniaToolsFilterAllBtn;
    private Button? _avaloniaToolsFilterFreeBtn;
    private Button? _avaloniaToolsFilterProBtn;

    private void OpenAvaloniaToolsHubWindow()
    {
        if (_avaloniaToolsHubWindow is { IsVisible: true })
        {
            _avaloniaToolsHubWindow.Activate();
            return;
        }

        var hostGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*")
        };

        var topGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,10,Auto")
        };

        var searchBox = new TextBox
        {
            Watermark = LocalizationManager.T("ToolsHub.SearchPlaceholder"),
            Text = _avaloniaToolsHubSearchQuery
        };
        searchBox.TextChanged += (_, _) =>
        {
            _avaloniaToolsHubSearchQuery = searchBox.Text ?? string.Empty;
            if (_vm is not null)
                _vm.ToolsHubSearchText = _avaloniaToolsHubSearchQuery;
            RebuildAvaloniaToolsHubCards();
        };
        Grid.SetColumn(searchBox, 0);

        var filterBorder = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(3)
        };
        ThemeBrushes.Bind(filterBorder, Border.BackgroundProperty, "CardBackgroundBrush");
        ThemeBrushes.Bind(filterBorder, Border.BorderBrushProperty, "BorderColorBrush");

        var filterStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        _avaloniaToolsFilterAllBtn = BuildAvaloniaToolsFilterButton(ToolsHubCatalog.FilterAll, "ToolsHub.FilterAll");
        _avaloniaToolsFilterFreeBtn = BuildAvaloniaToolsFilterButton(ToolsHubCatalog.FilterFree, "ToolsHub.FilterFree");
        _avaloniaToolsFilterProBtn = BuildAvaloniaToolsFilterButton(ToolsHubCatalog.FilterPro, "ToolsHub.FilterPro");
        filterStack.Children.Add(_avaloniaToolsFilterAllBtn);
        filterStack.Children.Add(_avaloniaToolsFilterFreeBtn);
        filterStack.Children.Add(_avaloniaToolsFilterProBtn);
        filterBorder.Child = filterStack;
        Grid.SetColumn(filterBorder, 2);

        topGrid.Children.Add(searchBox);
        topGrid.Children.Add(filterBorder);

        var headerStack = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };
        headerStack.Children.Add(topGrid);
        var hintText = new TextBlock
        {
            Text = LocalizationManager.T("ToolsHub.EnterHint"),
            FontSize = 11,
            Opacity = 0.65,
            Margin = new Thickness(2, 0, 0, 0)
        };
        ThemeBrushes.Bind(hintText, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
        headerStack.Children.Add(hintText);

        var headerHost = new Border
        {
            Padding = new Thickness(18, 14, 18, 12),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = headerStack
        };
        ThemeBrushes.Bind(headerHost, Border.BackgroundProperty, "ContentBackgroundColorBrush");
        ThemeBrushes.Bind(headerHost, Border.BorderBrushProperty, "BorderColorBrush");
        Grid.SetRow(headerHost, 0);

        _avaloniaToolsHubScenariosHost = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(18, 12, 18, 18)
        };

        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = _avaloniaToolsHubScenariosHost
        };
        ThemeBrushes.Bind(scroll, ScrollViewer.BackgroundProperty, "ContentBackgroundColorBrush");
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
            Content = hostGrid
        };
        ThemeBrushes.Bind(win, Window.BackgroundProperty, "ContentBackgroundColorBrush");

        EventHandler themeHandler = (_, _) =>
        {
            UpdateAvaloniaToolsFilterButtons();
            RebuildAvaloniaToolsHubCards();
        };
        ThemeManager.ThemeChanged += themeHandler;

        win.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                win.Close();
                args.Handled = true;
            }
            else if (args.Key == Key.Enter && searchBox.IsFocused)
            {
                var first = ToolsHubCatalog.GetScenarios(true, _avaloniaToolsHubSearchQuery, _avaloniaToolsHubEdition)
                    .SelectMany(s => s.Items).FirstOrDefault();
                if (first is not null)
                {
                    ToolsHubCatalog.RecordUsage(first.Id);
                    _vm?.ExecuteToolHubItem(first);
                    RebuildAvaloniaToolsHubCards();
                    args.Handled = true;
                }
            }
        };
        win.Closed += (_, _) =>
        {
            ThemeManager.ThemeChanged -= themeHandler;
            _avaloniaToolsHubWindow = null;
        };

        UpdateAvaloniaToolsFilterButtons();
        RebuildAvaloniaToolsHubCards();

        _avaloniaToolsHubWindow = win;
        win.Show(this);
        searchBox.Focus();
    }

    private Button BuildAvaloniaToolsFilterButton(string filterKey, string labelKey)
    {
        var btn = new Button
        {
            Content = LocalizationManager.T(labelKey),
            Tag = filterKey,
            Padding = new Thickness(11, 5),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        btn.Click += (_, _) =>
        {
            _avaloniaToolsHubEdition = filterKey;
            if (_vm is not null)
                _vm.ToolsHubEditionFilter = filterKey;
            UpdateAvaloniaToolsFilterButtons();
            RebuildAvaloniaToolsHubCards();
        };
        return btn;
    }

    private void UpdateAvaloniaToolsFilterButtons()
    {
        var active = _avaloniaToolsHubEdition;
        var counts = ToolsHubCatalog.GetCounts(isLinux: true, search: _avaloniaToolsHubSearchQuery);
        if (_avaloniaToolsFilterAllBtn is not null)
            _avaloniaToolsFilterAllBtn.Content = $"{LocalizationManager.T("ToolsHub.FilterAll")} ({counts.All})";
        if (_avaloniaToolsFilterFreeBtn is not null)
            _avaloniaToolsFilterFreeBtn.Content = $"{LocalizationManager.T("ToolsHub.FilterFree")} ({counts.Free})";
        if (_avaloniaToolsFilterProBtn is not null)
            _avaloniaToolsFilterProBtn.Content = $"{LocalizationManager.T("ToolsHub.FilterPro")} ({counts.Pro})";

        foreach (var btn in new[] { _avaloniaToolsFilterAllBtn, _avaloniaToolsFilterFreeBtn, _avaloniaToolsFilterProBtn })
        {
            if (btn is null) continue;
            var isCur = string.Equals(btn.Tag as string, active, StringComparison.OrdinalIgnoreCase);
            if (isCur)
            {
                btn.Background = ResolveAvaloniaBrush("AccentBrush", Brushes.SteelBlue);
                btn.Foreground = ResolveAvaloniaBrush("TextOnAccentBrush", Brushes.White);
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.Foreground = ResolveAvaloniaBrush("TextSecondaryColorBrush", Brushes.Gray);
            }
        }
    }

    private void RebuildAvaloniaToolsHubCards()
    {
        if (_avaloniaToolsHubScenariosHost is null)
            return;
        _avaloniaToolsHubScenariosHost.Children.Clear();

        var scenarios = ToolsHubCatalog.GetScenarios(
            isLinux: true,
            search: _avaloniaToolsHubSearchQuery,
            editionFilter: _avaloniaToolsHubEdition);

        if (scenarios.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = LocalizationManager.T("ToolsHub.Empty"),
                FontSize = 13,
                Margin = new Thickness(4, 16, 4, 4)
            };
            ThemeBrushes.Bind(empty, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            _avaloniaToolsHubScenariosHost.Children.Add(empty);
            return;
        }

        var isDark = ThemeManager.CurrentFullTheme?.IsDark == true;
        UpdateAvaloniaToolsFilterButtons();

        if (string.IsNullOrWhiteSpace(_avaloniaToolsHubSearchQuery))
        {
            var recent = ToolsHubCatalog.GetRecentItems(isLinux: true, editionFilter: _avaloniaToolsHubEdition, max: 3);
            if (recent.Count > 0)
            {
                var recTitle = new TextBlock
                {
                    Text = LocalizationManager.T("ToolsHub.RecentSection"),
                    FontSize = 13.5,
                    FontWeight = FontWeight.SemiBold,
                    Margin = new Thickness(0, 2, 0, 8)
                };
                ThemeBrushes.Bind(recTitle, TextBlock.ForegroundProperty, "AccentBrush");
                _avaloniaToolsHubScenariosHost.Children.Add(recTitle);

                var recWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                foreach (var item in recent)
                    recWrap.Children.Add(BuildAvaloniaToolHubCard(item, isDark));
                _avaloniaToolsHubScenariosHost.Children.Add(recWrap);
            }
        }

        foreach (var scenario in scenarios)
        {
            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                Margin = new Thickness(0, 6, 0, 8),
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(new ShapePath
            {
                Data = Geometry.Parse(scenario.SvgPathData),
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Fill = Brush.Parse(scenario.AccentHex),
                VerticalAlignment = VerticalAlignment.Center
            });
            var hTitle = new TextBlock
            {
                Text = scenario.GetTitle(),
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            ThemeBrushes.Bind(hTitle, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
            header.Children.Add(hTitle);

            var countTb = new TextBlock
            {
                Text = scenario.Items.Count.ToString(),
                FontSize = 11,
                FontWeight = FontWeight.SemiBold
            };
            ThemeBrushes.Bind(countTb, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            var countBadge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = countTb
            };
            ThemeBrushes.Bind(countBadge, Border.BackgroundProperty, "CardBackgroundBrush");
            header.Children.Add(countBadge);
            _avaloniaToolsHubScenariosHost.Children.Add(header);

            var wrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var item in scenario.Items)
                wrap.Children.Add(BuildAvaloniaToolHubCard(item, isDark));
            _avaloniaToolsHubScenariosHost.Children.Add(wrap);
        }
    }

    private Border BuildAvaloniaToolHubCard(ToolHubItem item, bool isDark)
    {
        var card = new Border
        {
            Width = 268,
            MinHeight = 112,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(13, 11),
            Margin = new Thickness(0, 0, 10, 10),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        ThemeBrushes.Bind(card, Border.BackgroundProperty, "CardBackgroundBrush");
        ThemeBrushes.Bind(card, Border.BorderBrushProperty, "BorderColorBrush");

        card.PointerEntered += (_, _) => card.BorderBrush = ResolveAvaloniaBrush("AccentBrush", Brushes.SteelBlue);
        card.PointerExited += (_, _) => ThemeBrushes.Bind(card, Border.BorderBrushProperty, "BorderColorBrush");
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            {
                ToolsHubCatalog.RecordUsage(item.Id);
                _vm?.ExecuteToolHubItem(item);
                RebuildAvaloniaToolsHubCards();
            }
        };

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto")
        };

        var topRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Margin = new Thickness(0, 0, 0, 8)
        };
        var iconBadge = new Border
        {
            Width = 30,
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Background = Brush.Parse(isDark ? "#232B3A" : "#EEF2F7"),
            Child = new ShapePath
            {
                Data = Geometry.Parse(item.SvgPathData),
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Fill = Brush.Parse(item.AccentHex),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(iconBadge, 0);

        var editionBadge = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
            Background = Brush.Parse(item.IsPro
                ? (isDark ? "#33260F" : "#FFFBEB")
                : (isDark ? "#102E24" : "#ECFDF5")),
            BorderBrush = Brush.Parse(item.IsPro
                ? (isDark ? "#785314" : "#FDE68A")
                : (isDark ? "#1D6B50" : "#A7F3D0")),
            Child = new TextBlock
            {
                Text = LocalizationManager.T(item.IsPro ? "ToolsHub.BadgePro" : "ToolsHub.BadgeFree"),
                FontSize = 10.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush.Parse(item.IsPro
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
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 4)
        };
        ThemeBrushes.Bind(title, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
        Grid.SetRow(title, 1);

        var desc = new TextBlock
        {
            Text = item.GetDescription(),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        };
        ThemeBrushes.Bind(desc, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
        Grid.SetRow(desc, 2);

        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var osText = new TextBlock
        {
            Text = "Windows + Linux",
            FontSize = 10.5,
            Opacity = 0.75,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(osText, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
        Grid.SetColumn(osText, 0);

        var openText = new TextBlock
        {
            Text = LocalizationManager.T("ToolsHub.OpenAction"),
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(openText, TextBlock.ForegroundProperty, "AccentBrush");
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

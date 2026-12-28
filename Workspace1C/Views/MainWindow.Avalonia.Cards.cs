#if LINUX
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using ShapePath = Avalonia.Controls.Shapes.Path;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C;

/// <summary>
/// Карточный режим отображения списка информационных баз (Avalonia/Linux):
/// паритет с WPF-версией (MainWindow.Cards.cs) — переключатель Таблица/Карточки,
/// сворачиваемые группы, адаптивная сетка карточек, пользовательские и автоподбираемые
/// значки с быстрым выбором по клику, тени, кликабельные теги-фильтры и копирование пути.
/// </summary>
public partial class MainWindow
{
    private const string PathTableIcon = "M3,3H21V5H3V3M3,7H21V9H3V7M3,11H21V13H3V11M3,15H21V17H3V15M3,19H21V21H3V19Z";
    private const string PathGridIcon = "M3,3H11V11H3V3M13,3H21V11H13V3M3,13H11V21H3V13M13,13H21V21H13V13Z";
    private const string PathStarFilled = "M12,17.27L18.18,21L16.54,13.97L22,9.24L14.81,8.62L12,2L9.19,8.62L2,9.24L7.45,13.97L5.82,21L12,17.27Z";
    private const string PathStarOutline = "M12,15.39L8.24,17.66L9.23,13.38L5.91,10.5L10.29,10.13L12,6.09L13.71,10.13L18.09,10.5L14.77,13.38L15.76,17.66M22,9.24L14.81,8.63L12,2L9.19,8.63L2,9.24L7.45,13.97L5.82,21L12,17.27L18.18,21L16.54,13.97L22,9.24Z";
    private const string PathPlayOutline = "M8.5,8.64L13.77,12L8.5,15.36V8.64M6.5,5V19L17.5,12";
    private const string PathWrenchOutline = "M22.7,19L13.6,9.9C14.5,7.6 14,4.9 12.1,3C10.1,1 7.1,0.6 4.7,1.7L9,6L6,9L1.6,4.7C0.4,7.1 0.9,10.1 2.9,12.1C4.8,14 7.5,14.5 9.8,13.6L18.9,22.7C19.3,23.1 19.9,23.1 20.3,22.7L22.6,20.4C23.1,20 23.1,19.3 22.7,19Z";
    private const string PathDotsHorizontal = "M16,12A2,2 0 0,1 18,10A2,2 0 0,1 20,12A2,2 0 0,1 18,14A2,2 0 0,1 16,12M10,12A2,2 0 0,1 12,10A2,2 0 0,1 14,12A2,2 0 0,1 12,14A2,2 0 0,1 10,12M4,12A2,2 0 0,1 6,10A2,2 0 0,1 8,12A2,2 0 0,1 6,14A2,2 0 0,1 4,12Z";
    private const string PathChevronUp = "M7.41,15.41L12,10.83L16.59,15.41L18,14L12,8L6,14L7.41,15.41Z";
    private const string PathChevronDown = "M7.41,8.58L12,13.17L16.59,8.58L18,10L12,16L6,10L7.41,8.58Z";
    private const string PathServerSmall = "M4,1H20A1,1 0 0,1 21,2V6A1,1 0 0,1 20,7H4A1,1 0 0,1 3,6V2A1,1 0 0,1 4,1M4,9H20A1,1 0 0,1 21,10V14A1,1 0 0,1 20,15H4A1,1 0 0,1 3,14V10A1,1 0 0,1 4,9M4,17H20A1,1 0 0,1 21,18V22A1,1 0 0,1 20,23H4A1,1 0 0,1 3,22V18A1,1 0 0,1 4,17Z";
    private const string PathFolderSmall = "M10,4H4C2.89,4 2,4.89 2,6V18A2,2 0 0,0 4,20H20A2,2 0 0,0 22,18V8C22,6.89 21.1,6 20,6H12L10,4Z";
    private const string PathCloudSmall = "M19.35,10.04C18.67,6.59 15.64,4 12,4C9.11,4 6.6,5.64 5.35,8.04C2.34,8.36 0,10.91 0,14A6,6 0 0,0 6,20H19A5,5 0 0,0 24,15C24,12.36 21.95,10.22 19.35,10.04Z";
    private const string PathPinSmall = "M16,12V4H17V2H7V4H8V12L6,14V16H11.2V22H12.8V16H18V14L16,12Z";
    private const string PathCopySmall = "M19,21H8V7H19M19,5H8A2,2 0 0,0 6,7V21A2,2 0 0,0 8,23H19A2,2 0 0,0 21,21V7A2,2 0 0,0 19,5M16,1H4A2,2 0 0,0 2,3V17H4V3H16V1Z";
    private const string PathCheckSmall = "M21,7L9,19L3.5,13.5L4.91,12.09L9,16.17L19.59,5.59L21,7Z";

    private StackPanel? _cardsRootPanel;
    private ScrollViewer? _cardsScrollViewer;
    private double _savedAvaloniaCardsScrollY;
    private bool _cardsRebuildScheduled;
    private bool _cardsEventsHooked;
    private readonly Dictionary<string, Border> _cardBordersByBaseId = new(StringComparer.Ordinal);
    private readonly List<Infobase> _renderedAvaloniaCardsOrder = new();
    private readonly List<GroupNodeViewModel> _observedCardGroups = new();
    private readonly List<Infobase> _observedCardBases = new();
    private Button? _rightPanelBaseIconBtn;
    private ShapePath? _rightPanelBaseIconPath;
    private Infobase? _observedSelectedAvaloniaBase;

    private Control BuildViewModeSwitch()
    {
        var outer = new Border
        {
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(2),
            Margin = new Thickness(0, 0, 4, 0),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(outer, Border.BackgroundProperty, "ContentBackgroundColorBrush");
        ThemeBrushes.Bind(outer, Border.BorderBrushProperty, "BorderColorBrush");

        var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        stack.Children.Add(BuildViewModePill(
            PathTableIcon,
            LocalizationManager.T("Main.ViewTable"),
            LocalizationManager.T("Main.ViewTableTooltip"),
            isCardsButton: false));
        stack.Children.Add(BuildViewModePill(
            PathGridIcon,
            LocalizationManager.T("Main.ViewCards"),
            LocalizationManager.T("Main.ViewCardsTooltip"),
            isCardsButton: true));
        outer.Child = stack;
        return outer;
    }

    /// <summary>Компактный выпадающий чип фильтра типа подключения внутри поля поиска (Концепт 4, #229).</summary>
    private Control BuildSearchConnTypeChip()
    {
        var label = new TextBlock
        {
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        var chevron = new ShapePath
        {
            Data = Geometry.Parse(PathChevronDown),
            Width = 12,
            Height = 12,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var chipBtn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 2),
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { label, chevron }
            }
        };
        ToolTip.SetTip(chipBtn, LocalizationManager.T("Main.FilterAllTypesTooltip"));

        var resetIcon = new ShapePath
        {
            Data = Geometry.Parse("M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z"),
            Width = 9,
            Height = 9,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
        var resetBtn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 2, 5, 2),
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false,
            Content = resetIcon
        };
        ToolTip.SetTip(resetBtn, LocalizationManager.T("Main.FilterResetTooltip"));
        resetBtn.Click += (_, _) =>
        {
            if (_vm is not null)
                _vm.ConnectionTypeFilter = MainViewModel.ConnFilterAll;
        };

        var outer = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(2, 1),
            Margin = new Thickness(4, 0, 2, 0),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { chipBtn, resetBtn }
            }
        };

        void ApplyVisual()
        {
            var active = _vm is not null && _vm.HasActiveConnectionTypeFilter;
            label.Text = _vm?.ConnectionTypeFilterLabel ?? LocalizationManager.T("Main.FilterAllTypes");
            resetBtn.IsVisible = active;
            if (active)
            {
                outer.Background = ResolveAvaloniaBrush("AccentBrush", Brushes.SteelBlue);
                outer.BorderBrush = ResolveAvaloniaBrush("AccentBrush", Brushes.SteelBlue);
                var fg = ResolveAvaloniaBrush("TextOnAccentBrush", Brushes.White);
                label.Foreground = fg;
                chevron.Fill = fg;
                resetIcon.Fill = fg;
            }
            else
            {
                outer.Background = ResolveAvaloniaBrush("ContentBackgroundColorBrush", Brushes.Transparent);
                outer.BorderBrush = ResolveAvaloniaBrush("BorderColorBrush", Brushes.Gray);
                var fg = ResolveAvaloniaBrush("TextSecondaryColorBrush", Brushes.Gray);
                label.Foreground = fg;
                chevron.Fill = fg;
                resetIcon.Fill = fg;
            }
        }

        chipBtn.Click += (_, _) =>
        {
            if (_vm is null) return;
            var menu = new ContextMenu();
            void AddItem(string filterValue, string labelKey)
            {
                var isCur = string.Equals(_vm.ConnectionTypeFilter, filterValue, StringComparison.Ordinal);
                var mi = new MenuItem { Header = (isCur ? "✓ " : "   ") + LocalizationManager.T(labelKey) };
                mi.Click += (_, _) => _vm.ConnectionTypeFilter = filterValue;
                menu.Items.Add(mi);
            }
            AddItem(MainViewModel.ConnFilterAll, "Main.FilterAllTypes");
            AddItem(MainViewModel.ConnFilterFile, "Main.FilterFile");
            AddItem(MainViewModel.ConnFilterServer, "Main.FilterServer");
            AddItem(MainViewModel.ConnFilterWeb, "Main.FilterWeb");
            menu.Open(chipBtn);
        };

        if (_vm is not null)
        {
            PropertyChangedEventHandler handler = (_, e) =>
            {
                if (e.PropertyName is nameof(MainViewModel.ConnectionTypeFilter)
                    or nameof(MainViewModel.HasActiveConnectionTypeFilter)
                    or nameof(MainViewModel.ConnectionTypeFilterLabel))
                    ApplyVisual();
            };
            _vm.PropertyChanged += handler;
            outer.DetachedFromVisualTree += (_, _) => _vm.PropertyChanged -= handler;
        }

        EventHandler themeHandler = (_, _) => ApplyVisual();
        ThemeManager.ThemeChanged += themeHandler;
        outer.DetachedFromVisualTree += (_, _) => ThemeManager.ThemeChanged -= themeHandler;

        ApplyVisual();
        return outer;
    }

    private Button BuildConnFilterPill(string filterValue, string labelKey, string tooltipKey)
    {
        var label = new TextBlock
        {
            Text = LocalizationManager.T(labelKey),
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        var btn = new Button
        {
            Padding = new Thickness(7, 4),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false,
            Content = label
        };
        ToolTip.SetTip(btn, LocalizationManager.T(tooltipKey));

        void ApplyVisual()
        {
            var active = _vm is not null && string.Equals(_vm.ConnectionTypeFilter, filterValue, StringComparison.Ordinal);
            if (active)
            {
                btn.Background = ResolveAvaloniaBrush("AccentBrush", Brushes.Gold);
                label.Foreground = ResolveAvaloniaBrush("AccentTextBrush", Brushes.Black);
            }
            else
            {
                btn.Background = Brushes.Transparent;
                label.Foreground = ResolveAvaloniaBrush("TextSecondaryColorBrush", Brushes.Gray);
            }
        }

        btn.Click += (_, _) =>
        {
            if (_vm is not null)
                _vm.ConnectionTypeFilter = filterValue;
        };

        if (_vm is not null)
        {
            PropertyChangedEventHandler handler = (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.ConnectionTypeFilter))
                    ApplyVisual();
            };
            _vm.PropertyChanged += handler;
            btn.DetachedFromVisualTree += (_, _) => _vm.PropertyChanged -= handler;
        }

        EventHandler themeHandler = (_, _) => ApplyVisual();
        ThemeManager.ThemeChanged += themeHandler;
        btn.DetachedFromVisualTree += (_, _) => ThemeManager.ThemeChanged -= themeHandler;

        ApplyVisual();
        return btn;
    }

    private Button BuildViewModePill(string iconPath, string text, string tooltip, bool isCardsButton)
    {
        var icon = new ShapePath
        {
            Data = Geometry.Parse(iconPath),
            Width = 15,
            Height = 15,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };

        var btn = new Button
        {
            Padding = new Thickness(6, 4),
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false,
            Content = icon
        };
        ToolTip.SetTip(btn, tooltip);

        void ApplyVisual()
        {
            var active = _vm is not null && (_vm.IsCardsView == isCardsButton);
            if (active)
            {
                btn.Background = ResolveAvaloniaBrush("AccentBrush", Brushes.Gold);
                var fg = ResolveAvaloniaBrush("TextOnAccentBrush", Brushes.White);
                icon.Fill = fg;
            }
            else
            {
                btn.Background = Brushes.Transparent;
                var fg = ResolveAvaloniaBrush("TextSecondaryColorBrush", Brushes.Gray);
                icon.Fill = fg;
            }
        }

        btn.Click += (_, _) =>
        {
            if (_vm is null) return;
            _vm.IsCardsView = isCardsButton;
        };

        if (_vm is not null)
        {
            PropertyChangedEventHandler handler = (_, e) =>
            {
                if (e.PropertyName is nameof(MainViewModel.IsCardsView) or nameof(MainViewModel.IsTableView))
                    ApplyVisual();
            };
            _vm.PropertyChanged += handler;
            btn.DetachedFromVisualTree += (_, _) => _vm.PropertyChanged -= handler;
        }

        EventHandler themeHandler = (_, _) => ApplyVisual();
        ThemeManager.ThemeChanged += themeHandler;
        btn.DetachedFromVisualTree += (_, _) => ThemeManager.ThemeChanged -= themeHandler;

        ApplyVisual();
        return btn;
    }

    private Control BuildCardsViewHost()
    {
        _cardsRootPanel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(14, 12, 16, 14)
        };

        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _cardsRootPanel
        };
        _cardsScrollViewer = scroll;
        ThemeBrushes.Bind(scroll, TemplatedControl.BackgroundProperty, "ContentBackgroundColorBrush");
        scroll.Bind(Control.IsVisibleProperty, new Binding(nameof(MainViewModel.IsCardsViewVisible)));

        HookCardsEventsOnce();
        ScheduleAvaloniaCardsRebuild();
        return scroll;
    }

    private void HookCardsEventsOnce()
    {
        if (_cardsEventsHooked || _vm is null)
            return;

        _cardsEventsHooked = true;
        _vm.PropertyChanged += OnAvaloniaCardsVmPropertyChanged;
        _vm.GroupNodes.CollectionChanged += OnAvaloniaCardsGroupNodesChanged;
        _vm.BatchSelectionChanged += OnAvaloniaCardsBatchSelectionChanged;
        ThemeManager.ThemeChanged += OnAvaloniaCardsThemeOrLanguageChanged;
        LocalizationManager.Instance.LanguageChanged += OnAvaloniaCardsThemeOrLanguageChanged;

        Closed += (_, _) =>
        {
            DetachObservedAvaloniaCardGroups();
            DetachObservedAvaloniaCardBases();
            DetachSelectedAvaloniaRightPanelBase();
            if (_vm is not null)
            {
                _vm.PropertyChanged -= OnAvaloniaCardsVmPropertyChanged;
                _vm.GroupNodes.CollectionChanged -= OnAvaloniaCardsGroupNodesChanged;
                _vm.BatchSelectionChanged -= OnAvaloniaCardsBatchSelectionChanged;
            }
            ThemeManager.ThemeChanged -= OnAvaloniaCardsThemeOrLanguageChanged;
            LocalizationManager.Instance.LanguageChanged -= OnAvaloniaCardsThemeOrLanguageChanged;
        };
    }

    private void OnAvaloniaCardsBatchSelectionChanged(object? sender, EventArgs e)
    {
        if (_vm?.IsCardsView == true)
            UpdateAvaloniaCardSelectionVisuals();

        if (_cardsScrollViewer is not null && _savedAvaloniaCardsScrollY > 0)
        {
            var y = _savedAvaloniaCardsScrollY;
            Dispatcher.UIThread.Post(() =>
            {
                if (_cardsScrollViewer is not null)
                    _cardsScrollViewer.Offset = new Vector(_cardsScrollViewer.Offset.X, y);
            }, DispatcherPriority.Loaded);
        }
    }

    private void OnAvaloniaCardsThemeOrLanguageChanged(object? sender, EventArgs e)
    {
        UpdateAvaloniaRightPanelBaseIcon();
        if (_vm?.IsCardsView == true)
            ScheduleAvaloniaCardsRebuild();
    }

    private void OnAvaloniaCardsGroupNodesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_vm?.IsCardsView == true)
            ScheduleAvaloniaCardsRebuild();
    }

    private void OnAvaloniaCardsVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm is null)
            return;

        if (e.PropertyName == nameof(MainViewModel.SelectedInfobase))
        {
            UpdateAvaloniaRightPanelBaseIcon();
            if (_vm.IsCardsView)
                UpdateAvaloniaCardSelectionVisuals();
            return;
        }

        if (e.PropertyName is nameof(MainViewModel.IsCardsView)
            or nameof(MainViewModel.IsTableView))
        {
            if (_cardsScrollViewer is not null && !_vm.IsCardsView)
                _savedAvaloniaCardsScrollY = _cardsScrollViewer.Offset.Y;
            if (_vm.IsCardsView)
                ScheduleAvaloniaCardsRebuild();
            return;
        }

        if (e.PropertyName is nameof(MainViewModel.SearchText)
            or nameof(MainViewModel.IsListModeAll)
            or nameof(MainViewModel.IsListModeFavorites)
            or nameof(MainViewModel.IsListModeRecent)
            or nameof(MainViewModel.IsListModeRunning))
        {
            _vm.NotifyActiveFiltersChanged();
        }

        if (e.PropertyName is nameof(MainViewModel.ShowTags)
            or nameof(MainViewModel.CompactMode)
            or nameof(MainViewModel.GroupByGroup)
            or nameof(MainViewModel.IsListModeAll)
            or nameof(MainViewModel.HasActiveTagFilter)
            or nameof(MainViewModel.ConnectionTypeFilter)
            or nameof(MainViewModel.CardDensity)
            or nameof(MainViewModel.CompactGroupFlow))
        {
            if (_vm.IsCardsView)
                ScheduleAvaloniaCardsRebuild();
        }
    }

    private void ScheduleAvaloniaCardsRebuild()
    {
        if (_cardsRebuildScheduled || _vm is null || !_vm.IsCardsView)
            return;

        _cardsRebuildScheduled = true;
        Dispatcher.UIThread.Post(() =>
        {
            _cardsRebuildScheduled = false;
            RebuildAvaloniaCardsView();
        }, DispatcherPriority.Background);
    }

    private void DetachObservedAvaloniaCardGroups()
    {
        foreach (var g in _observedCardGroups)
        {
            g.PropertyChanged -= OnObservedAvaloniaCardGroupPropertyChanged;
            g.Infobases.CollectionChanged -= OnObservedAvaloniaCardGroupCollectionChanged;
            g.Children.CollectionChanged -= OnObservedAvaloniaCardGroupCollectionChanged;
        }
        _observedCardGroups.Clear();
    }

    private void DetachObservedAvaloniaCardBases()
    {
        foreach (var ib in _observedCardBases)
            ib.PropertyChanged -= OnObservedAvaloniaCardBasePropertyChanged;
        _observedCardBases.Clear();
    }

    private void ObserveAvaloniaCardGroup(GroupNodeViewModel group)
    {
        _observedCardGroups.Add(group);
        group.PropertyChanged += OnObservedAvaloniaCardGroupPropertyChanged;
        group.Infobases.CollectionChanged += OnObservedAvaloniaCardGroupCollectionChanged;
        group.Children.CollectionChanged += OnObservedAvaloniaCardGroupCollectionChanged;
    }

    private void ObserveAvaloniaCardBase(Infobase ib)
    {
        _observedCardBases.Add(ib);
        ib.PropertyChanged += OnObservedAvaloniaCardBasePropertyChanged;
    }

    private void OnObservedAvaloniaCardBasePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(Infobase.Icon)
                or nameof(Infobase.IconColor)
                or nameof(Infobase.IsFavorite)
                or nameof(Infobase.FavoriteHotkeyNumber)
                or nameof(Infobase.IsPinned)
                or nameof(Infobase.IsEnterpriseRunning)
                or nameof(Infobase.IsConfiguratorRunning)
                or nameof(Infobase.Name))
        {
            if (ReferenceEquals(sender, _vm?.SelectedInfobase))
                UpdateAvaloniaRightPanelBaseIcon();
            ScheduleAvaloniaCardsRebuild();
        }
    }

    private Control BuildAvaloniaRightPanelBaseIcon()
    {
        _rightPanelBaseIconPath = new ShapePath
        {
            Width = 20,
            Height = 20,
            Stretch = Stretch.Uniform
        };
        _rightPanelBaseIconBtn = new Button
        {
            Width = 40,
            Height = 40,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false,
            Content = _rightPanelBaseIconPath
        };
        ToolTip.SetTip(_rightPanelBaseIconBtn, LocalizationManager.T("Main.CardQuickIconTooltip"));
        _rightPanelBaseIconBtn.Click += (_, e) =>
        {
            e.Handled = true;
            var ib = _vm?.SelectedInfobase;
            if (ib is null || _rightPanelBaseIconBtn is null)
                return;
            var isDark = string.Equals(ThemeManager.CurrentTheme, ThemeManager.DarkThemeName, StringComparison.Ordinal);
            OpenAvaloniaQuickIconPicker(_rightPanelBaseIconBtn, ib, isDark);
        };
        UpdateAvaloniaRightPanelBaseIcon();
        return _rightPanelBaseIconBtn;
    }

    private void DetachSelectedAvaloniaRightPanelBase()
    {
        if (_observedSelectedAvaloniaBase is not null)
        {
            _observedSelectedAvaloniaBase.PropertyChanged -= OnSelectedAvaloniaRightPanelBaseChanged;
            _observedSelectedAvaloniaBase = null;
        }
    }

    private void OnSelectedAvaloniaRightPanelBaseChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(Infobase.Icon)
                or nameof(Infobase.IconColor)
                or nameof(Infobase.Name)
                or nameof(Infobase.ConfigurationName))
        {
            Dispatcher.UIThread.Post(UpdateAvaloniaRightPanelBaseIcon);
        }
    }

    private void UpdateAvaloniaRightPanelBaseIcon()
    {
        if (_rightPanelBaseIconBtn is null || _rightPanelBaseIconPath is null)
            return;

        var ib = _vm?.SelectedInfobase;
        if (!ReferenceEquals(_observedSelectedAvaloniaBase, ib))
        {
            DetachSelectedAvaloniaRightPanelBase();
            _observedSelectedAvaloniaBase = ib;
            if (_observedSelectedAvaloniaBase is not null)
                _observedSelectedAvaloniaBase.PropertyChanged += OnSelectedAvaloniaRightPanelBaseChanged;
        }

        if (ib is null)
            return;

        var isDark = string.Equals(ThemeManager.CurrentTheme, ThemeManager.DarkThemeName, StringComparison.Ordinal);
        var desc = CardIconResolver.Resolve(ib);
        _rightPanelBaseIconBtn.Background = ParseAvaloniaBrush(isDark ? desc.DarkBackgroundHex : desc.LightBackgroundHex);
        _rightPanelBaseIconPath.Data = Geometry.Parse(desc.SvgPathData);
        _rightPanelBaseIconPath.Fill = ParseAvaloniaBrush(isDark ? desc.DarkForegroundHex : desc.LightForegroundHex);
    }

    private void OnObservedAvaloniaCardGroupPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GroupNodeViewModel.IsExpanded)
            or nameof(GroupNodeViewModel.IsVisible)
            or nameof(GroupNodeViewModel.DisplayName))
        {
            ScheduleAvaloniaCardsRebuild();
        }
    }

    private void OnObservedAvaloniaCardGroupCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => ScheduleAvaloniaCardsRebuild();

    private void RebuildAvaloniaCardsView()
    {
        if (_cardsRootPanel is null || _vm is null || !_vm.IsCardsView)
            return;

        if (_cardsScrollViewer is not null && _cardsScrollViewer.Offset.Y > 0)
            _savedAvaloniaCardsScrollY = _cardsScrollViewer.Offset.Y;

        DetachObservedAvaloniaCardGroups();
        DetachObservedAvaloniaCardBases();
        _cardBordersByBaseId.Clear();
        _renderedAvaloniaCardsOrder.Clear();
        _cardsRootPanel.Children.Clear();

        var isDark = string.Equals(ThemeManager.CurrentTheme, ThemeManager.DarkThemeName, StringComparison.Ordinal);
        var compact = _vm.CompactMode;
        int renderedBases = 0;

        var rootAvailableWidth = ResolveAvaloniaCardsViewportWidth();
        EnsureAvaloniaCardsViewportSizeTracking();
        var rootFlow = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var root in _vm.GroupNodes)
        {
            if (!root.IsVisible)
                continue;

            renderedBases += RenderAvaloniaCardGroupNode(rootFlow, root, depth: 0, isDark: isDark, compact: compact, availableWidth: rootAvailableWidth);
        }
        if (rootFlow.Children.Count > 0)
            _cardsRootPanel.Children.Add(rootFlow);

        if (renderedBases == 0)
        {
            var empty = new TextBlock
            {
                Text = LocalizationManager.T("Main.CardEmpty"),
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 48, 0, 0)
            };
            ThemeBrushes.Bind(empty, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            _cardsRootPanel.Children.Add(empty);
        }

        UpdateAvaloniaCardSelectionVisuals();

        if (_cardsScrollViewer is not null && _savedAvaloniaCardsScrollY > 0)
        {
            var y = _savedAvaloniaCardsScrollY;
            Dispatcher.UIThread.Post(() =>
            {
                if (_cardsScrollViewer is not null)
                    _cardsScrollViewer.Offset = new Vector(_cardsScrollViewer.Offset.X, y);
            }, DispatcherPriority.Loaded);
        }
    }

    private double _lastAvaloniaCardsViewportWidth;
    private bool _avaloniaCardsSizeHooked;

    private double ResolveAvaloniaCardsViewportWidth()
    {
        var w = _cardsScrollViewer?.Viewport.Width ?? 0;
        if (w <= 100)
            w = _cardsScrollViewer?.Bounds.Width ?? 0;
        return Math.Max(320.0, (w > 100 ? w : 1080.0) - 36.0);
    }

    private void EnsureAvaloniaCardsViewportSizeTracking()
    {
        if (_avaloniaCardsSizeHooked || _cardsScrollViewer is null)
            return;
        _avaloniaCardsSizeHooked = true;
        _lastAvaloniaCardsViewportWidth = ResolveAvaloniaCardsViewportWidth();
        _cardsScrollViewer.SizeChanged += (_, _) =>
        {
            if (_vm?.IsCardsView != true)
                return;
            var cur = ResolveAvaloniaCardsViewportWidth();
            if (Math.Abs(cur - _lastAvaloniaCardsViewportWidth) > 24.0)
            {
                _lastAvaloniaCardsViewportWidth = cur;
                ScheduleAvaloniaCardsRebuild();
            }
        };
    }

    private int RenderAvaloniaCardGroupNode(Panel parent, GroupNodeViewModel node, int depth, bool isDark, bool compact, double availableWidth)
    {
        ObserveAvaloniaCardGroup(node);

        var isFlatAllBases = string.Equals(node.Marker, GroupNodeViewModel.AllBasesMarker, StringComparison.Ordinal);
        int count = 0;

        if (isFlatAllBases)
        {
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var ib in ExtractAvaloniaInfobases(node))
            {
                wrap.Children.Add(BuildAvaloniaInfobaseCard(ib, isDark, compact));
                count++;
            }
            if (wrap.Children.Count > 0)
                parent.Children.Add(wrap);
            return count;
        }

        var directBases = ExtractAvaloniaInfobases(node);
        var visibleChildren = node.Children.Where(c => c.IsVisible).ToList();
        var totalBasesInSubtree = CountAvaloniaBasesRecursive(node);

        if (totalBasesInSubtree == 0 && !_vm!.ShowEmptyGroups)
            return 0;

        var cardWidth = _vm is not null && !string.Equals(_vm.CardDensity, "Normal", StringComparison.Ordinal)
            ? _vm.CardItemWidth
            : (compact ? 242.0 : 276.0);
        var cardGap = compact ? 10.0 : 14.0;
        var compactGroupWidth = CardsGroupFlowPlanner.ComputeCompactGroupWidth(
            enableFlowPacking: _vm?.CompactGroupFlow ?? true,
            isExpanded: node.IsExpanded,
            directBaseCount: directBases.Count,
            visibleChildGroupCount: visibleChildren.Count,
            cardWidth: cardWidth,
            cardGap: cardGap,
            availableWidth: availableWidth);
        var isCompactFlow = compactGroupWidth.HasValue;

        var groupSection = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Width = isCompactFlow ? compactGroupWidth!.Value + cardGap : availableWidth,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(
                0,
                depth == 0 ? 4 : 2,
                isCompactFlow ? Math.Max(4, CardsGroupFlowPlanner.GroupHorizontalGap - cardGap) : 0,
                compact ? 6 : 10)
        };

        var header = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, compact ? 5 : 7),
            Margin = new Thickness(0, 0, isCompactFlow ? cardGap : 0, node.IsExpanded ? (compact ? 7 : 10) : 0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Background = node.HeaderBrush
        };
        header.PointerEntered += (_, _) => header.Background = node.HeaderHoverBrush;
        header.PointerExited += (_, _) => header.Background = node.HeaderBrush;
        header.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(header).Properties.IsLeftButtonPressed)
            {
                node.IsExpanded = !node.IsExpanded;
                e.Handled = true;
            }
        };

        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var stripe = new Border
        {
            Width = 4,
            Height = 16,
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = node.HeaderStripeBrush
        };
        Grid.SetColumn(stripe, 0);
        headerGrid.Children.Add(stripe);

        var countText = directBases.Count != totalBasesInSubtree && directBases.Count > 0
            ? $"{directBases.Count} / {totalBasesInSubtree}"
            : totalBasesInSubtree.ToString();

        var countPill = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(7, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Background = ParseAvaloniaBrush(isDark ? "#26FFFFFF" : "#18000000"),
            Child = new TextBlock
            {
                Text = countText,
                FontSize = compact ? 10.5 : 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = node.HeaderTextBrush
            }
        };

        var titleRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = node.DisplayName,
                    FontSize = compact ? 12.5 : 13.5,
                    FontWeight = FontWeight.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = node.HeaderTextBrush
                },
                countPill
            }
        };
        Grid.SetColumn(titleRow, 1);
        headerGrid.Children.Add(titleRow);

        var chevron = new ShapePath
        {
            Data = Geometry.Parse(node.IsExpanded ? PathChevronUp : PathChevronDown),
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
            Fill = node.HeaderTextBrush,
            Opacity = 0.75
        };
        Grid.SetColumn(chevron, 2);
        headerGrid.Children.Add(chevron);

        header.Child = headerGrid;
        groupSection.Children.Add(header);

        if (node.IsExpanded)
        {
            if (directBases.Count > 0)
            {
                var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
                foreach (var ib in directBases)
                {
                    wrap.Children.Add(BuildAvaloniaInfobaseCard(ib, isDark, compact));
                    count++;
                }
                groupSection.Children.Add(wrap);
            }

            if (visibleChildren.Count > 0)
            {
                var childFlow = new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(18, 0, 0, 0)
                };
                var childAvailable = Math.Max(300.0, availableWidth - 18.0);
                foreach (var child in visibleChildren)
                    count += RenderAvaloniaCardGroupNode(childFlow, child, depth + 1, isDark, compact, childAvailable);
                groupSection.Children.Add(childFlow);
            }
        }
        else
        {
            count += totalBasesInSubtree;
        }

        parent.Children.Add(groupSection);
        return count;
    }

    private static List<Infobase> ExtractAvaloniaInfobases(GroupNodeViewModel node)
    {
        var result = new List<Infobase>();
        if (node.Infobases.Count > 0)
        {
            result.AddRange(node.Infobases);
            return result;
        }

        foreach (var item in node.Items)
        {
            if (item is PinnedInfobaseItem pinned)
                result.Add(pinned.Base);
            else if (item is Infobase ib)
                result.Add(ib);
        }
        return result;
    }

    private static int CountAvaloniaBasesRecursive(GroupNodeViewModel node)
    {
        int total = ExtractAvaloniaInfobases(node).Count;
        foreach (var child in node.Children)
        {
            if (child.IsVisible)
                total += CountAvaloniaBasesRecursive(child);
        }
        return total;
    }

    private Border BuildAvaloniaInfobaseCard(Infobase ib, bool isDark, bool compact)
    {
        ObserveAvaloniaCardBase(ib);
        _renderedAvaloniaCardsOrder.Add(ib);

        var iconDesc = CardIconResolver.Resolve(ib);
        var cardWidth = _vm is not null && !string.Equals(_vm.CardDensity, "Normal", StringComparison.Ordinal)
            ? _vm.CardItemWidth
            : (compact ? 242.0 : 276.0);
        var pad = compact || _vm?.IsCardDensityCompact == true ? 10.0 : 12.0;

        var normalShadow = new BoxShadows(new BoxShadow
        {
            OffsetX = 0,
            OffsetY = 2,
            Blur = 8,
            Spread = 0,
            Color = Color.FromArgb((byte)(isDark ? 70 : 18), 0, 0, 0)
        });
        var hoverShadow = new BoxShadows(new BoxShadow
        {
            OffsetX = 0,
            OffsetY = 5,
            Blur = 16,
            Spread = 0,
            Color = Color.FromArgb((byte)(isDark ? 120 : 38), 0, 0, 0)
        });

        var card = new Border
        {
            Width = cardWidth,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(pad),
            Margin = new Thickness(0, 0, compact ? 10 : 14, compact ? 10 : 14),
            BorderThickness = new Thickness(1.5),
            Cursor = new Cursor(StandardCursorType.Hand),
            BoxShadow = normalShadow,
            Tag = ib
        };
        ThemeBrushes.Bind(card, Border.BackgroundProperty, "CardBackgroundBrush");
        ThemeBrushes.Bind(card, Border.BorderBrushProperty, "BorderColorBrush");

        card.PointerEntered += (_, _) =>
        {
            card.BoxShadow = hoverShadow;
            if (!ReferenceEquals(_vm?.SelectedInfobase, ib))
                card.BorderBrush = ResolveAvaloniaBrush("AccentBrush", Brushes.Gold);
        };
        card.PointerExited += (_, _) =>
        {
            card.BoxShadow = normalShadow;
            if (!ReferenceEquals(_vm?.SelectedInfobase, ib))
                card.BorderBrush = ResolveAvaloniaBrush("BorderColorBrush", Brushes.Gray);
        };
        card.PointerPressed += (_, e) =>
        {
            if (_vm is null) return;
            var props = e.GetCurrentPoint(card).Properties;
            if (props.IsLeftButtonPressed)
            {
                if ((e.KeyModifiers & KeyModifiers.Control) != 0)
                {
                    _vm.ToggleBatchSelection(ib, "Ctrl", _renderedAvaloniaCardsOrder, isPinnedSection: false, currentRowSectionIsPinned: false);
                    UpdateAvaloniaCardSelectionVisuals();
                    e.Handled = true;
                    return;
                }
                if ((e.KeyModifiers & KeyModifiers.Shift) != 0)
                {
                    _vm.ToggleBatchSelection(ib, "Shift", _renderedAvaloniaCardsOrder, isPinnedSection: false, currentRowSectionIsPinned: false);
                    UpdateAvaloniaCardSelectionVisuals();
                    e.Handled = true;
                    return;
                }
                if (_vm.BatchSelectedCount > 0)
                    _vm.ClearBatchSelection();
            }

            _vm.SelectedInfobase = ib;
            UpdateAvaloniaCardSelectionVisuals();

            if (props.IsRightButtonPressed)
            {
                OpenAvaloniaCardContextMenu(card);
                e.Handled = true;
            }
            else if (props.IsLeftButtonPressed && e.ClickCount == 2)
            {
                if (_vm.LaunchEnterpriseCommand.CanExecute(null))
                    _vm.LaunchEnterpriseCommand.Execute(null);
                e.Handled = true;
            }
        };

        var root = new StackPanel { Orientation = Orientation.Vertical, Spacing = compact ? 5 : 7 };

        // ---- 1. Шапка: кликабельный значок + название + пин/звезда ----
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var badgeSize = compact ? 34.0 : 40.0;
        var iconBadge = new Button
        {
            Width = badgeSize,
            Height = badgeSize,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(0),
            Background = ParseAvaloniaBrush(isDark ? iconDesc.DarkBackgroundHex : iconDesc.LightBackgroundHex),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false,
            Content = new ShapePath
            {
                Data = Geometry.Parse(iconDesc.SvgPathData),
                Fill = ParseAvaloniaBrush(isDark ? iconDesc.DarkForegroundHex : iconDesc.LightForegroundHex),
                Width = compact ? 18 : 20,
                Height = compact ? 18 : 20,
                Stretch = Stretch.Uniform
            }
        };
        ToolTip.SetTip(iconBadge, LocalizationManager.T("Main.CardQuickIconTooltip"));
        iconBadge.Click += (_, e) =>
        {
            e.Handled = true;
            if (_vm is not null)
            {
                _vm.SelectedInfobase = ib;
                UpdateAvaloniaCardSelectionVisuals();
            }
            OpenAvaloniaQuickIconPicker(iconBadge, ib, isDark);
        };
        Grid.SetColumn(iconBadge, 0);
        headerGrid.Children.Add(iconBadge);

        var nameBlock = new TextBlock
        {
            Text = ib.Name,
            FontSize = compact ? 13 : 14,
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        ThemeBrushes.Bind(nameBlock, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
        ToolTip.SetTip(nameBlock, ib.Name);

        var subtitleText = !string.IsNullOrWhiteSpace(ib.ConfigurationDisplay)
            ? ib.ConfigurationDisplay
            : ib.ConnectionTypeDisplay;
        var subBlock = new TextBlock
        {
            Text = subtitleText,
            FontSize = compact ? 11 : 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        ThemeBrushes.Bind(subBlock, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
        ToolTip.SetTip(subBlock, subtitleText);

        var titleStack = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 1,
            Children = { nameBlock, subBlock }
        };
        Grid.SetColumn(titleStack, 1);
        headerGrid.Children.Add(titleStack);

        var rightBadges = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 3,
            VerticalAlignment = VerticalAlignment.Top
        };

        if (ib.IsPinned)
        {
            var pinIcon = new ShapePath
            {
                Data = Geometry.Parse(PathPinSmall),
                Width = 13,
                Height = 13,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 5, 0, 0),
                Fill = ResolveAvaloniaBrush("AccentBrush", Brushes.Gold)
            };
            ToolTip.SetTip(pinIcon, LocalizationManager.T("Main.CardPinnedTooltip"));
            rightBadges.Children.Add(pinIcon);
        }

        if (ib.IsFavorite && !string.IsNullOrEmpty(ib.FavoriteHotkeyDisplay))
        {
            rightBadges.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(4, 1),
                Margin = new Thickness(0, 4, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Background = ParseAvaloniaBrush(isDark ? "#453008" : "#FEF3C7"),
                Child = new TextBlock
                {
                    Text = $"Alt+{ib.FavoriteHotkeyDisplay}",
                    FontSize = 9.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = ParseAvaloniaBrush(isDark ? "#FCD34D" : "#92400E")
                }
            });
        }

        var favBtn = new Button
        {
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false,
            VerticalAlignment = VerticalAlignment.Top,
            Content = new ShapePath
            {
                Data = Geometry.Parse(ib.IsFavorite ? PathStarFilled : PathStarOutline),
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Fill = ib.IsFavorite
                    ? ParseAvaloniaBrush("#F59E0B")
                    : ResolveAvaloniaBrush("TextSecondaryColorBrush", Brushes.Gray)
            }
        };
        ToolTip.SetTip(favBtn, LocalizationManager.T("Main.CardFavoriteTooltip"));
        favBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (_vm?.ToggleFavoriteForCommand.CanExecute(ib) == true)
            {
                _vm.ToggleFavoriteForCommand.Execute(ib);
                ScheduleAvaloniaCardsRebuild();
            }
        };
        rightBadges.Children.Add(favBtn);
        Grid.SetColumn(rightBadges, 2);
        headerGrid.Children.Add(rightBadges);
        root.Children.Add(headerGrid);

        // ---- 2. Статус запуска + мета-строка ----
        var statusRow = new DockPanel();
        var runningText = CardIconResolver.FormatRunningBadge(ib);
        if (!string.IsNullOrEmpty(runningText))
        {
            var runPill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 2),
                Margin = new Thickness(0, 0, 6, 0),
                Background = ParseAvaloniaBrush(isDark ? "#134232" : "#DCFCE7"),
                Child = new TextBlock
                {
                    Text = $"● {runningText}",
                    FontSize = 10.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = ParseAvaloniaBrush(isDark ? "#34D399" : "#15803D")
                }
            };
            ToolTip.SetTip(runPill, ib.IsRunningTooltip);
            DockPanel.SetDock(runPill, Dock.Left);
            statusRow.Children.Add(runPill);
        }

        var metaBlock = new TextBlock
        {
            Text = CardIconResolver.FormatMetaLine(ib),
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(metaBlock, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
        statusRow.Children.Add(metaBlock);
        root.Children.Add(statusRow);

        // ---- 3. Путь / сервер + кнопка копирования ----
        var connGrid = new Grid();
        connGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        connGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        connGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var connIconPath = ib.Connection.Type switch
        {
            ConnectionType.ClientServer => PathServerSmall,
            ConnectionType.WebServer => PathCloudSmall,
            _ => PathFolderSmall
        };
        var connIcon = new ShapePath
        {
            Data = Geometry.Parse(connIconPath),
            Width = 12,
            Height = 12,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(connIcon, Shape.FillProperty, "TextSecondaryColorBrush");
        Grid.SetColumn(connIcon, 0);
        connGrid.Children.Add(connIcon);

        var connDisplay = !string.IsNullOrWhiteSpace(ib.ServerDatabaseDisplay)
            ? ib.ServerDatabaseDisplay
            : ib.ConnectionPathDisplay;
        var connText = new TextBlock
        {
            Text = connDisplay,
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(connText, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
        ToolTip.SetTip(connText, ib.ConnectionStringDisplay);
        Grid.SetColumn(connText, 1);
        connGrid.Children.Add(connText);

        var copyShape = new ShapePath
        {
            Data = Geometry.Parse(PathCopySmall),
            Width = 12,
            Height = 12,
            Stretch = Stretch.Uniform
        };
        ThemeBrushes.Bind(copyShape, Shape.FillProperty, "TextSecondaryColorBrush");
        var copyBtn = new Button
        {
            Width = 20,
            Height = 20,
            Margin = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false,
            Opacity = 0.65,
            Content = copyShape
        };
        ToolTip.SetTip(copyBtn, LocalizationManager.T("Main.CardCopyPathTooltip"));
        copyBtn.Click += async (_, e) =>
        {
            e.Handled = true;
            try
            {
                var toCopy = !string.IsNullOrWhiteSpace(ib.ConnectionStringDisplay) ? ib.ConnectionStringDisplay : connDisplay;
                if (!string.IsNullOrWhiteSpace(toCopy) && TopLevel.GetTopLevel(this)?.Clipboard is { } clip)
                {
                    await clip.SetTextAsync(toCopy);
                    copyShape.Data = Geometry.Parse(PathCheckSmall);
                    copyShape.Fill = ResolveAvaloniaBrush("SuccessBrush", Brushes.Green);
                    await System.Threading.Tasks.Task.Delay(1200);
                    copyShape.Data = Geometry.Parse(PathCopySmall);
                    copyShape.Fill = ResolveAvaloniaBrush("TextSecondaryColorBrush", Brushes.Gray);
                }
            }
            catch { }
        };
        Grid.SetColumn(copyBtn, 2);
        connGrid.Children.Add(copyBtn);
        root.Children.Add(connGrid);

        // ---- 4. Кликабельные теги ----
        if (_vm?.ShowTags == true && ib.Tags.Count > 0)
        {
            var tagsWrap = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 4, LineSpacing = 4 };
            foreach (var tag in ib.Tags.Take(5))
            {
                var tagName = tag;
                var active = _vm.IsTagFilterActive(tagName);
                var tagLabel = new TextBlock
                {
                    Text = tagName,
                    FontSize = 10.5,
                    FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal
                };
                ThemeBrushes.Bind(tagLabel, TextBlock.ForegroundProperty, active ? "PrimaryDarkBrush" : "TextSecondaryColorBrush");
                var tagBorder = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 2),
                    BorderThickness = new Thickness(1),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = tagLabel
                };
                ThemeBrushes.Bind(tagBorder, Border.BackgroundProperty, active ? "AccentBrush" : "ContentBackgroundColorBrush");
                ThemeBrushes.Bind(tagBorder, Border.BorderBrushProperty, active ? "AccentBrush" : "BorderColorBrush");
                tagBorder.PointerPressed += (_, e) =>
                {
                    if (e.GetCurrentPoint(tagBorder).Properties.IsLeftButtonPressed)
                    {
                        e.Handled = true;
                        if (_vm?.SearchByTagCommand.CanExecute(tagName) == true)
                            _vm.SearchByTagCommand.Execute(tagName);
                    }
                };
                tagsWrap.Children.Add(tagBorder);
            }
            root.Children.Add(tagsWrap);
        }

        // ---- 5. Нижняя строка действий ----
        var actionsGrid = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        actionsGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        actionsGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        actionsGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var playIcon = new ShapePath
        {
            Data = Geometry.Parse(PathPlayOutline),
            Width = 13,
            Height = 13,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(playIcon, Shape.FillProperty, "TextPrimaryColorBrush");

        var enterpriseBtn = CreateAvaloniaCardActionButton(compact, isPrimary: true);
        enterpriseBtn.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                playIcon,
                new TextBlock
                {
                    Text = LocalizationManager.T("Main.CardEnterprise"),
                    FontSize = compact ? 11.5 : 12,
                    FontWeight = FontWeight.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                }
            }
        };
        enterpriseBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (_vm is null) return;
            _vm.SelectedInfobase = ib;
            UpdateAvaloniaCardSelectionVisuals();
            if (_vm.LaunchEnterpriseCommand.CanExecute(null))
                _vm.LaunchEnterpriseCommand.Execute(null);
        };
        Grid.SetColumn(enterpriseBtn, 0);
        actionsGrid.Children.Add(enterpriseBtn);

        var wrenchIcon = new ShapePath
        {
            Data = Geometry.Parse(PathWrenchOutline),
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform
        };
        ThemeBrushes.Bind(wrenchIcon, Shape.FillProperty, "TextPrimaryColorBrush");

        var configBtn = CreateAvaloniaCardActionButton(compact, isPrimary: false);
        configBtn.Margin = new Thickness(6, 0, 0, 0);
        configBtn.Width = compact ? 30 : 34;
        configBtn.IsEnabled = ib.Connection.Type != ConnectionType.WebServer;
        configBtn.Content = wrenchIcon;
        ToolTip.SetTip(configBtn, LocalizationManager.T("Main.CardConfiguratorTooltip"));
        configBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (_vm is null) return;
            _vm.SelectedInfobase = ib;
            UpdateAvaloniaCardSelectionVisuals();
            if (_vm.LaunchConfiguratorCommand.CanExecute(null))
                _vm.LaunchConfiguratorCommand.Execute(null);
        };
        Grid.SetColumn(configBtn, 1);
        actionsGrid.Children.Add(configBtn);

        var dotsIcon = new ShapePath
        {
            Data = Geometry.Parse(PathDotsHorizontal),
            Width = 15,
            Height = 15,
            Stretch = Stretch.Uniform
        };
        ThemeBrushes.Bind(dotsIcon, Shape.FillProperty, "TextPrimaryColorBrush");

        var moreBtn = CreateAvaloniaCardActionButton(compact, isPrimary: false);
        moreBtn.Margin = new Thickness(5, 0, 0, 0);
        moreBtn.Width = compact ? 30 : 34;
        moreBtn.Content = dotsIcon;
        ToolTip.SetTip(moreBtn, LocalizationManager.T("Main.CardMoreTooltip"));
        moreBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (_vm is null) return;
            _vm.SelectedInfobase = ib;
            UpdateAvaloniaCardSelectionVisuals();
            OpenAvaloniaCardContextMenu(moreBtn);
        };
        Grid.SetColumn(moreBtn, 2);
        actionsGrid.Children.Add(moreBtn);

        root.Children.Add(actionsGrid);
        card.Child = root;

        if (!string.IsNullOrEmpty(ib.Id))
            _cardBordersByBaseId[ib.Id] = card;

        return card;
    }

    private void OpenAvaloniaQuickIconPicker(Control anchor, Infobase ib, bool isDark)
    {
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        var panel = new StackPanel { Orientation = Orientation.Vertical, Width = 264, Spacing = 8 };

        var topBar = new DockPanel();
        var title = new TextBlock
        {
            Text = LocalizationManager.T("Connection.GroupAppearance"),
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        ThemeBrushes.Bind(title, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
        var autoBtn = new Button
        {
            Content = LocalizationManager.T("BaseIcon.AutoReset"),
            Padding = new Thickness(8, 2),
            FontSize = 11,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        autoBtn.Click += (_, _) =>
        {
            _vm?.UpdateInfobaseAppearance(ib, string.Empty, string.Empty);
            flyout.Hide();
            ScheduleAvaloniaCardsRebuild();
        };
        DockPanel.SetDock(autoBtn, Dock.Right);
        topBar.Children.Add(autoBtn);
        topBar.Children.Add(title);
        panel.Children.Add(topBar);

        var iconsWrap = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 5, LineSpacing = 5 };
        foreach (var opt in CardIconResolver.Catalog)
        {
            var option = opt;
            var selected = string.Equals(ib.Icon, option.Key, StringComparison.OrdinalIgnoreCase);
            var desc = !string.IsNullOrWhiteSpace(ib.IconColor)
                ? CardIconResolver.ApplyCustomColor(option.Descriptor, ib.IconColor)
                : option.Descriptor;
            var btn = new Button
            {
                Width = 34,
                Height = 34,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(8),
                Cursor = new Cursor(StandardCursorType.Hand),
                Background = ParseAvaloniaBrush(isDark ? desc.DarkBackgroundHex : desc.LightBackgroundHex),
                BorderThickness = new Thickness(selected ? 2 : 1),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Content = new ShapePath
                {
                    Data = Geometry.Parse(desc.SvgPathData),
                    Fill = ParseAvaloniaBrush(isDark ? desc.DarkForegroundHex : desc.LightForegroundHex),
                    Width = 17,
                    Height = 17,
                    Stretch = Stretch.Uniform
                }
            };
            ThemeBrushes.Bind(btn, Button.BorderBrushProperty, selected ? "AccentBrush" : "BorderColorBrush");
            ToolTip.SetTip(btn, LocalizationManager.T(option.LabelKey));
            btn.Click += (_, _) =>
            {
                _vm?.UpdateInfobaseAppearance(ib, option.Key, ib.IconColor);
                flyout.Hide();
                ScheduleAvaloniaCardsRebuild();
            };
            iconsWrap.Children.Add(btn);
        }
        panel.Children.Add(iconsWrap);

        var colorsWrap = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 5, LineSpacing = 4 };
        foreach (var preset in CardIconResolver.ColorPresets)
        {
            var colorOpt = preset;
            var selected = string.Equals(ib.IconColor, colorOpt.Hex, StringComparison.OrdinalIgnoreCase);
            var isAuto = string.IsNullOrEmpty(colorOpt.Hex);
            var swatch = new Button
            {
                Width = isAuto ? 44 : 22,
                Height = 22,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                Cursor = new Cursor(StandardCursorType.Hand),
                BorderThickness = new Thickness(selected ? 2.5 : 1),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Content = isAuto ? new TextBlock { Text = LocalizationManager.T("BaseIcon.AutoReset"), FontSize = 10 } : null
            };
            if (isAuto)
                ThemeBrushes.Bind(swatch, Button.BackgroundProperty, "ContentBackgroundColorBrush");
            else
                swatch.Background = ParseAvaloniaBrush(colorOpt.Hex);
            ThemeBrushes.Bind(swatch, Button.BorderBrushProperty, selected ? "AccentBrush" : "BorderColorBrush");
            ToolTip.SetTip(swatch, LocalizationManager.T(colorOpt.LabelKey));
            swatch.Click += (_, _) =>
            {
                _vm?.UpdateInfobaseAppearance(ib, ib.Icon, colorOpt.Hex);
                flyout.Hide();
                ScheduleAvaloniaCardsRebuild();
            };
            colorsWrap.Children.Add(swatch);
        }
        panel.Children.Add(colorsWrap);

        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }

    private Button CreateAvaloniaCardActionButton(bool compact, bool isPrimary)
    {
        var btn = new Button
        {
            Height = compact ? 28 : 32,
            Padding = isPrimary ? new Thickness(10, 0) : new Thickness(0),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            Focusable = false
        };
        ThemeBrushes.Bind(btn, Button.BackgroundProperty, "ContentBackgroundColorBrush");
        ThemeBrushes.Bind(btn, Button.BorderBrushProperty, "BorderColorBrush");
        ThemeBrushes.Bind(btn, Button.ForegroundProperty, "TextPrimaryColorBrush");
        return btn;
    }

    private void OpenAvaloniaCardContextMenu(Control anchor)
    {
        if (_tree?.ContextMenu is { } cm)
        {
            cm.Open(anchor);
            return;
        }

        if (_vm?.EditInfobaseCommand.CanExecute(null) == true)
            _vm.EditInfobaseCommand.Execute(null);
    }

    private void UpdateAvaloniaCardSelectionVisuals()
    {
        var selectedId = _vm?.SelectedInfobase?.Id;
        var batchIds = _vm?.BatchSelectedIds;
        var accent = ResolveAvaloniaBrush("AccentBrush", Brushes.Gold);
        var normal = ResolveAvaloniaBrush("BorderColorBrush", Brushes.Gray);
        var cardBg = ResolveAvaloniaBrush("CardBackgroundBrush", Brushes.White);
        var batchBg = ResolveAvaloniaBrush("ItemSelectedBrush", Brushes.LightYellow);

        foreach (var kv in _cardBordersByBaseId)
        {
            var isSelected = !string.IsNullOrEmpty(selectedId)
                && string.Equals(kv.Key, selectedId, StringComparison.Ordinal);
            var isBatch = batchIds is not null && batchIds.Contains(kv.Key);
            kv.Value.BorderBrush = (isSelected || isBatch) ? accent : normal;
            kv.Value.Background = isBatch ? batchBg : cardBg;
            kv.Value.BorderThickness = (isSelected || isBatch) ? new Thickness(2) : new Thickness(1.5);
        }
    }

    private static IBrush ResolveAvaloniaBrush(string key, IBrush fallback)
    {
        if (Application.Current is { } app
            && app.TryGetResource(key, app.ActualThemeVariant, out var res)
            && res is IBrush b)
            return b;
        return fallback;
    }

    private static IBrush ParseAvaloniaBrush(string hex)
    {
        try
        {
            return new SolidColorBrush(Color.Parse(hex));
        }
        catch
        {
            return Brushes.Transparent;
        }
    }
}
#endif

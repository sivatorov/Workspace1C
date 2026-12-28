#if WINDOWS
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using MaterialDesignThemes.Wpf;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C;

/// <summary>
/// Карточный режим отображения списка информационных баз (WPF):
/// сворачиваемые заголовки групп, адаптивная сетка карточек (WrapPanel),
/// пользовательские и автоподбираемые значки с быстрым выбором по клику,
/// мягкая тень, бейджи активных сеансов/закрепления/горячих клавиш,
/// кликабельные теги-фильтры, копирование строки подключения и быстрые действия.
/// </summary>
public partial class MainWindow
{
    private MainViewModel? _cardsVm;
    private bool _cardsRebuildScheduled;
    private readonly Dictionary<string, Border> _cardBordersByBaseId = new(StringComparer.Ordinal);
    private readonly List<Infobase> _renderedCardsOrder = new();
    private readonly List<GroupNodeViewModel> _observedCardGroups = new();
    private readonly List<Infobase> _observedCardBases = new();
    private Infobase? _observedSelectedRightPanelBase;
    private Popup? _quickIconPopup;
    private double _savedCardsScrollOffset;
    private Point? _cardDragStartPoint;
    private Infobase? _cardDragBase;
    private const string CardDragDataFormat = "Workspace1C.InfobaseCard";

    private void InitializeCardsView()
    {
        DataContextChanged += (_, _) => AttachCardsViewModel(DataContext as MainViewModel);
        Loaded += (_, _) =>
        {
            AttachCardsViewModel(DataContext as MainViewModel);
            UpdateRightPanelBaseIcon();
            ScheduleCardsRebuild();
        };
        ThemeManager.ThemeChanged += OnCardsThemeOrLanguageChanged;
        LocalizationManager.Instance.LanguageChanged += OnCardsThemeOrLanguageChanged;
        Closed += (_, _) =>
        {
            ThemeManager.ThemeChanged -= OnCardsThemeOrLanguageChanged;
            LocalizationManager.Instance.LanguageChanged -= OnCardsThemeOrLanguageChanged;
            DetachObservedCardGroups();
            DetachObservedCardBases();
            DetachSelectedRightPanelBase();
            if (_cardsVm is not null)
            {
                _cardsVm.PropertyChanged -= OnCardsVmPropertyChanged;
                _cardsVm.GroupNodes.CollectionChanged -= OnCardsGroupNodesChanged;
                _cardsVm.ActiveTagFilters.CollectionChanged -= OnCardsGroupNodesChanged;
                _cardsVm.BatchSelectionChanged -= OnCardsBatchSelectionChanged;
                _cardsVm = null;
            }
        };
    }

    private void AttachCardsViewModel(MainViewModel? vm)
    {
        if (ReferenceEquals(_cardsVm, vm))
            return;

        DetachObservedCardGroups();
        DetachObservedCardBases();
        if (_cardsVm is not null)
        {
            _cardsVm.PropertyChanged -= OnCardsVmPropertyChanged;
            _cardsVm.GroupNodes.CollectionChanged -= OnCardsGroupNodesChanged;
            _cardsVm.ActiveTagFilters.CollectionChanged -= OnCardsGroupNodesChanged;
            _cardsVm.BatchSelectionChanged -= OnCardsBatchSelectionChanged;
        }

        _cardsVm = vm;
        if (_cardsVm is not null)
        {
            _cardsVm.PropertyChanged += OnCardsVmPropertyChanged;
            _cardsVm.GroupNodes.CollectionChanged += OnCardsGroupNodesChanged;
            _cardsVm.ActiveTagFilters.CollectionChanged += OnCardsGroupNodesChanged;
            _cardsVm.BatchSelectionChanged += OnCardsBatchSelectionChanged;
            UpdateRightPanelBaseIcon();
            ScheduleCardsRebuild();
        }
    }

    private void OnCardsThemeOrLanguageChanged(object? sender, EventArgs e)
    {
        UpdateRightPanelBaseIcon();
        if (_cardsVm?.IsCardsView == true)
            ScheduleCardsRebuild();
    }

    private void OnCardsGroupNodesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_cardsVm?.IsCardsView == true)
            ScheduleCardsRebuild();
    }

    private void OnCardsBatchSelectionChanged(object? sender, EventArgs e)
    {
        if (_cardsVm?.IsCardsView == true)
            UpdateCardSelectionVisuals();
    }

    private void OnCardsVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_cardsVm is null)
            return;

        if (e.PropertyName == nameof(MainViewModel.SelectedInfobase))
        {
            UpdateRightPanelBaseIcon();
            if (_cardsVm.IsCardsView)
                UpdateCardSelectionVisuals();
            return;
        }

        if (e.PropertyName is nameof(MainViewModel.IsCardsView)
            or nameof(MainViewModel.IsTableView))
        {
            if (CardsViewScroll is not null)
            {
                if (!_cardsVm.IsCardsView)
                    _savedCardsScrollOffset = CardsViewScroll.VerticalOffset;
            }
            if (ListVerticalBar is not null && _cardsVm.IsCardsView)
                ListVerticalBar.Visibility = Visibility.Collapsed;

            if (_cardsVm.IsCardsView)
                ScheduleCardsRebuild();
            return;
        }

        if (e.PropertyName is nameof(MainViewModel.SearchText)
            or nameof(MainViewModel.ListViewMode)
            or nameof(MainViewModel.IsListModeAll)
            or nameof(MainViewModel.IsListModeFavorites)
            or nameof(MainViewModel.IsListModeRecent)
            or nameof(MainViewModel.IsListModeRunning))
        {
            _cardsVm.NotifyActiveFiltersChanged();
        }

        if (e.PropertyName is nameof(MainViewModel.ShowTags)
            or nameof(MainViewModel.CompactMode)
            or nameof(MainViewModel.GroupByGroup)
            or nameof(MainViewModel.ListViewMode)
            or nameof(MainViewModel.ConnectionTypeFilter)
            or nameof(MainViewModel.CardDensity)
            or nameof(MainViewModel.CompactGroupFlow))
        {
            if (_cardsVm.IsCardsView)
                ScheduleCardsRebuild();
        }
    }

    private void ScheduleCardsRebuild()
    {
        if (_cardsRebuildScheduled || _cardsVm is null || !_cardsVm.IsCardsView)
            return;

        _cardsRebuildScheduled = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            _cardsRebuildScheduled = false;
            RebuildCardsView();
        }));
    }

    private void DetachObservedCardGroups()
    {
        foreach (var g in _observedCardGroups)
        {
            g.PropertyChanged -= OnObservedCardGroupPropertyChanged;
            g.Infobases.CollectionChanged -= OnObservedCardGroupCollectionChanged;
            g.Children.CollectionChanged -= OnObservedCardGroupCollectionChanged;
        }
        _observedCardGroups.Clear();
    }

    private void DetachObservedCardBases()
    {
        foreach (var ib in _observedCardBases)
            ib.PropertyChanged -= OnObservedCardBasePropertyChanged;
        _observedCardBases.Clear();
    }

    private void ObserveCardGroup(GroupNodeViewModel group)
    {
        _observedCardGroups.Add(group);
        group.PropertyChanged += OnObservedCardGroupPropertyChanged;
        group.Infobases.CollectionChanged += OnObservedCardGroupCollectionChanged;
        group.Children.CollectionChanged += OnObservedCardGroupCollectionChanged;
    }

    private void ObserveCardBase(Infobase ib)
    {
        _observedCardBases.Add(ib);
        ib.PropertyChanged += OnObservedCardBasePropertyChanged;
    }

    private void OnObservedCardBasePropertyChanged(object? sender, PropertyChangedEventArgs e)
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
            if (ReferenceEquals(sender, _cardsVm?.SelectedInfobase))
                UpdateRightPanelBaseIcon();
            ScheduleCardsRebuild();
        }
    }

    private void DetachSelectedRightPanelBase()
    {
        if (_observedSelectedRightPanelBase is not null)
        {
            _observedSelectedRightPanelBase.PropertyChanged -= OnSelectedRightPanelBasePropertyChanged;
            _observedSelectedRightPanelBase = null;
        }
    }

    private void OnSelectedRightPanelBasePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName)
            || e.PropertyName is nameof(Infobase.Icon)
                or nameof(Infobase.IconColor)
                or nameof(Infobase.Name)
                or nameof(Infobase.ConfigurationName))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(UpdateRightPanelBaseIcon));
        }
    }

    private void UpdateRightPanelBaseIcon()
    {
        if (RightPanelBaseIconBorder is null || RightPanelBaseIconPath is null)
            return;

        var ib = _cardsVm?.SelectedInfobase;
        if (!ReferenceEquals(_observedSelectedRightPanelBase, ib))
        {
            DetachSelectedRightPanelBase();
            _observedSelectedRightPanelBase = ib;
            if (_observedSelectedRightPanelBase is not null)
                _observedSelectedRightPanelBase.PropertyChanged += OnSelectedRightPanelBasePropertyChanged;
        }

        if (ib is null)
            return;

        var isDark = string.Equals(ThemeManager.CurrentTheme, ThemeManager.DarkThemeName, StringComparison.Ordinal);
        var desc = CardIconResolver.Resolve(ib);
        RightPanelBaseIconBorder.Background = ParseFrozenBrush(isDark ? desc.DarkBackgroundHex : desc.LightBackgroundHex);
        RightPanelBaseIconPath.Data = Geometry.Parse(desc.SvgPathData);
        RightPanelBaseIconPath.Fill = ParseFrozenBrush(isDark ? desc.DarkForegroundHex : desc.LightForegroundHex);
    }

    private void OnRightPanelBaseIcon_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var ib = _cardsVm?.SelectedInfobase;
        if (ib is null || RightPanelBaseIconButton is null)
            return;
        var isDark = string.Equals(ThemeManager.CurrentTheme, ThemeManager.DarkThemeName, StringComparison.Ordinal);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            OpenQuickIconPickerPopup(RightPanelBaseIconButton, ib, isDark)));
    }

    private void OnObservedCardGroupPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(GroupNodeViewModel.IsExpanded)
            or nameof(GroupNodeViewModel.IsVisible)
            or nameof(GroupNodeViewModel.DisplayName))
        {
            ScheduleCardsRebuild();
        }
    }

    private void OnObservedCardGroupCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => ScheduleCardsRebuild();

    private void RebuildCardsView()
    {
        if (CardsRootPanel is null || _cardsVm is null || !_cardsVm.IsCardsView)
            return;

        if (CardsViewScroll is not null && CardsViewScroll.VerticalOffset > 0)
            _savedCardsScrollOffset = CardsViewScroll.VerticalOffset;

        DetachObservedCardGroups();
        DetachObservedCardBases();
        _cardBordersByBaseId.Clear();
        _renderedCardsOrder.Clear();
        CardsRootPanel.Children.Clear();

        var isDark = string.Equals(ThemeManager.CurrentTheme, ThemeManager.DarkThemeName, StringComparison.Ordinal);
        var compact = _cardsVm.CompactMode;
        var rootAvailableWidth = ResolveCardsViewportWidth();
        int renderedBases = 0;

        EnsureCardsViewportSizeTracking();
        var rootFlow = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var root in _cardsVm.GroupNodes)
        {
            if (!root.IsVisible)
                continue;

            renderedBases += RenderCardGroupNode(rootFlow, root, depth: 0, isDark: isDark, compact: compact, availableWidth: rootAvailableWidth);
        }
        if (rootFlow.Children.Count > 0)
            CardsRootPanel.Children.Add(rootFlow);

        if (renderedBases == 0)
        {
            var empty = new TextBlock
            {
                Text = LocalizationManager.T("Main.CardEmpty"),
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 48, 0, 0)
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            CardsRootPanel.Children.Add(empty);
        }

        UpdateCardSelectionVisuals();

        if (CardsViewScroll is not null && _savedCardsScrollOffset > 0)
        {
            var offsetToRestore = _savedCardsScrollOffset;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                CardsViewScroll?.ScrollToVerticalOffset(offsetToRestore)));
        }
    }

    private double _lastCardsViewportWidth;
    private bool _cardsSizeHooked;

    private double ResolveCardsViewportWidth()
    {
        var w = CardsViewScroll?.ViewportWidth ?? 0;
        if (w <= 100)
            w = CardsViewScroll?.ActualWidth ?? 0;
        return Math.Max(320.0, (w > 100 ? w : 1080.0) - 36.0);
    }

    private void EnsureCardsViewportSizeTracking()
    {
        if (_cardsSizeHooked || CardsViewScroll is null)
            return;
        _cardsSizeHooked = true;
        _lastCardsViewportWidth = ResolveCardsViewportWidth();
        CardsViewScroll.SizeChanged += (_, _) =>
        {
            if (_cardsVm?.IsCardsView != true)
                return;
            var cur = ResolveCardsViewportWidth();
            if (Math.Abs(cur - _lastCardsViewportWidth) > 24.0)
            {
                _lastCardsViewportWidth = cur;
                ScheduleCardsRebuild();
            }
        };
    }

    private int RenderCardGroupNode(Panel parent, GroupNodeViewModel node, int depth, bool isDark, bool compact, double availableWidth)
    {
        ObserveCardGroup(node);

        var isFlatAllBases = string.Equals(node.Marker, GroupNodeViewModel.AllBasesMarker, StringComparison.Ordinal);
        int count = 0;

        if (isFlatAllBases)
        {
            var wrap = CreateCardWrapPanel();
            foreach (var ib in ExtractInfobases(node))
            {
                wrap.Children.Add(BuildInfobaseCard(ib, isDark, compact));
                count++;
            }
            if (wrap.Children.Count > 0)
                parent.Children.Add(wrap);
            return count;
        }

        var directBases = ExtractInfobases(node);
        var visibleChildren = node.Children.Where(c => c.IsVisible).ToList();
        var totalBasesInSubtree = CountBasesRecursive(node);

        if (totalBasesInSubtree == 0 && !_cardsVm!.ShowEmptyGroups)
            return 0;

        var cardWidth = _cardsVm is not null && !string.Equals(_cardsVm.CardDensity, "Normal", StringComparison.Ordinal)
            ? _cardsVm.CardItemWidth
            : (compact ? 242.0 : 276.0);
        var cardGap = compact ? 10.0 : 14.0;
        var compactGroupWidth = CardsGroupFlowPlanner.ComputeCompactGroupWidth(
            enableFlowPacking: _cardsVm?.CompactGroupFlow ?? true,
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
            Padding = new Thickness(10, compact ? 5 : 7, 10, compact ? 5 : 7),
            Margin = new Thickness(0, 0, isCompactFlow ? cardGap : 0, node.IsExpanded ? (compact ? 7 : 10) : 0),
            Cursor = Cursors.Hand,
            Background = node.HeaderBrush
        };
        header.MouseEnter += (_, _) => header.Background = node.HeaderHoverBrush;
        header.MouseLeave += (_, _) => header.Background = node.HeaderBrush;
        header.MouseLeftButtonUp += (_, e) =>
        {
            if (e.ClickCount == 1)
            {
                node.IsExpanded = !node.IsExpanded;
                e.Handled = true;
            }
        };

        // Drag & Drop карточек на заголовок группы (перенос базы в группу).
        var canAcceptDrop = string.IsNullOrEmpty(node.Marker);
        if (canAcceptDrop)
        {
            header.AllowDrop = true;
            header.DragOver += (_, e) =>
            {
                if (e.Data.GetDataPresent(CardDragDataFormat))
                {
                    e.Effects = DragDropEffects.Move;
                    header.BorderThickness = new Thickness(1.5);
                    header.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
                }
                else
                {
                    e.Effects = DragDropEffects.None;
                }
                e.Handled = true;
            };
            header.DragLeave += (_, _) =>
            {
                header.BorderThickness = new Thickness(0);
                header.BorderBrush = null;
            };
            header.Drop += (_, e) =>
            {
                header.BorderThickness = new Thickness(0);
                header.BorderBrush = null;
                if (e.Data.GetData(CardDragDataFormat) is Infobase dragged && _cardsVm is not null)
                {
                    var targetPath = node.FullPath ?? string.Empty;
                    if (_cardsVm.BatchSelectedCount > 1 && dragged.IsBatchSelected)
                    {
                        foreach (var selected in _cardsVm.BatchSelectedInfobases)
                            _cardsVm.MoveInfobaseToGroup(selected, targetPath);
                    }
                    else
                    {
                        _cardsVm.MoveInfobaseToGroup(dragged, targetPath);
                    }
                    ScheduleCardsRebuild();
                }
                e.Handled = true;
            };
        }

        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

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

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var titleText = new TextBlock
        {
            Text = node.DisplayName,
            FontSize = compact ? 12.5 : 13.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = node.HeaderTextBrush
        };
        titleRow.Children.Add(titleText);

        var countText = directBases.Count != totalBasesInSubtree && directBases.Count > 0
            ? $"{directBases.Count} / {totalBasesInSubtree}"
            : totalBasesInSubtree.ToString();
        var countPill = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(7, 1, 7, 1),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = ParseFrozenBrush(isDark ? "#26FFFFFF" : "#18000000"),
            Child = new TextBlock
            {
                Text = countText,
                FontSize = compact ? 10.5 : 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = node.HeaderTextBrush
            }
        };
        titleRow.Children.Add(countPill);
        Grid.SetColumn(titleRow, 1);
        headerGrid.Children.Add(titleRow);

        var chevron = new PackIcon
        {
            Kind = node.IsExpanded ? PackIconKind.ChevronUp : PackIconKind.ChevronDown,
            Width = 18,
            Height = 18,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = node.HeaderTextBrush,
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
                var wrap = CreateCardWrapPanel();
                foreach (var ib in directBases)
                {
                    wrap.Children.Add(BuildInfobaseCard(ib, isDark, compact));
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
                    count += RenderCardGroupNode(childFlow, child, depth + 1, isDark, compact, childAvailable);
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

    private static WrapPanel CreateCardWrapPanel()
        => new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };

    private static List<Infobase> ExtractInfobases(GroupNodeViewModel node)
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

    private static int CountBasesRecursive(GroupNodeViewModel node)
    {
        int total = ExtractInfobases(node).Count;
        foreach (var child in node.Children)
        {
            if (child.IsVisible)
                total += CountBasesRecursive(child);
        }
        return total;
    }

    private Border BuildInfobaseCard(Infobase ib, bool isDark, bool compact)
    {
        ObserveCardBase(ib);
        _renderedCardsOrder.Add(ib);

        var iconDesc = CardIconResolver.Resolve(ib);
        var cardWidth = _cardsVm is not null && !string.Equals(_cardsVm.CardDensity, "Normal", StringComparison.Ordinal)
            ? _cardsVm.CardItemWidth
            : (compact ? 242.0 : 276.0);
        var pad = compact || _cardsVm?.IsCardDensityCompact == true ? 10.0 : 12.0;

        var card = new Border
        {
            Width = cardWidth,
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(pad),
            Margin = new Thickness(0, 0, compact ? 10 : 14, compact ? 10 : 14),
            BorderThickness = new Thickness(1.5),
            Cursor = Cursors.Hand,
            Tag = ib,
            Effect = CreateCardShadow(isDark, elevated: false)
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBackgroundBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");

        card.MouseEnter += (_, _) =>
        {
            card.Effect = CreateCardShadow(isDark, elevated: true);
            if (!ReferenceEquals(_cardsVm?.SelectedInfobase, ib))
                card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        };
        card.MouseLeave += (_, _) =>
        {
            card.Effect = CreateCardShadow(isDark, elevated: false);
            if (!ReferenceEquals(_cardsVm?.SelectedInfobase, ib))
                card.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");
        };
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (_cardsVm is null)
                return;
            _cardDragStartPoint = e.GetPosition(card);
            _cardDragBase = ib;

            var mods = Keyboard.Modifiers;
            if ((mods & ModifierKeys.Control) != 0)
            {
                _cardsVm.ToggleBatchSelection(ib, "Ctrl", _renderedCardsOrder, isPinnedSection: false, currentRowSectionIsPinned: false);
                UpdateCardSelectionVisuals();
                e.Handled = true;
                return;
            }
            if ((mods & ModifierKeys.Shift) != 0)
            {
                _cardsVm.ToggleBatchSelection(ib, "Shift", _renderedCardsOrder, isPinnedSection: false, currentRowSectionIsPinned: false);
                UpdateCardSelectionVisuals();
                e.Handled = true;
                return;
            }

            if (_cardsVm.BatchSelectedCount > 0)
                _cardsVm.ClearBatchSelection();

            _cardsVm.SelectedInfobase = ib;
            UpdateCardSelectionVisuals();
            if (e.ClickCount == 2)
            {
                if (_cardsVm.LaunchEnterpriseCommand.CanExecute(null))
                    _cardsVm.LaunchEnterpriseCommand.Execute(null);
                e.Handled = true;
            }
        };
        card.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _cardDragStartPoint is null || !ReferenceEquals(_cardDragBase, ib))
                return;
            var pos = e.GetPosition(card);
            if (Math.Abs(pos.X - _cardDragStartPoint.Value.X) >= SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(pos.Y - _cardDragStartPoint.Value.Y) >= SystemParameters.MinimumVerticalDragDistance)
            {
                _cardDragStartPoint = null;
                var data = new DataObject(CardDragDataFormat, ib);
                DragDrop.DoDragDrop(card, data, DragDropEffects.Move);
                _cardDragBase = null;
            }
        };
        card.MouseLeftButtonUp += (_, _) =>
        {
            _cardDragStartPoint = null;
            _cardDragBase = null;
        };
        card.MouseRightButtonDown += (_, e) =>
        {
            if (_cardsVm is null)
                return;
            _cardsVm.SelectedInfobase = ib;
            UpdateCardSelectionVisuals();
            OpenCardContextMenu(card, ib);
            e.Handled = true;
        };

        var root = new StackPanel { Orientation = Orientation.Vertical };

        // ---- 1. Шапка: кликабельный значок (быстрый выбор иконки) + название + пин/звезда ----
        var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, compact ? 6 : 8) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badgeSize = compact ? 34.0 : 40.0;
        var iconBg = ParseFrozenBrush(isDark ? iconDesc.DarkBackgroundHex : iconDesc.LightBackgroundHex);
        var iconFg = ParseFrozenBrush(isDark ? iconDesc.DarkForegroundHex : iconDesc.LightForegroundHex);
        var iconBadgeBorder = new Border
        {
            Width = badgeSize,
            Height = badgeSize,
            CornerRadius = new CornerRadius(10),
            Background = iconBg,
            Child = new Path
            {
                Data = Geometry.Parse(iconDesc.SvgPathData),
                Fill = iconFg,
                Width = compact ? 18 : 20,
                Height = compact ? 18 : 20,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        var iconBadge = new Button
        {
            Width = badgeSize,
            Height = badgeSize,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 10, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = Cursors.Hand,
            Focusable = false,
            ToolTip = LocalizationManager.T("Main.CardQuickIconTooltip"),
            Content = iconBadgeBorder
        };
        // Открываем попап в Click (после MouseLeftButtonUp) + через BeginInvoke,
        // иначе WPF закрывает Popup(StaysOpen=false) в том же цикле нажатия мыши.
        iconBadge.PreviewMouseLeftButtonDown += (_, e) =>
        {
            // Не даём клику по значку всплыть до карточки (иначе двойной клик запустит базу).
            if (_cardsVm is not null)
            {
                _cardsVm.SelectedInfobase = ib;
                UpdateCardSelectionVisuals();
            }
        };
        iconBadge.Click += (_, e) =>
        {
            e.Handled = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                OpenQuickIconPickerPopup(iconBadge, ib, isDark)));
        };
        Grid.SetColumn(iconBadge, 0);
        headerGrid.Children.Add(iconBadge);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var nameBlock = new TextBlock
        {
            Text = ib.Name,
            FontSize = compact ? 13 : 14,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = ib.Name
        };
        nameBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        titleStack.Children.Add(nameBlock);

        var subtitleText = !string.IsNullOrWhiteSpace(ib.ConfigurationDisplay)
            ? ib.ConfigurationDisplay
            : ib.ConnectionTypeDisplay;
        var subBlock = new TextBlock
        {
            Text = subtitleText,
            FontSize = compact ? 11 : 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0),
            ToolTip = subtitleText
        };
        subBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        titleStack.Children.Add(subBlock);
        Grid.SetColumn(titleStack, 1);
        headerGrid.Children.Add(titleStack);

        var rightBadges = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top
        };

        if (ib.IsPinned)
        {
            var pinIcon = new PackIcon
            {
                Kind = PackIconKind.Pin,
                Width = 14,
                Height = 14,
                Margin = new Thickness(0, 5, 3, 0),
                ToolTip = LocalizationManager.T("Main.CardPinnedTooltip")
            };
            pinIcon.SetResourceReference(PackIcon.ForegroundProperty, "AccentBrush");
            rightBadges.Children.Add(pinIcon);
        }

        if (ib.IsFavorite && !string.IsNullOrEmpty(ib.FavoriteHotkeyDisplay))
        {
            var hkPill = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(4, 1, 4, 1),
                Margin = new Thickness(0, 4, 2, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Background = ParseFrozenBrush(isDark ? "#453008" : "#FEF3C7"),
                Child = new TextBlock
                {
                    Text = $"Alt+{ib.FavoriteHotkeyDisplay}",
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ParseFrozenBrush(isDark ? "#FCD34D" : "#92400E")
                }
            };
            rightBadges.Children.Add(hkPill);
        }

        var favBtn = new Button
        {
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Focusable = false,
            VerticalAlignment = VerticalAlignment.Top,
            ToolTip = LocalizationManager.T("Main.CardFavoriteTooltip"),
            Content = new PackIcon
            {
                Kind = ib.IsFavorite ? PackIconKind.Star : PackIconKind.StarOutline,
                Width = 17,
                Height = 17,
                Foreground = ib.IsFavorite
                    ? ParseFrozenBrush("#F59E0B")
                    : (TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray)
            }
        };
        favBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (_cardsVm?.ToggleFavoriteForCommand.CanExecute(ib) == true)
            {
                _cardsVm.ToggleFavoriteForCommand.Execute(ib);
                ScheduleCardsRebuild();
            }
        };
        rightBadges.Children.Add(favBtn);
        Grid.SetColumn(rightBadges, 2);
        headerGrid.Children.Add(rightBadges);
        root.Children.Add(headerGrid);

        // ---- 2. Статус запуска + мета-строка (платформа · последний запуск) ----
        var statusRow = new DockPanel { Margin = new Thickness(0, 0, 0, compact ? 4 : 6) };
        var runningText = CardIconResolver.FormatRunningBadge(ib);
        if (!string.IsNullOrEmpty(runningText))
        {
            var runPill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 6, 0),
                Background = ParseFrozenBrush(isDark ? "#134232" : "#DCFCE7"),
                ToolTip = ib.IsRunningTooltip,
                Child = new TextBlock
                {
                    Text = $"● {runningText}",
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = ParseFrozenBrush(isDark ? "#34D399" : "#15803D")
                }
            };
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
        metaBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        statusRow.Children.Add(metaBlock);
        root.Children.Add(statusRow);

        // ---- 3. Путь / сервер + кнопка быстрого копирования ----
        var connRow = new Grid { Margin = new Thickness(0, 0, 0, compact ? 6 : 8) };
        connRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        connRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        connRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var connIcon = new PackIcon
        {
            Kind = ib.Connection.Type switch
            {
                ConnectionType.ClientServer => PackIconKind.ServerNetwork,
                ConnectionType.WebServer => PackIconKind.CloudOutline,
                _ => PackIconKind.FolderOutline
            },
            Width = 13,
            Height = 13,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        connIcon.SetResourceReference(PackIcon.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetColumn(connIcon, 0);
        connRow.Children.Add(connIcon);

        var connDisplay = !string.IsNullOrWhiteSpace(ib.ServerDatabaseDisplay)
            ? ib.ServerDatabaseDisplay
            : ib.ConnectionPathDisplay;
        var connText = new TextBlock
        {
            Text = connDisplay,
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = ib.ConnectionStringDisplay
        };
        connText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetColumn(connText, 1);
        connRow.Children.Add(connText);

        var copyIcon = new PackIcon { Kind = PackIconKind.ContentCopy, Width = 12, Height = 12 };
        copyIcon.SetResourceReference(PackIcon.ForegroundProperty, "TextSecondaryBrush");
        var copyBtn = new Button
        {
            Width = 20,
            Height = 20,
            Margin = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Focusable = false,
            Opacity = 0.65,
            ToolTip = LocalizationManager.T("Main.CardCopyPathTooltip"),
            Content = copyIcon
        };
        copyBtn.Click += (_, e) =>
        {
            e.Handled = true;
            try
            {
                var toCopy = !string.IsNullOrWhiteSpace(ib.ConnectionStringDisplay) ? ib.ConnectionStringDisplay : connDisplay;
                if (!string.IsNullOrWhiteSpace(toCopy))
                {
                    Clipboard.SetText(toCopy);
                    copyIcon.Kind = PackIconKind.Check;
                    copyIcon.SetResourceReference(PackIcon.ForegroundProperty, "SuccessBrush");
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                    t.Tick += (_, _) =>
                    {
                        t.Stop();
                        copyIcon.Kind = PackIconKind.ContentCopy;
                        copyIcon.SetResourceReference(PackIcon.ForegroundProperty, "TextSecondaryBrush");
                    };
                    t.Start();
                }
            }
            catch { }
        };
        Grid.SetColumn(copyBtn, 2);
        connRow.Children.Add(copyBtn);
        root.Children.Add(connRow);

        // ---- 4. Кликабельные теги (переключают фильтр по тегу) ----
        if (_cardsVm?.ShowTags == true && ib.Tags.Count > 0)
        {
            var tagsWrap = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, compact ? 6 : 8) };
            foreach (var tag in ib.Tags.Take(5))
            {
                var tagName = tag;
                var active = _cardsVm.IsTagFilterActive(tagName);
                var tagBorder = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(6, 2, 6, 2),
                    Margin = new Thickness(0, 0, 4, 4),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                tagBorder.SetResourceReference(Border.BackgroundProperty, active ? "AccentBrush" : "ContentBackgroundBrush");
                tagBorder.SetResourceReference(Border.BorderBrushProperty, active ? "AccentBrush" : "BorderBrushColor");
                var tagLabel = new TextBlock
                {
                    Text = tagName,
                    FontSize = 10.5,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal
                };
                tagLabel.SetResourceReference(TextBlock.ForegroundProperty, active ? "PrimaryDarkBrush" : "TextSecondaryBrush");
                tagBorder.Child = tagLabel;
                tagBorder.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    if (_cardsVm?.SearchByTagCommand.CanExecute(tagName) == true)
                        _cardsVm.SearchByTagCommand.Execute(tagName);
                };
                tagsWrap.Children.Add(tagBorder);
            }
            root.Children.Add(tagsWrap);
        }

        // ---- 5. Нижняя строка действий: Предприятие + Конфигуратор + Ещё ----
        var actionsGrid = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        actionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var enterpriseBtn = CreateCardActionButton(compact, isPrimary: true);
        enterpriseBtn.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new PackIcon { Kind = PackIconKind.PlayOutline, Width = 15, Height = 15, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = LocalizationManager.T("Main.CardEnterprise"), FontSize = compact ? 11.5 : 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }
            }
        };
        enterpriseBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (_cardsVm is null) return;
            _cardsVm.SelectedInfobase = ib;
            UpdateCardSelectionVisuals();
            if (_cardsVm.LaunchEnterpriseCommand.CanExecute(null))
                _cardsVm.LaunchEnterpriseCommand.Execute(null);
        };
        Grid.SetColumn(enterpriseBtn, 0);
        actionsGrid.Children.Add(enterpriseBtn);

        var configBtn = CreateCardActionButton(compact, isPrimary: false);
        configBtn.Margin = new Thickness(6, 0, 0, 0);
        configBtn.Width = compact ? 30 : 34;
        configBtn.ToolTip = LocalizationManager.T("Main.CardConfiguratorTooltip");
        configBtn.IsEnabled = ib.Connection.Type != ConnectionType.WebServer;
        configBtn.Content = new PackIcon { Kind = PackIconKind.WrenchOutline, Width = 15, Height = 15 };
        configBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (_cardsVm is null) return;
            _cardsVm.SelectedInfobase = ib;
            UpdateCardSelectionVisuals();
            if (_cardsVm.LaunchConfiguratorCommand.CanExecute(null))
                _cardsVm.LaunchConfiguratorCommand.Execute(null);
        };
        Grid.SetColumn(configBtn, 1);
        actionsGrid.Children.Add(configBtn);

        var moreBtn = CreateCardActionButton(compact, isPrimary: false);
        moreBtn.Margin = new Thickness(5, 0, 0, 0);
        moreBtn.Width = compact ? 30 : 34;
        moreBtn.ToolTip = LocalizationManager.T("Main.CardMoreTooltip");
        moreBtn.Content = new PackIcon { Kind = PackIconKind.DotsHorizontal, Width = 16, Height = 16 };
        moreBtn.Click += (_, e) =>
        {
            e.Handled = true;
            if (_cardsVm is null) return;
            _cardsVm.SelectedInfobase = ib;
            UpdateCardSelectionVisuals();
            OpenCardContextMenu(moreBtn, ib);
        };
        Grid.SetColumn(moreBtn, 2);
        actionsGrid.Children.Add(moreBtn);

        root.Children.Add(actionsGrid);
        card.Child = root;

        if (!string.IsNullOrEmpty(ib.Id))
            _cardBordersByBaseId[ib.Id] = card;

        return card;
    }

    private void OpenQuickIconPickerPopup(UIElement anchor, Infobase ib, bool isDark)
    {
        if (_quickIconPopup is not null)
            _quickIconPopup.IsOpen = false;

        var panel = new StackPanel { Orientation = Orientation.Vertical, Width = 264 };

        var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var title = new TextBlock
        {
            Text = LocalizationManager.T("Connection.GroupAppearance"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var autoBtn = new Button
        {
            Content = LocalizationManager.T("BaseIcon.AutoReset"),
            Padding = new Thickness(8, 2, 8, 2),
            FontSize = 11,
            Cursor = Cursors.Hand,
            Focusable = false
        };
        autoBtn.SetResourceReference(Button.StyleProperty, "SecondaryButton");
        autoBtn.Click += (_, _) =>
        {
            _cardsVm?.UpdateInfobaseAppearance(ib, string.Empty, string.Empty);
            if (_quickIconPopup is not null) _quickIconPopup.IsOpen = false;
            ScheduleCardsRebuild();
        };
        DockPanel.SetDock(autoBtn, Dock.Right);
        topBar.Children.Add(autoBtn);
        topBar.Children.Add(title);
        panel.Children.Add(topBar);

        var iconsWrap = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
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
                Margin = new Thickness(0, 0, 5, 5),
                Padding = new Thickness(0),
                Cursor = Cursors.Hand,
                Focusable = false,
                ToolTip = LocalizationManager.T(option.LabelKey),
                Background = ParseFrozenBrush(isDark ? desc.DarkBackgroundHex : desc.LightBackgroundHex),
                BorderThickness = new Thickness(selected ? 2 : 1),
                Content = new Path
                {
                    Data = Geometry.Parse(desc.SvgPathData),
                    Fill = ParseFrozenBrush(isDark ? desc.DarkForegroundHex : desc.LightForegroundHex),
                    Width = 17,
                    Height = 17,
                    Stretch = Stretch.Uniform
                }
            };
            btn.SetResourceReference(Button.BorderBrushProperty, selected ? "AccentBrush" : "BorderBrushColor");
            btn.Click += (_, _) =>
            {
                _cardsVm?.UpdateInfobaseAppearance(ib, option.Key, ib.IconColor);
                if (_quickIconPopup is not null) _quickIconPopup.IsOpen = false;
                ScheduleCardsRebuild();
            };
            iconsWrap.Children.Add(btn);
        }
        panel.Children.Add(iconsWrap);

        var colorsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var preset in CardIconResolver.ColorPresets)
        {
            var colorOpt = preset;
            var selected = string.Equals(ib.IconColor, colorOpt.Hex, StringComparison.OrdinalIgnoreCase);
            var isAuto = string.IsNullOrEmpty(colorOpt.Hex);
            var swatch = new Button
            {
                Width = isAuto ? 44 : 22,
                Height = 22,
                Margin = new Thickness(0, 0, 5, 4),
                Padding = new Thickness(0),
                Cursor = Cursors.Hand,
                Focusable = false,
                ToolTip = LocalizationManager.T(colorOpt.LabelKey),
                BorderThickness = new Thickness(selected ? 2.5 : 1),
                Background = isAuto
                    ? (TryFindResource("ContentBackgroundBrush") as Brush ?? Brushes.Transparent)
                    : ParseFrozenBrush(colorOpt.Hex),
                Content = isAuto ? new TextBlock { Text = LocalizationManager.T("BaseIcon.AutoReset"), FontSize = 10 } : null
            };
            swatch.SetResourceReference(Button.BorderBrushProperty, selected ? "AccentBrush" : "BorderBrushColor");
            swatch.Click += (_, _) =>
            {
                _cardsVm?.UpdateInfobaseAppearance(ib, ib.Icon, colorOpt.Hex);
                if (_quickIconPopup is not null) _quickIconPopup.IsOpen = false;
                ScheduleCardsRebuild();
            };
            colorsWrap.Children.Add(swatch);
        }
        panel.Children.Add(colorsWrap);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12),
            BorderThickness = new Thickness(1),
            Child = panel,
            Effect = CreateCardShadow(isDark, elevated: true)
        };
        frame.SetResourceReference(Border.BackgroundProperty, "CardBackgroundBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");

        _quickIconPopup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 4,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Child = frame
        };
        _quickIconPopup.IsOpen = true;
    }

    private static DropShadowEffect CreateCardShadow(bool isDark, bool elevated)
    {
        return new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = elevated ? 16 : 8,
            ShadowDepth = elevated ? 4 : 2,
            Direction = 270,
            Opacity = isDark ? (elevated ? 0.45 : 0.25) : (elevated ? 0.14 : 0.06)
        };
    }

    private Button CreateCardActionButton(bool compact, bool isPrimary)
    {
        var btn = new Button
        {
            Height = compact ? 28 : 32,
            Padding = isPrimary ? new Thickness(10, 0, 10, 0) : new Thickness(0),
            Cursor = Cursors.Hand,
            Focusable = false,
            BorderThickness = new Thickness(1)
        };
        btn.SetResourceReference(Button.BackgroundProperty, "ContentBackgroundBrush");
        btn.SetResourceReference(Button.BorderBrushProperty, "BorderBrushColor");
        btn.SetResourceReference(Button.ForegroundProperty, "TextPrimaryBrush");

        var template = new ControlTemplate(typeof(Button));
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.Name = "BtnBorder";
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Button.Background)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding(nameof(Button.BorderBrush)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding(nameof(Button.BorderThickness)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding(nameof(Button.Padding)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });

        var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        contentFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        contentFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        borderFactory.AppendChild(contentFactory);
        template.VisualTree = borderFactory;

        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("AccentBrush"), "BtnBorder"));
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("ItemHoverBrush"), "BtnBorder"));
        template.Triggers.Add(hoverTrigger);

        var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "BtnBorder"));
        template.Triggers.Add(disabledTrigger);

        btn.Template = template;
        return btn;
    }

    private void OpenCardContextMenu(FrameworkElement anchor, Infobase ib)
    {
        if (MainTree?.ContextMenu is { } cm)
        {
            cm.PlacementTarget = anchor;
            cm.IsOpen = true;
            return;
        }

        if (_cardsVm?.EditInfobaseCommand.CanExecute(null) == true)
            _cardsVm.EditInfobaseCommand.Execute(null);
    }

    private void UpdateCardSelectionVisuals()
    {
        var selectedId = _cardsVm?.SelectedInfobase?.Id;
        var batchIds = _cardsVm?.BatchSelectedIds;
        foreach (var kv in _cardBordersByBaseId)
        {
            var isSelected = !string.IsNullOrEmpty(selectedId)
                && string.Equals(kv.Key, selectedId, StringComparison.Ordinal);
            var isBatch = batchIds is not null && batchIds.Contains(kv.Key);
            kv.Value.SetResourceReference(Border.BorderBrushProperty, (isSelected || isBatch) ? "AccentBrush" : "BorderBrushColor");
            kv.Value.SetResourceReference(Border.BackgroundProperty, isBatch ? "ItemSelectedBrush" : "CardBackgroundBrush");
            kv.Value.BorderThickness = (isSelected || isBatch) ? new Thickness(2) : new Thickness(1.5);
        }
    }

    private void OnConnTypeChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.ContextMenu is { } menu)
        {
            menu.PlacementTarget = btn;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void OnConnTypeReset_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.ConnectionTypeFilter = MainViewModel.ConnFilterAll;
    }

    private static SolidColorBrush ParseFrozenBrush(string hex)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
        catch
        {
            return Brushes.Transparent;
        }
    }
}
#endif

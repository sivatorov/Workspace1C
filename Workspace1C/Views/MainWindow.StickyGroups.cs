#if WINDOWS
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Workspace1C.Services;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    public partial class MainWindow
    {
        private IReadOnlyList<GroupNodeViewModel> _lastStickyChain = Array.Empty<GroupNodeViewModel>();

        /// <summary>
        /// Обновляет закреплённую полосу родительских групп над списком баз при прокрутке (issue #243).
        /// </summary>
        private void RefreshStickyGroupHeaders()
        {
            if (StickyGroupHeadersPanel is null || MainTree is null || _viewModel is null)
                return;

            var enabled = _viewModel.StickyGroupHeaders && !_viewModel.IsCardsView && _viewModel.GroupByGroup;
            var scroll = FindVisualChild<ScrollViewer>(MainTree);
            var offset = scroll?.VerticalOffset ?? 0.0;

            if (!enabled || offset <= 2.0)
            {
                ClearStickyGroupHeaders();
                return;
            }

            // Определяем верхний видимый элемент дерева под зоной закреплённых заголовков.
            var probeY = StickyGroupHeadersPanel.Visibility == Visibility.Visible
                ? Math.Max(6.0, StickyGroupHeadersPanel.ActualHeight + 4.0)
                : 6.0;
            var topItem = FindTopVisibleTreeItemData(probeY) ?? GetTopVisibleRowData();
            var chain = StickyGroupHeaderPlanner.ResolveChain(MainTree.ItemsSource, topItem, enabled, offset);

            if (chain.Count == 0)
            {
                ClearStickyGroupHeaders();
                return;
            }

            if (StickyGroupHeadersPanel.Visibility == Visibility.Visible
                && StickyGroupHeaderPlanner.AreSameChain(_lastStickyChain, chain))
            {
                return;
            }

            _lastStickyChain = chain;
            StickyGroupHeadersPanel.Children.Clear();

            var compact = _viewModel.CompactMode;
            for (var depth = 0; depth < chain.Count; depth++)
            {
                var group = chain[depth];
                StickyGroupHeadersPanel.Children.Add(BuildStickyGroupHeaderBar(group, depth, compact));
            }

            StickyGroupHeadersPanel.Visibility = Visibility.Visible;
        }

        private void ClearStickyGroupHeaders()
        {
            if (StickyGroupHeadersPanel is null)
                return;
            if (_lastStickyChain.Count > 0)
                _lastStickyChain = Array.Empty<GroupNodeViewModel>();
            if (StickyGroupHeadersPanel.Children.Count > 0)
                StickyGroupHeadersPanel.Children.Clear();
            StickyGroupHeadersPanel.Visibility = Visibility.Collapsed;
        }

        private object? FindTopVisibleTreeItemData(double probeY)
        {
            if (MainTree is null || MainTree.ActualWidth <= 0 || MainTree.ActualHeight <= 0)
                return null;

            var hitPoint = new Point(Math.Min(120.0, MainTree.ActualWidth * 0.25), Math.Min(probeY, MainTree.ActualHeight - 2.0));
            DependencyObject? hit = null;
            VisualTreeHelper.HitTest(
                MainTree,
                null,
                result =>
                {
                    hit = result.VisualHit;
                    return HitTestResultBehavior.Stop;
                },
                new PointHitTestParameters(hitPoint));

            var current = hit;
            while (current is not null && !ReferenceEquals(current, MainTree))
            {
                if (current is TreeViewItem tvi && tvi.DataContext is not null)
                    return tvi.DataContext;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        private Border BuildStickyGroupHeaderBar(GroupNodeViewModel group, int depth, bool compact)
        {
            var stripe = new Border
            {
                Width = 3,
                CornerRadius = new CornerRadius(1.5),
                Background = group.HeaderStripeBrush,
                Margin = new Thickness(0, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Stretch
            };

            var nameText = new TextBlock
            {
                Text = group.DisplayName,
                FontWeight = FontWeights.SemiBold,
                FontSize = compact ? 12 : 13,
                Foreground = group.HeaderTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var countText = new TextBlock
            {
                Text = group.GroupCountSuffix,
                FontSize = compact ? 11 : 12,
                Foreground = group.HeaderTextBrush,
                Opacity = 0.85,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(stripe);
            content.Children.Add(nameText);
            content.Children.Add(countText);

            var bar = new Border
            {
                Background = group.HeaderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(10 + depth * 18, compact ? 3 : 5, 10, compact ? 3 : 5),
                Cursor = Cursors.Hand,
                Child = content
            };
            bar.SetResourceReference(Border.BorderBrushProperty, "BorderBrushColor");

            bar.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                ScrollToGroupNode(group, depth);
            };

            return bar;
        }

        private void ScrollToGroupNode(GroupNodeViewModel target, int depth)
        {
            if (MainTree is null)
                return;

            var scroll = FindVisualChild<ScrollViewer>(MainTree);
            var compact = _viewModel?.CompactMode == true;
            // Высота родительских закреплённых заголовков, которые останутся над целевой группой.
            var parentStickyH = depth * (compact ? 24.0 : 30.0);

            // Issue #243: сразу убираем закреплённую плашку самой целевой группы (и дочерних),
            // оставляя только родительские группы (< depth), чтобы реальный заголовок целевой
            // группы оказался полностью видим и доступен для редактирования/сворачивания.
            if (StickyGroupHeadersPanel is not null)
            {
                while (StickyGroupHeadersPanel.Children.Count > depth)
                    StickyGroupHeadersPanel.Children.RemoveAt(StickyGroupHeadersPanel.Children.Count - 1);
                if (depth == 0)
                    StickyGroupHeadersPanel.Visibility = Visibility.Collapsed;
                _lastStickyChain = depth > 0 && _lastStickyChain.Count >= depth
                    ? System.Linq.Enumerable.ToList(System.Linq.Enumerable.Take(_lastStickyChain, depth))
                    : Array.Empty<GroupNodeViewModel>();
            }

            // 1) Если группа ушла из виртуализации (далеко выше на >1 страницы),
            // сначала прокручиваем к расчётной позиции по индексу видимых строк, чтобы
            // VirtualizingStackPanel материализовал её контейнер.
            var tvi = FindTreeViewItemByData(MainTree, target);
            if (scroll is not null)
            {
                if (tvi is null)
                {
                    var flatIndex = StickyGroupHeaderPlanner.CountVisibleRowsBefore(MainTree.ItemsSource, target);
                    if (flatIndex >= 0)
                    {
                        var estRowH = compact ? 25.0 : 35.0;
                        scroll.ScrollToVerticalOffset(Math.Max(0, flatIndex * estRowH - parentStickyH - 2.0));
                    }
                }
                else
                {
                    var topY = tvi.TranslatePoint(new Point(0, 0), MainTree).Y;
                    scroll.ScrollToVerticalOffset(Math.Max(0, scroll.VerticalOffset + topY - parentStickyH - 2.0));
                }
            }

            // 2) После прохода раскладки точно доводим верх заголовка целевой группы в видимую область
            // строго ниже родительских закреплённых заголовков (чтобы папка не пряталась под ними).
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var realized = FindTreeViewItemByData(MainTree, target);
                if (realized is not null)
                {
                    realized.IsSelected = true;
                    if (scroll is not null)
                    {
                        var topY = realized.TranslatePoint(new Point(0, 0), MainTree).Y;
                        var desiredY = parentStickyH + 2.0;
                        if (Math.Abs(topY - desiredY) > 1.5)
                            scroll.ScrollToVerticalOffset(Math.Max(0, scroll.VerticalOffset + topY - desiredY));
                    }
                    else
                    {
                        realized.BringIntoView();
                    }
                }
                Dispatcher.BeginInvoke(new Action(RefreshStickyGroupHeaders),
                    System.Windows.Threading.DispatcherPriority.Loaded);
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private static TreeViewItem? FindTreeViewItemByData(DependencyObject parent, object data)
        {
            if (parent is TreeViewItem tvi && ReferenceEquals(tvi.DataContext, data))
                return tvi;
            var count = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < count; i++)
            {
                var found = FindTreeViewItemByData(VisualTreeHelper.GetChild(parent, i), data);
                if (found is not null)
                    return found;
            }
            return null;
        }
    }
}
#endif

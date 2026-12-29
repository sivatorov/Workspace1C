#if LINUX
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    public partial class MainWindow
    {
        private StackPanel? _stickyGroupHeadersPanel;
        private IReadOnlyList<GroupNodeViewModel> _lastStickyChain = Array.Empty<GroupNodeViewModel>();

        /// <summary>
        /// Обновляет закреплённую полосу родительских групп над списком баз при прокрутке (issue #243).
        /// </summary>
        private void RefreshStickyGroupHeaders()
        {
            if (_stickyGroupHeadersPanel is null || _tree is null || _vm is null)
                return;

            var enabled = _vm.StickyGroupHeaders && !_vm.IsCardsView && _vm.GroupByGroup;
            var scroll = _tree.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            var offset = scroll?.Offset.Y ?? 0.0;

            if (!enabled || offset <= 2.0)
            {
                ClearStickyGroupHeaders();
                return;
            }

            var probeY = _stickyGroupHeadersPanel.IsVisible
                ? Math.Max(6.0, _stickyGroupHeadersPanel.Bounds.Height + 4.0)
                : 6.0;
            var topItem = FindTopVisibleTreeItemData(probeY);
            var chain = StickyGroupHeaderPlanner.ResolveChain(_tree.ItemsSource, topItem, enabled, offset);

            if (chain.Count == 0)
            {
                ClearStickyGroupHeaders();
                return;
            }

            if (_stickyGroupHeadersPanel.IsVisible
                && StickyGroupHeaderPlanner.AreSameChain(_lastStickyChain, chain))
            {
                return;
            }

            _lastStickyChain = chain;
            _stickyGroupHeadersPanel.Children.Clear();

            var compact = _vm.CompactMode;
            for (var depth = 0; depth < chain.Count; depth++)
            {
                var group = chain[depth];
                _stickyGroupHeadersPanel.Children.Add(BuildStickyGroupHeaderBar(group, depth, compact));
            }

            _stickyGroupHeadersPanel.IsVisible = true;
        }

        private void ClearStickyGroupHeaders()
        {
            if (_stickyGroupHeadersPanel is null)
                return;
            if (_lastStickyChain.Count > 0)
                _lastStickyChain = Array.Empty<GroupNodeViewModel>();
            if (_stickyGroupHeadersPanel.Children.Count > 0)
                _stickyGroupHeadersPanel.Children.Clear();
            _stickyGroupHeadersPanel.IsVisible = false;
        }

        private object? FindTopVisibleTreeItemData(double probeY)
        {
            if (_tree is null)
                return null;

            object? best = null;
            double bestDistance = double.MaxValue;
            foreach (var tvi in _tree.GetVisualDescendants().OfType<TreeViewItem>())
            {
                if (!tvi.IsEffectivelyVisible || tvi.DataContext is null)
                    continue;
                var topLeft = tvi.TranslatePoint(new Point(0, 0), _tree);
                if (topLeft is null)
                    continue;
                // Берём элемент, чья верхняя полоса заголовка/строки пересекает probeY
                // или является ближайшей видимой строкой под probeY.
                var headerHeight = tvi.DataContext is GroupNodeViewModel
                    ? (_vm?.CompactMode == true ? 26.0 : 34.0)
                    : Math.Max(20.0, tvi.Bounds.Height);
                var y = topLeft.Value.Y;
                if (y <= probeY && y + headerHeight >= probeY)
                    return tvi.DataContext;
                if (y >= probeY && y - probeY < bestDistance)
                {
                    bestDistance = y - probeY;
                    best = tvi.DataContext;
                }
            }
            return best;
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
                FontWeight = FontWeight.SemiBold,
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
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = content
            };
            ThemeBrushes.Bind(bar, Border.BorderBrushProperty, "BorderColorBrush");

            bar.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                ScrollToGroupNode(group, depth);
            };

            return bar;
        }

        private void ScrollToGroupNode(GroupNodeViewModel target, int depth)
        {
            if (_tree is null)
                return;
            var tvi = _tree.GetVisualDescendants()
                .OfType<TreeViewItem>()
                .FirstOrDefault(i => ReferenceEquals(i.DataContext, target));
            if (tvi is null)
                return;

            _tree.SelectedItem = target;
            // Issue #243: сразу убираем закреплённую плашку самой целевой группы (и дочерних),
            // чтобы реальный заголовок папки стал видим и доступен для сворачивания/правки.
            if (_stickyGroupHeadersPanel is not null)
            {
                while (_stickyGroupHeadersPanel.Children.Count > depth)
                    _stickyGroupHeadersPanel.Children.RemoveAt(_stickyGroupHeadersPanel.Children.Count - 1);
                if (depth == 0)
                    _stickyGroupHeadersPanel.IsVisible = false;
                _lastStickyChain = depth > 0 && _lastStickyChain.Count >= depth
                    ? _lastStickyChain.Take(depth).ToList()
                    : Array.Empty<GroupNodeViewModel>();
            }

            // Прокручиваем непосредственно по смещению ScrollViewer так, чтобы заголовок целевой
            // группы оказался в видимой зоне строго под родительскими закреплёнными заголовками.
            var scroll = _tree.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
            var topLeft = tvi.TranslatePoint(new Point(0, 0), _tree);
            if (scroll is not null && topLeft is not null)
            {
                var compact = _vm?.CompactMode == true;
                var parentStickyH = depth * (compact ? 24.0 : 30.0);
                var targetY = Math.Max(0, scroll.Offset.Y + topLeft.Value.Y - parentStickyH - 2.0);
                scroll.Offset = new Vector(scroll.Offset.X, targetY);
                Dispatcher.UIThread.Post(RefreshStickyGroupHeaders, DispatcherPriority.Loaded);
            }
            else
            {
                tvi.BringIntoView();
            }
        }
    }
}
#endif

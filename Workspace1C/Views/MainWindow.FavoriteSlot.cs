#if WINDOWS
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    public partial class MainWindow
    {
        /// <summary>
        /// Клик по заголовку колонки «Закладка» (issue #228): открывает меню всех
        /// закладок 1–9 («Очистить все» + переход к занятым слотам).
        /// </summary>
        private void OnFavoriteSlotHeader_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_viewModel is null)
                return;

            var menu = new ContextMenu();
            if (TryFindResource("ModernContextMenu") is Style menuStyle)
                menu.Style = menuStyle;
            var itemStyle = TryFindResource("ModernMenuItem") as Style;

            var clearAll = new MenuItem
            {
                Header = LocalizationManager.T("Main.ClearAllBookmarks"),
                Style = itemStyle
            };
            clearAll.Click += (_, _) => _viewModel.ClearAllBookmarks();
            menu.Items.Add(clearAll);
            menu.Items.Add(new Separator());

            for (var slot = 1; slot <= 9; slot++)
            {
                var s = slot;
                var bound = _viewModel.FindInfobaseByBookmarkSlot(s);
                var label = bound is not null
                    ? $"{LocalizationManager.T("Column.FavoriteSlot.SlotPrefix")}{s}: {bound.NameDisplay}"
                    : $"{LocalizationManager.T("Column.FavoriteSlot.SlotPrefix")}{s}: ({LocalizationManager.T("Common.Empty").ToLowerInvariant()})";
                var mi = new MenuItem
                {
                    Header = label,
                    IsEnabled = bound is not null,
                    Style = itemStyle
                };
                if (bound is not null)
                    mi.Click += (_, _) => _viewModel.NavigateToBookmark(s);
                menu.Items.Add(mi);
            }

            if (sender is UIElement target)
            {
                menu.PlacementTarget = target;
                menu.Placement = PlacementMode.Bottom;
            }
            menu.IsOpen = true;
        }

        /// <summary>
        /// Клик по ячейке колонки «Закладка» в строке базы (issue #228):
        /// позволяет в 1 клик назначить слот 1–9 или снять закладку мышкой.
        /// </summary>
        private void OnFavoriteSlotCell_Click(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_viewModel is null || sender is not FrameworkElement fe)
                return;

            var ib = UnwrapInfobase(fe.DataContext);
            if (ib is null)
                return;

            var menu = new ContextMenu();
            if (TryFindResource("ModernContextMenu") is Style menuStyle)
                menu.Style = menuStyle;
            var itemStyle = TryFindResource("ModernMenuItem") as Style;

            if (ib.FavoriteHotkeyNumber >= 1 && ib.FavoriteHotkeyNumber <= 9)
            {
                var clearItem = new MenuItem
                {
                    Header = LocalizationManager.T("Column.FavoriteSlot.Clear"),
                    Style = itemStyle
                };
                clearItem.Click += (_, _) => _viewModel.RemoveBookmark(ib);
                menu.Items.Add(clearItem);
                menu.Items.Add(new Separator());
            }

            for (var slot = 1; slot <= 9; slot++)
            {
                var s = slot;
                var currentOwner = _viewModel.FindInfobaseByBookmarkSlot(s);
                var suffix = currentOwner is null
                    ? string.Empty
                    : ReferenceEquals(currentOwner, ib)
                        ? " ✓"
                        : $" ({currentOwner.NameDisplay})";
                var mi = new MenuItem
                {
                    Header = $"{LocalizationManager.T("Column.FavoriteSlot.SlotPrefix")}{s}{suffix}",
                    Style = itemStyle
                };
                mi.Click += (_, _) => _viewModel.AssignBookmarkSlot(ib, s);
                menu.Items.Add(mi);
            }

            menu.PlacementTarget = fe;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }
}
#endif

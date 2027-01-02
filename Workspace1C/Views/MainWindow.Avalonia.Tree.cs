#if LINUX
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Workspace1C.Controls;
using Workspace1C.Converters;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Дерево списка баз и правая панель главного окна (Avalonia/Linux): строки групп
    /// и баз, карточка сведений, действия и контекстное меню строки.
    /// </summary>
    public partial class MainWindow : Window
    {
        /// <summary>
        /// Подменю «Пользовательские действия…» контекстного меню дерева (0.3.9.198, функция 7):
        /// строится один раз при сборке меню, наполняется в <c>Opening</c> по единой логике
        /// <see cref="MainViewModel.BuildCustomActionMenuItems"/> (как WPF-версия
        /// MainWindow.CustomActions.cs). Скрывается вместе с разделителем при отсутствии
        /// контекста, действий или целей.
        /// </summary>
        private MenuItem? _customActionsMenu;

        /// <summary>Разделитель перед подменю действий: управляется вместе с ним.</summary>
        private Separator? _customActionsSeparator;

        /// <summary>Блок «Для выделенных (N)…» контекстного меню дерева (0.3.9.90):
        /// заголовок и видимость обновляет Opening (issue #56).</summary>
        private MenuItem? _batchMenu;

        /// <summary>Меню построено для выбранной группы (issue #105): при смене контекста
        /// (группа ↔ база) содержимое меню перестраивается в Opening с фильтрацией
        /// неприменимых к группе пунктов.</summary>
        private bool? _rowContextMenuBuiltForGroup;

        /// <summary>Строит строку дерева: заголовок группы или карточку базы.</summary>
        private Control BuildTreeRow(object? item)
        {
            if (item is GroupNodeViewModel group)
                return BuildGroupRow(group);
            // Обёртка строки в узле «Закреплённые»: строим карточку по реальной базе,
            // вся логика строки (кнопки, подписки, команды) привязана к ней (issue #301).
            // Пакетная подсветка закреплённой строки включается только для набора
            // секции «Закреплённые» (issue #326) — см. BuildInfobaseRow.
            if (item is PinnedInfobaseItem pinned)
                return BuildInfobaseRow(pinned.Base, pinnedRow: true);
            if (item is Infobase ib)
                return BuildInfobaseRow(ib);
            return new TextBlock { Text = item?.ToString() ?? string.Empty };
        }

        private Control BuildGroupRow(GroupNodeViewModel group)
        {
            // Высота оформления группы и расстояние между группами берутся из метрик:
            // в компактном режиме вертикальный padding заголовка и внешний отступ
            // уменьшаются, чтобы группы занимали меньше места.
            // Отступ 8,3 в обычном режиме и 6,1 в компактном, рамка толщиной 2:
            // прозрачная в покое и акцентная у выбранной группы
            // (MainWindow.xaml:872-882). Рамки у нас не было вовсе.
            var header = new Border
            {
                CornerRadius = new CornerRadius(UiMetrics.RadiusLg),
                // Issue #145: слева — общий зазор GroupRowStripeLayout.Gap до цветной
                // полосы (раньше было 8/6 и полоса прилипала к иконке свёртки),
                // справа — прежние 8/6.
                Padding = new Thickness(GroupRowStripeLayout.Gap, UiMetrics.GroupHeaderPadV,
                    UiMetrics.Compact ? 6 : 8, UiMetrics.GroupHeaderPadV),
                Margin = new Thickness(0, UiMetrics.GroupHeaderMarginV, 0, UiMetrics.GroupHeaderMarginV),
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent
            };
            // Пустая группа сдвигается вправо на отступ своего уровня и ширину
            // кнопки разворота: этой кнопки у неё нет, и без сдвига её заголовок
            // начинался бы левее соседних (Converters/GroupOffsetConverter.cs:37).
            if (group.Items.Count == 0)
            {
                var marginV = UiMetrics.GroupHeaderMarginV;
                header[!Border.MarginProperty] = new Binding(nameof(TreeViewItem.Level))
                {
                    RelativeSource = new RelativeSource
                    {
                        Mode = RelativeSourceMode.FindAncestor,
                        AncestorType = typeof(TreeViewItem)
                    },
                    Converter = new FuncValueConverter<int, Thickness>(level =>
                        new Thickness(EmptyGroupOffsetFor(level), marginV, 0, marginV))
                };
            }

            // Аудит UI P1-2 / issue #145: фон строки группы — пастель (цвет группы,
            // смешанный с ContentBackground темы в доле из настройки «Доля цвета
            // папки», по умолчанию 30 %), при наведении — доля из настройки «Доля
            // цвета папки при наведении» (по умолчанию 45 %). Кисти считает
            // ThemeManager из цвета группы и темы; узел уведомляет о смене темы и
            // долей (HeaderBrush), поэтому строка перекрашивается сразу, без
            // перезапуска. Насыщенная заливка не используется.
            void ApplyGroupBackground()
                => header.Background = header.IsPointerOver ? group.HeaderHoverBrush : group.HeaderBrush;
            ApplyGroupBackground();
            header.PointerEntered += (_, _) => ApplyGroupBackground();
            header.PointerExited += (_, _) => ApplyGroupBackground();

            // Кисть берётся наблюдателем темы, а подписка на узел живёт ровно
            // столько времени, сколько строка находится в дереве: строки пересобираются
            // часто, а узел группы переживает их все.
            IBrush accent = Brushes.Transparent;
            void ApplyGroupSelection()
                => header.BorderBrush = group.IsSelected ? accent : Brushes.Transparent;
            ThemeBrushes.Observe(header, "AccentBrush", brush => { accent = brush; ApplyGroupSelection(); });

            void OnGroupChanged(object? _, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(GroupNodeViewModel.IsSelected))
                    ApplyGroupSelection();
                else if (e.PropertyName == nameof(GroupNodeViewModel.HeaderBrush))
                    ApplyGroupBackground();
            }
            header.AttachedToVisualTree += (_, _) => { group.PropertyChanged += OnGroupChanged; ApplyGroupSelection(); ApplyGroupBackground(); };
            header.DetachedFromVisualTree += (_, _) => group.PropertyChanged -= OnGroupChanged;
            ApplyGroupSelection();

            // Имя и счётчик привязаны к узлу, а не подставлены строкой: состав узла
            // меняется и без пересборки дерева (закрепление базы), и тогда готовый
            // текст остался бы со старым числом.
            var caption = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                // Issue #145: содержимое сдвигается на ContentOffset от края строки,
                // полоса стоит внутри с одинаковыми зазорами Gap слева и справа.
                // Внутри header уже есть левый Padding = Gap, поэтому добавляем
                // только оставшуюся часть ContentOffset − Gap.
                Margin = new Thickness(
                    GroupRowStripeLayout.ContentOffset - GroupRowStripeLayout.Gap, 0, 0, 0)
            };

            // Имя группы наследует применяемый к интерфейсу шрифт; в компактном режиме
            // размер задаётся явно и уменьшается, чтобы строки групп были плотнее.
            // Значок группы перед именем, как в разметке (MainWindow.xaml:964).
            var groupIcon = IconHelper.MakeIcon(group.Icon, UiMetrics.Compact ? 14 : 18, out var groupIconPath);
            groupIconPath.Fill = group.IconBrush;
            groupIcon.Margin = new Thickness(0, 0, 8, 0);
            caption.Children.Add(groupIcon);

            var text = new TextBlock
            {
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = UiMetrics.ScaledRowFont(UiMetrics.Compact ? 12 : 15)
            };
            if (UiMetrics.Compact)
                text.FontSize = UiMetrics.GroupNameFont;
            text.Bind(TextBlock.TextProperty, new Binding("DisplayName") { Source = group });
            text.Bind(TextBlock.ForegroundProperty, new Binding("HeaderTextBrush") { Source = group });
            caption.Children.Add(text);

            var count = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = UiMetrics.ScaledRowFont(UiMetrics.Compact ? 11 : 13)
            };
            if (UiMetrics.Compact)
                count.FontSize = UiMetrics.GroupNameFont;
            count.Bind(TextBlock.TextProperty,
                new Binding("GroupCountSuffix") { Source = group });
            count.Bind(TextBlock.ForegroundProperty, new Binding("HeaderTextBrush") { Source = group });
            caption.Children.Add(count);

            // Колонки те же, что у строки базы: команды группы стоят в колонке
            // «Действия» и попадают ровно под кнопки строк, а имя со счётчиком
            // занимает всё, что левее (MainWindow.xaml:961 и 1015).
            var row = new Grid { Name = GroupRowGridName };
            var actionsIndex = AddListColumns(row,
                _vm?.ShowFavoritesButton ?? true, _vm?.ShowPinnedButton ?? true);

            // Колонка «Действия» всегда есть в сетке (нулевой ширины при выключенной
            // настройке, AddListColumns), но панель кнопок, как и в строке базы
            // и в заголовке, строится только когда колонка видима: иначе в нулевую
            // колонку попадали бы невидимые кнопки с обработчиками (issue #191).
            if (_vm?.ShowActionsColumn != false)
            {
                var actions = new ActionsPanel();
                // Issue #128 (v1.0.1.60, 7OH «для папок подвиг повторить»): при
                // включённой настройке «Действия только при наведении» кнопки
                // строки группы («править»/«удалить») видны только когда курсор
                // над строкой группы — 7OH дважды жаловался, что «у папок кнопки
                // видимы до сих пор без наведения». Правило — тот же чистый
                // планировщик ActionsHoverPlanner, что и у строк баз, только без
                // чипов запуска: у групп нет Предприятия/Конфигуратора, поэтому
                // «видимой без наведения» кнопки у папки не бывает вовсе.
                // Настройка выключена — прежнее поведение, кнопки видны всегда.
                var editBtn = GroupRowActionButton(group, "IconEdit", "EditGroupCommand",
                    LocalizationManager.T("Main.EditGroupTooltip"), "TextSecondaryBrush");
                BindGroupActionsHoverVisibility(editBtn, header);
                // Issue #128 (v1.0.1.59, 7OH «каждую иконку на своём месте»):
                // кнопка живёт в фиксированном слоте постоянной ширины — скрытая
                // (Collapsed) кнопка не освобождает слот, и появление/исчезновение
                // кнопки «удалить» не сдвигает иконку «править»: у папок «править»
                // всегда первый слот, «удалить» — второй, как Предприятие/Конфигуратор
                // у строк баз.
                actions.Children.Add(FixedLaunchSlot(editBtn));
                // «Удалить» у служебных узлов скрыта: у них нет модели группы.
                // Проверка маркера (Pinned/NoGroup) живёт на СЛОТЕ, а видимость по
                // наведению — на самой кнопке: привязка IsVisible кнопки перекрыла
                // бы локальное значение, если бы оба правила жили на одном элементе.
                var deleteBtn = GroupRowActionButton(group, "IconDelete", "DeleteGroupCommand",
                    LocalizationManager.T("Main.DeleteGroupTooltip"), colorHex: "@ErrorBrush");
                BindGroupActionsHoverVisibility(deleteBtn, header);
                var deleteSlot = FixedLaunchSlot(deleteBtn);
                deleteSlot.IsVisible = group.Marker != GroupNodeViewModel.PinnedMarker
                                       && group.Marker != GroupNodeViewModel.NoGroupMarker;
                actions.Children.Add(deleteSlot);
                Grid.SetColumn(actions, actionsIndex);
                row.Children.Add(actions);

                // Issue #238: компенсируем полный левый сдвиг строки папки относительно
                // левой границы дерева (кнопка разворота + отступ уровня + рамка и Padding
                // заголовка группы), чтобы кнопки действий папок всех уровней начинались
                // строго по левому краю колонки «Действия» наравне со строками баз и Windows.
                header.AttachedToVisualTree += (_, _) =>
                {
                    var tvi = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<TreeViewItem>(header);
                    var level = tvi?.Level ?? 0;
                    var indent = Converters.LevelToThicknessConverter.ExpanderWidth
                        + level * Converters.LevelToThicknessConverter.IndentStep
                        + 2.0 + GroupRowStripeLayout.Gap;
                    actions.Margin = new Thickness(-indent, 0, 0, 0);
                };
            }

            Grid.SetColumn(caption, 0);
            Grid.SetColumnSpan(caption, actionsIndex);
            row.Children.Add(caption);

            // Аудит UI P1-2 / issue #145: вертикальная полоса исходным цветом группы —
            // сохраняет идентичность цвета, пока фон строки остаётся пастельным.
            // Привязка к HeaderStripeBrush обновляет её при смене темы.
            // Левый край полосы = край содержимого header (Padding = Gap), поэтому
            // Margin слева 0, а одинаковый зазор справа даёт Margin у caption.
            // Вертикальный отступ не даёт торцам полосы выходить за скруглённые
            // углы рамки (issue #145).
            var stripe = new Border
            {
                Width = GroupRowStripeLayout.StripeWidth,
                CornerRadius = new CornerRadius(GroupRowStripeLayout.StripeWidth / 2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Stretch,
                IsHitTestVisible = false,
                Margin = new Thickness(0, GroupRowStripeLayout.VerticalInset, 0,
                    GroupRowStripeLayout.VerticalInset)
            };
            stripe.Bind(Border.BackgroundProperty, new Binding("HeaderStripeBrush") { Source = group });

            var rowRoot = new Grid();
            rowRoot.Children.Add(row);
            rowRoot.Children.Add(stripe);

            header.Child = rowRoot;

            // Issue #130/#222: горизонтальная линия строки группы кладётся на внешний
            // одноколоночный rowRoot, чтобы тянулась до правого края и проходила строго
            // под нижней границей подсветки группы (с учётом Border=2 и GroupHeaderPadV).
            ApplyHorizontalGridLine(
                rowRoot,
                leftInset: 2 + GroupRowStripeLayout.Gap,
                rightInset: 2 + (UiMetrics.Compact ? 6 : 8),
                bottomOffset: 2 + UiMetrics.GroupHeaderPadV);

            return header;
        }

        /// <summary>
        /// Кнопка действия в колонке «Действия» строки группы: иконка, команда из вьюмодели,
        /// параметром служит узел группы строки.
        /// </summary>
        private Button GroupRowActionButton(GroupNodeViewModel group, string iconKey, string commandPath, string tooltip,
            string? brushKey = null, string? colorHex = null)
        {
            // Issue #121 (v1.0.1.55): команды группы — в тех же круглых чипах 18/16,
            // что и кнопки строк баз. Раньше у группы были «голые» значки без кружка:
            // значки в строках баз начинались с другого отступа («отступ скачет»,
            // 7OH), и стиль колонки не совпадал. Кисти чипа — как у строк: фон
            // карточки с тонкой обводкой.
            Control glyph = colorHex is not null
                ? IconHelper.MakeIcon(iconKey, UiMetrics.Scaled(16), SpecBrush(colorHex))
                : IconHelper.MakeIcon(iconKey, UiMetrics.Scaled(16), brushKey ?? "TextSecondaryBrush");
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;

            var chip = new Border
            {
                Width = UiMetrics.Scaled(18),
                Height = UiMetrics.Scaled(18),
                CornerRadius = new CornerRadius(UiMetrics.Scaled(9)),
                BorderThickness = new Thickness(1),
                Child = glyph
            };
            Themes.ThemeBrushes.Bind(chip, Border.BackgroundProperty, "CardBackgroundBrush");
            Themes.ThemeBrushes.Bind(chip, Border.BorderBrushProperty, "BorderColorBrush");

            var button = new Button
            {
                Content = chip,
                Margin = new Thickness(1, 0),
                Padding = new Thickness(0),
                Width = UiMetrics.Scaled(20),
                Height = UiMetrics.Scaled(20),
                MinWidth = 0,
                MinHeight = 0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                CommandParameter = group
            };
            // Issue #224: компактная тема RowActionChipButton для кнопок папок + явная подсветка чипа при наведении.
            button.Styled(Themes.ControlThemes.RowActionChipButton);
            button.PointerEntered += (_, _) =>
            {
                Themes.ThemeBrushes.Bind(chip, Border.BackgroundProperty, "ItemHoverBrush");
                Themes.ThemeBrushes.Bind(chip, Border.BorderBrushProperty, "AccentBrush");
            };
            button.PointerExited += (_, _) =>
            {
                Themes.ThemeBrushes.Bind(chip, Border.BackgroundProperty, "CardBackgroundBrush");
                Themes.ThemeBrushes.Bind(chip, Border.BorderBrushProperty, "BorderColorBrush");
            };
            ToolTip.SetTip(button, tooltip);
            // Команда живёт во вьюмодели, а контекстом строки служит узел группы.
            button.Bind(Button.CommandProperty, new Binding(commandPath) { Source = _vm });
            return button;
        }

        /// <param name="pinnedRow">
        /// Строка узла «Закреплённые» (обёртка <see cref="PinnedInfobaseItem"/>): пакетная
        /// подсветка действует только когда набор «для выделенных» принадлежит секции
        /// «Закреплённые» (issue #326) — копия выбранной базы в общем списке при этом
        /// не светится, как и закреплённая копия при выделении в обычном списке.
        /// </param>
        private Control BuildInfobaseRow(Infobase ib, bool pinnedRow = false)
        {
            // Карточка с фоном/границей из темы; hover и выделение отслеживает сама
            // (см. InfobaseRowCard): обычное → CardBackgroundBrush, hover → ItemHoverBrush,
            // выделено → ItemSelectedBrush + AccentBrush-граница.
            var card = new InfobaseRowCard();

            // Мультивыделение (0.3.9.90): флаг IsBatchSelected меняется Ctrl/Shift-кликом
            // и живёт на модели, секция набора — во вьюмодели (issue #326). Строка
            // подсвечивается ТОЛЬКО когда набор принадлежит ЕЁ секции: обычная строка
            // светится при выделении в общем списке, закреплённая — при выделении
            // в «Закреплённых». Раньше закреплённые строки не подсвечивались вовсе,
            // и Ctrl/Shift в закреплениях «светил» копию базы в общем списке.
            card.AddSubscription(() =>
            {
                void ApplyBatchHighlight()
                {
                    var sectionPinned = _vm?.BatchSelectionSectionIsPinned;
                    var inSection = pinnedRow ? sectionPinned == true : sectionPinned == false;
                    card.SetBatchSelected(ib.IsBatchSelected && inSection);
                }

                void OnBatchChanged(object? _, System.ComponentModel.PropertyChangedEventArgs e)
                {
                    if (e.PropertyName == nameof(Infobase.IsBatchSelected))
                        ApplyBatchHighlight();
                }

                void OnVmChanged(object? _, System.ComponentModel.PropertyChangedEventArgs e)
                {
                    if (e.PropertyName == nameof(MainViewModel.BatchSelectionSectionIsPinned))
                        ApplyBatchHighlight();
                }

                ib.PropertyChanged += OnBatchChanged;
                if (_vm is not null)
                    _vm.PropertyChanged += OnVmChanged;
                ApplyBatchHighlight();
                return new ActionDisposable(() =>
                {
                    ib.PropertyChanged -= OnBatchChanged;
                    if (_vm is not null)
                        _vm.PropertyChanged -= OnVmChanged;
                });
            });

            var grid = new Grid();
            // Слева направо: звезда, булавка, иконка типа подключения, имя базы,
            // дальше колонки значений. Звезда и булавка повторяют колонки заголовка
            // теми же ширинами и подчиняются тем же настройкам. Колонка «Действия»
            // берётся из общего построителя колонок, как у заголовка и у строки
            // группы: возвращаемый индекс и есть единственный источник истины
            // (issue #300 — артефакты «значки поверх кнопок запуска» из-за
            // рассинхрона колонок строки с заголовком).
            var showFavorite = _vm?.ShowFavoritesButton ?? true;
            var showPin = _vm?.ShowPinnedButton ?? true;
            var actionsIndex = AddListColumns(grid, showFavorite, showPin);
            var columns = ListColumns();
            var actionsOffset = ActionsOffsetInColumns(columns);

            // Issue #242: звезда, булавка, иконка и имя базы лежат в едином ведущем блоке
            // (колонки 0..NameRowColumn, ClipToBounds=true) с общим отступом вложенности
            // по уровню TreeViewItem (как в Windows): вложенная база (Base 1.1 в Группе 1.1)
            // сдвигается целиком вместе со звездой и булавкой и визуально отделена от баз
            // родительской группы, а ClipToBounds не даёт длинному имени налезть на «Действия».
            var lead = new StackPanel
            {
                Name = LeadBlockName,
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            lead[!Layoutable.MarginProperty] = new Binding(nameof(TreeViewItem.Level))
            {
                RelativeSource = new RelativeSource
                {
                    Mode = RelativeSourceMode.FindAncestor,
                    AncestorType = typeof(TreeViewItem)
                },
                Converter = LeveledTreeViewItem.LeadIndent
            };

            if (showFavorite)
            {
                // Issue #228: мини-индекс цифры в углу звезды (не сдвигает имена баз) + kbd-плашка Alt+N после имени.
                var starCornerBadge = FavoriteSlotBadge(card, ib);
                starCornerBadge.HorizontalAlignment = HorizontalAlignment.Right;
                starCornerBadge.VerticalAlignment = VerticalAlignment.Bottom;
                starCornerBadge.Margin = new Thickness(0, 0, -1, -1);
                var favorite = RowMarkButton(card, ib, "IconFavorite", "FavoriteBrush",
                    nameof(Infobase.IsFavorite), () => ib.IsFavorite,
                    LocalizationManager.T("Main.ToggleFavoriteTooltip"), "ToggleFavoriteForCommand");
                var favHost = new Grid
                {
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(0, 0, 2, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                favHost.Children.Add(favorite);
                favHost.Children.Add(starCornerBadge);
                lead.Children.Add(favHost);
            }

            if (showPin)
            {
                var pin = RowMarkButton(card, ib, "IconPin", "AccentBrush",
                    nameof(Infobase.IsPinned), () => ib.IsPinned,
                    LocalizationManager.T("Main.TogglePinTooltip"), "TogglePinForCommand");
                lead.Children.Add(pin);
            }

            // Цветной значок базы (пользовательский или автоподбор по конфигурации)
            var badgeSize = UiMetrics.Compact ? 16.0 : 20.0;
            var glyphSize = UiMetrics.Compact ? 10.0 : 12.0;
            var statusPath = new Avalonia.Controls.Shapes.Path
            {
                Width = glyphSize,
                Height = glyphSize,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var iconBox = new Border
            {
                Width = badgeSize,
                Height = badgeSize,
                CornerRadius = new CornerRadius(5),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                IsVisible = _vm?.ShowBaseIcons ?? true,
                Child = statusPath
            };
            ToolTip.SetTip(iconBox, ib.StatusDisplay);

            // Issue #227: реагируем на переключатель «Значки баз в списке» на лету.
            if (_vm is not null)
            {
                card.AddSubscription(() =>
                {
                    void OnVmIconsChanged(object? _, PropertyChangedEventArgs e)
                    {
                        if (e.PropertyName == nameof(MainViewModel.ShowBaseIcons))
                            iconBox.IsVisible = _vm.ShowBaseIcons;
                    }
                    _vm.PropertyChanged += OnVmIconsChanged;
                    return new ActionDisposable(() => _vm.PropertyChanged -= OnVmIconsChanged);
                });
            }

            // Issue #228: kbd-плашка Alt+N размещается сразу после названия (см. nameRow ниже).

            void ApplyRowBaseIcon()
            {
                var isDark = string.Equals(ThemeManager.CurrentTheme, ThemeManager.DarkThemeName, StringComparison.Ordinal);
                var desc = CardIconResolver.Resolve(ib);
                iconBox.Background = new SolidColorBrush(Color.Parse(isDark ? desc.DarkBackgroundHex : desc.LightBackgroundHex));
                statusPath.Data = Geometry.Parse(desc.SvgPathData);
                statusPath.Fill = new SolidColorBrush(Color.Parse(isDark ? desc.DarkForegroundHex : desc.LightForegroundHex));
            }
            ApplyRowBaseIcon();

            card.AddSubscription(() =>
            {
                void OnStatusChanged(object? _, PropertyChangedEventArgs e)
                {
                    if (string.IsNullOrEmpty(e.PropertyName)
                        || e.PropertyName is nameof(Infobase.Icon)
                            or nameof(Infobase.IconColor)
                            or nameof(Infobase.Name)
                            or nameof(Infobase.ConfigurationName))
                        ApplyRowBaseIcon();
                    if (e.PropertyName == nameof(Infobase.StatusDisplay))
                        ToolTip.SetTip(iconBox, ib.StatusDisplay);
                }

                void OnThemeChanged(object? _, EventArgs __) => ApplyRowBaseIcon();

                ib.PropertyChanged += OnStatusChanged;
                ThemeManager.ThemeChanged += OnThemeChanged;
                return new ActionDisposable(() =>
                {
                    ib.PropertyChanged -= OnStatusChanged;
                    ThemeManager.ThemeChanged -= OnThemeChanged;
                });
            });

            lead.Children.Add(iconBox);

            // Правая колонка: имя (крупно) + строки вторичной информации.
            // В компактном режиме уменьшаем и межстрочный промежуток, чтобы строки с
            // полным набором метаданных тоже «сжимались», а не оставались прежней высоты.
            var content = new StackPanel { Spacing = UiMetrics.Scaled(2), VerticalAlignment = VerticalAlignment.Center };

            // Имя лежит в горизонтальной панели, как в разметке (MainWindow.xaml:1244),
            // и своей ширины не знает: обрезку по краю колонки «Название» даёт
            // ClipToBounds ведущего блока. Многоточия при этом не будет, у автора
            // имя тоже не подрезается.
            var name = new TextBlock
            {
                Text = ib.NameDisplay,
                FontSize = UiMetrics.RowNameFont,
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            ThemeBrushes.Bind(name, TextBlock.ForegroundProperty, "TextPrimaryBrush");

            // Индикатор «база сейчас запущена»: значки режимов после имени
            // (монитор процессов 1С, MainViewModel.Running). Play — запущено
            // 1С:Предприятие (синий), ключ — запущен Конфигуратор (янтарный);
            // показываются независимо. Цвет по статусу отклика процесса (issue #310):
            // оранжевый — завис, красный — не отвечает несколько опросов подряд,
            // пока отвечает — собственный цвет значка. Обновляется без пересборки строки.
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var runningIcons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(UiMetrics.Scaled(6), 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsVisible = false
            };
            ToolTip.SetTip(runningIcons, ib.RunningModesTooltip);
            // Issue #121 (v1.0.1.56, предложение 7OH): при включённой колонке
            // «Действия» индикаторы запуска в наименовании не показываются —
            // чипы занятости видны на кнопках запуска этой колонки; при
            // выключенной колонке индикаторы работают как раньше. Реакция на
            // смену настройки — через PropertyChanged ShowActionsColumn у VM.
            if (_vm is not null)
            {
                runningIcons.Bind(Visual.IsVisibleProperty, new MultiBinding
                {
                    Converter = new RunningNameIndicatorConverter(),
                    Bindings =
                    {
                        new Avalonia.Data.Binding(nameof(Infobase.IsRunning)) { Source = ib },
                        new Avalonia.Data.Binding(nameof(MainViewModel.ShowActionsColumn)) { Source = _vm }
                    }
                });
            }
            else
            {
                runningIcons.Bind(Visual.IsVisibleProperty,
                    new Avalonia.Data.Binding(nameof(Infobase.IsRunning)) { Source = ib });
            }

            // Подложка-бейдж под значком (issue #101): v1.0.1.24 — Вариант 1 (круглый чип
            // цвета карточки с тонкой обводкой — контраст значку на ЛЮБОМ акценте
            // выделения строки); v1.0.1.25 — Вариант 4 по выбору 7OH: та же подложка,
            // но при зависании процесса чип перекрашивается в красный, значок — в белый
            // (RunningChipBrushConverter). Значок «Предприятие» увеличен и отцентрован:
            // прежде Padding 3 при чипе 16 оставлял значку 8 px из 10 и сдвигал его;
            // теперь чип 18 без внутренних полей, значок — треугольник Play по центру
            // (с оптической поправкой: центр масс треугольника левее центра его рамки).
            // issue #101: чипы биндятся к ПЕР-РЕЖИМНЫМ статусам (EnterpriseRunningStatus /
            // ConfiguratorRunningStatus), а не к общему RunningStatus: зависший
            // Конфигуратор красит только свой чип, Предприятие остаётся в своём цвете.
            var enterpriseChip = BuildRunningChip(ib, nameof(Infobase.IsEnterpriseRunning), nameof(Infobase.EnterpriseRunningStatus), leftMargin: 0);
            // Issue #125 (v1.0.1.58): значок Предприятия у наборов Fluent и Material Design
            // в кружке выглядит мелко (глиф Play в родной сетке 24×24 занимает меньше
            // места, чем у Windows XP — эталон из обсуждения issue), поэтому рисуется
            // крупнее. Кружок 18 px не меняется — растёт только отрисовка значка.
            var enterpriseScale = Themes.ChipGlyphScale.Factor(Themes.IconSetState.Instance.Current, Themes.ChipGlyphKind.Enterprise);
            var enterpriseIcon = new Avalonia.Controls.Shapes.Path
            {
                Data = Avalonia.Media.Geometry.Parse(RunningEnterpriseGlyph),
                Stretch = Stretch.Uniform,
                Width = UiMetrics.Scaled(9) * enterpriseScale,
                Height = UiMetrics.Scaled(11) * enterpriseScale,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(UiMetrics.Scaled(2), 0, 0, 0)
            };
            // Issue #103 (v1.0.1.54): цвет значка кодирует отладку — оранжевый
            // (WarningBrush) при обычном запуске, синий (InfoBrush) при запуске
            // с /DEBUG (EnterpriseGlyphBrushConverter по статусу отклика И флагу
            // отладки); при зависании — белый на красном чипе (подсветка занятости,
            // как у Конфигуратора). Отдельный янтарный маркер отладки удалён.
            enterpriseIcon.Bind(Avalonia.Controls.Shapes.Path.FillProperty, new MultiBinding
            {
                Bindings =
                {
                    new Avalonia.Data.Binding(nameof(Infobase.EnterpriseRunningStatus)) { Source = ib },
                    new Avalonia.Data.Binding(nameof(Infobase.IsEnterpriseDebugRunning)) { Source = ib }
                },
                Converter = new EnterpriseGlyphBrushConverter(),
                ConverterParameter = EnterpriseGlyphBrushConverter.DefaultParameter
            });
            enterpriseChip.Child = enterpriseIcon;
            runningIcons.Children.Add(enterpriseChip);

            var configuratorChip = BuildRunningChip(ib, nameof(Infobase.IsConfiguratorRunning), nameof(Infobase.ConfiguratorRunningStatus), leftMargin: 3);
            // Issue #125: только у набора Material Design значок Конфигуратора крупнее;
            // у Fluent и остальных наборов — как раньше (Windows XP — эталон без изменений).
            var configuratorScale = Themes.ChipGlyphScale.Factor(Themes.IconSetState.Instance.Current, Themes.ChipGlyphKind.Configurator);
            var configuratorIcon = new Avalonia.Controls.Shapes.Path
            {
                Data = IconHelper.Geometry("IconWrench"),
                Stretch = Stretch.Uniform,
                Width = UiMetrics.Scaled(10) * configuratorScale,
                Height = UiMetrics.Scaled(10) * configuratorScale,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            configuratorIcon.Bind(Avalonia.Controls.Shapes.Path.FillProperty,
                new Avalonia.Data.Binding(nameof(Infobase.ConfiguratorRunningStatus))
                {
                    Source = ib,
                    Converter = new RunningChipBrushConverter(),
                    ConverterParameter = "glyph:@WarningBrush"
                });
            configuratorChip.Child = configuratorIcon;
            runningIcons.Children.Add(configuratorChip);

            // Issue #120 (v1.0.1.54): чипы «Предприятие»/«Конфигуратор» — только
            // индикаторы занятости, НЕ нажимные (обсуждение issue: «нажимные значки
            // вносят сумятицу»). Переход к открытому окну Предприятия — двойной
            // щелчок по строке (LeveledTreeView.ActivateRunningEnterpriseOrLaunch);
            // повторный запуск Конфигуратора активирует открытое окно
            // (MainViewModel.Avalonia.Launch → TryActivateConfiguratorWindow).
            nameRow.Children.Add(name);
            nameRow.Children.Add(BuildFavoriteKbdPill(card, ib));
            nameRow.Children.Add(runningIcons);
            content.Children.Add(nameRow);

            // Подсказка индикатора режимов меняется вместе с составом запущенных
            // процессов (Предприятие/Конфигуратор/оба + «процесс не отвечает»):
            // строка подписана на изменения, пересборка дерева не нужна.
            // Issue #103 (v1.0.1.54): у чипа Предприятия собственная подсказка
            // «запущено с отладкой» (переехала с удалённого янтарного маркера),
            // перекрывающая общую RunningModesTooltip, пока процесс запущен с /DEBUG.
            void UpdateEnterpriseDebugTooltip()
                => ToolTip.SetTip(enterpriseChip, ib.IsEnterpriseDebugRunning
                    ? LocalizationManager.T("Infobase.DebugRunningTooltip")
                    : null);

            UpdateEnterpriseDebugTooltip();
            card.AddSubscription(() =>
            {
                void OnRunningModesChanged(object? _, PropertyChangedEventArgs e)
                {
                    if (e.PropertyName == nameof(Infobase.RunningModesTooltip))
                        ToolTip.SetTip(runningIcons, ib.RunningModesTooltip);
                    else if (e.PropertyName == nameof(Infobase.IsEnterpriseDebugRunning))
                        UpdateEnterpriseDebugTooltip();
                }

                ib.PropertyChanged += OnRunningModesChanged;
                return new ActionDisposable(() => ib.PropertyChanged -= OnRunningModesChanged);
            });

            // Второй подписи под именем в разметке нет: первая строка это значок
            // статуса и имя, а вторая отдана тегам (MainWindow.xaml:1230-1247).
            // Расположение живёт в своей колонке и в сведениях правой панели.
            lead.Children.Add(content);
            grid.Children.Add(lead);
            Grid.SetColumn(lead, 0);
            Grid.SetColumnSpan(lead, NameRowColumn + 1);

            var dataColumn = NameRowColumn + 1;
            for (var i = 0; i < columns.Count; i++)
            {
                if (i == actionsOffset)
                    dataColumn++;
                if (columns[i].Key == "FavoriteSlot")
                {
                    var slotCell = BuildFavoriteSlotColumnCell(card, ib);
                    grid.Children.Add(slotCell);
                    Grid.SetColumn(slotCell, dataColumn);
                    dataColumn++;
                    continue;
                }
                var value = ColumnValue(ib, columns[i].Key);
                var cell = SecondaryText(string.IsNullOrWhiteSpace(value) ? string.Empty : value, card);
                cell.VerticalAlignment = VerticalAlignment.Center;
                // Отступ ячейки значения как в разметке (MainWindow.xaml:1249):
                // без него значения стояли на 6 пикселей левее своих заголовков,
                // у которых такой отступ есть.
                cell.HorizontalAlignment = HorizontalAlignment.Left;
                cell.Margin = new Thickness(6, 0, 6, 0);
                if (columns[i].Key == "Version")
                {
                    // Двойной щелчок открывает выбор версии платформы, как
                    // в разметке WPF (MainWindow.xaml:1230). До этого окно
                    // PlatformVersionPickerWindow собиралось, но из интерфейса
                    // Linux-версии было недостижимо.
                    ToolTip.SetTip(cell, LocalizationManager.T("Main.PlatformVersionTooltip"));
                    // Issue #250: растягиваем ячейку на всю ширину колонки, чтобы
                    // двойной клик по пустой области колонки тоже открывал выбор версии,
                    // а не запускал базу (текст при этом остаётся прижатым влево).
                    cell.HorizontalAlignment = HorizontalAlignment.Stretch;
                    cell.TextTrimming = TextTrimming.CharacterEllipsis;
                    cell.DoubleTapped += (_, e) =>
                    {
                        e.Handled = true;
                        // Issue #97: база берётся из DataContext в момент события,
                        // а не из замыкания: Avalonia переиспользует контейнеры
                        // дерева, и захлопнутая ib после пересборки списка могла
                        // уже не соответствовать этой строке.
                        if (ResolveRowBase(cell) is not { } versionIb)
                            return;
                        _vm?.PickPlatformVersionFor(versionIb);
                    };
                }
                else if (InfobasePropertiesTabs.IsConfigurationColumnKey(columns[i].Key))
                {
                    // Issue #355: двойной клик по колонкам «Конфигурация»/«№ релиза»
                    // открывает свойства базы сразу на вкладке «Платформа», как в
                    // WPF-версии. e.Handled подавляет обработчик запуска базы на карте.
                    ToolTip.SetTip(cell, LocalizationManager.T("Main.ConfigurationColumnTooltip"));
                    cell.DoubleTapped += (_, e) =>
                    {
                        e.Handled = true;
                        // Issue #97: база из DataContext события — см. ResolveRowBase.
                        if (ResolveRowBase(cell) is not { } propsIb)
                            return;
                        _vm?.OpenPropertiesOnPlatformTab(propsIb);
                    };
                }
                grid.Children.Add(cell);
                Grid.SetColumn(cell, dataColumn);
                dataColumn++;
            }

            // Кнопки действий в колонке «Действия»: запуск, конфигуратор,
            // изменить настройки, очистить кеш, удалить. Индекс колонки берётся
            // из общего построителя колонок (<see cref="AddListColumns"/>), как
            // у строки группы и заголовка: повторный расчёт здесь разошёлся бы
            // со строками при скрытых/перенесённых колонках (issue #300).
            // При скрытой колонке панель не строится вовсе, чтобы не оставалось
            // невидимых обработчиков на каждую строку (issue #158).
            var actionsCol = actionsIndex;
            ActionsPanel? actions = null;
            if (_vm?.ShowActionsColumn != false)
            {
                // Три действия, как в разметке WPF (MainWindow.xaml:1497-1517):
                // запуск, конфигуратор, очистка кеша. Правка настроек и удаление
                // в строке не показываются, они остаются в контекстном меню.
                actions = new ActionsPanel { Spacing = 1 };
                // Issue #121: кнопка запуска Предприятия несёт индикатор занятости
                // (issue #120/#103), остальные — обычные чипы без подсветки статуса.
                var launchBtn = RowActionButton(ib, "IconPlay", "LaunchEnterpriseCommand", LocalizationManager.T("Main.LaunchEnterpriseTooltip"), enterpriseLaunch: true);
                // Issue #128: при настройке «Действия только при наведении» кнопка
                // видна, пока курсор над карточкой строки или запущено Предприятие
                // (чип-индикатор остаётся видимым без наведения).
                BindActionsHoverVisibility(launchBtn, card, ib, nameof(Infobase.IsEnterpriseRunning));
                // Issue #128 (v1.0.1.59, 7OH): кнопки запуска живут в фиксированных
                // слотах — каждая иконка стоит на своём месте, скрытая кнопка
                // (Collapsed) не сдвигает соседей.
                actions.Children.Add(FixedLaunchSlot(launchBtn));
                // Issue #120 (v1.0.1.55): чип Конфигуратора — индикатор запуска, как у Предприятия.
                var configuratorBtn = RowActionButton(ib, "IconWrench", "LaunchConfiguratorCommand", LocalizationManager.T("Main.LaunchConfiguratorSectionTooltip"), configuratorLaunch: true);
                BindActionsHoverVisibility(configuratorBtn, card, ib, nameof(Infobase.IsConfiguratorRunning));
                actions.Children.Add(FixedLaunchSlot(configuratorBtn));
                // Служебная кнопка (очистка кеша) индикатора запуска не имеет —
                // при настройке видна только под курсором.
                var clearCacheBtn = RowActionButton(ib, "IconBroom", "ClearCacheCommand", LocalizationManager.T("Main.ClearCacheTooltip"));
                BindActionsHoverVisibility(clearCacheBtn, card, ib, runningPath: null);
                actions.Children.Add(clearCacheBtn);
                // Кнопки живут внутри панели, обрезанной по своей колонке: в узкой
                // колонке «Действия» лишние значки у автора пропадают, а у нас
                // рисовались поверх колонки «Сервер/База».
                grid.Children.Add(actions);
                Grid.SetColumn(actions, actionsCol);
            }

            if (_vm?.ShowTags == true)
            {
                // Теги идут второй строкой от левого края и до колонки действий,
                // а сами действия охватывают обе строки (MainWindow.xaml:1278
                // и 1318). У нас теги начинались с колонки имени и проходили под
                // действиями и остальными значениями.
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                if (actions is not null)
                    Grid.SetRowSpan(actions, 2);

                var tags = BuildRowTags(card, ib);
                // Теги начинаются с колонки имени, как и сам блок имени, и идут
                // до колонки действий: привязка уровня для отступа больше не нужна,
                // позицию строки держит контейнер дерева, а колонки сетки выравнивают
                // теги под именем на любой глубине вложенности (MainWindow.xaml:1316).
                tags.Margin = new Thickness(0, 2, 0, 0);
                grid.Children.Add(tags);
                Grid.SetRow(tags, 1);
                Grid.SetColumn(tags, NameRowColumn);
                Grid.SetColumnSpan(tags, Math.Max(1, actionsCol - NameRowColumn));
            }

            card.Child = grid;

            // Issue #130/#222: горизонтальная линия строки базы по нижней границе карточки.
            ApplyHorizontalGridLine(grid, bottomOffset: UiMetrics.RowPadV);

            // Двойной клик по строке базы запускает её в режиме по умолчанию
            // (issue #201): «1С:Предприятие» или «Конфигуратор» согласно DefaultLaunchMode.
            card.DoubleTapped += (_, _) =>
            {
                if (_vm is not { } vm)
                    return;
                // issue #96: двойной клик — запуск базы; сбой (например, утилизированный
                // контейнер) не должен уходить в Dispatcher как «Ошибка интерфейса».
                UiExceptionGuard.Guard(
                    "MainWindow.Avalonia.RowCard.DoubleTapped",
                    () =>
                    {
                // Issue #97: база из DataContext карточки в момент события, а не из
                // замыкания: контейнер строки переиспользуется при пересборке
                // плоского списка поиска, и клик по второй базе срабатывал по
                // данным первой.
                if (ResolveRowBase(card) is not { } tappedIb)
                    return;
                vm.SelectedInfobase = tappedIb;
                // Действие по двойному щелчку (функция №28 StartManager): «1С:Предприятие»,
                // «Конфигуратор» или «Ничего». Индивидуальное значение ИБ переопределяет
                // глобальную настройку (см. MainViewModel.ResolveDoubleClickAction).
                var dblAction = vm.ResolveDoubleClickAction(tappedIb);
                // Issue #120 (v1.0.1.55, 7OH): при действии «Ничего», если база сейчас
                // запущена (Предприятие и/или Конфигуратор), двойной щелчок предлагает
                // выбор окна. Issue #120 (v1.0.1.58, RafaIS): меню выбора — только при
                // отключённой колонке «Действия»; при включённой двойной клик с
                // «Ничего» ничего не делает (не путает — запуск кнопками).
                if (dblAction == Workspace1C.Models.DoubleClickAction.None)
                {
                    if (tappedIb.IsRunning)
                        ActivateAllWindowsOrNothing(vm, tappedIb, card, nothingAction: true);
                    return;
                }
                // Issue #120 (v1.0.1.55): действие «Активировать окно» — переход к
                // открытому окну Предприятия/Конфигуратора (одно — напрямую, несколько —
                // выбор окна; окон нет — ничего). Меню выбора — только при отключённой
                // колонке «Действия» (issue #120 v1.0.1.58, RafaIS).
                if (dblAction == Workspace1C.Models.DoubleClickAction.ActivateWindow)
                {
                    ActivateAllWindowsOrNothing(vm, tappedIb, card, nothingAction: false);
                    return;
                }
                // Issue #180: для базы на веб-сервере Конфигуратор недоступен —
                // двойной щелчок не должен запускать обычный экземпляр вместо него.
                if (dblAction == Workspace1C.Models.DoubleClickAction.Configurator)
                {
                    if (vm.LaunchConfiguratorCommand.CanExecute(null))
                        vm.LaunchConfiguratorCommand.Execute(null);
                }
                else
                {
                    vm.LaunchEnterpriseCommand.Execute(null);
                }
                    },
                    () => $"tapped={(ResolveRowBase(card)?.Id ?? "null")}");
            };

            // Ctrl+щелчок по телу строки — поставить/снять закладку (номер). Клики
            // по кнопкам строки (звезда/булавка/действия) обрабатываются самими
            // кнопками и сюда не всплывают, поэтому конфликта нет.
            card.PointerPressed += (_, e) =>
            {
                if (_vm is not { } vm)
                    return;
                if ((e.KeyModifiers & KeyModifiers.Control) == 0)
                    return;
                // issue #96: Ctrl+клик — закладка; guard, как у DoubleTapped выше.
                UiExceptionGuard.Guard(
                    "MainWindow.Avalonia.RowCard.PointerPressed",
                    () =>
                    {
                // Issue #97: база из DataContext события — см. ResolveRowBase.
                if (ResolveRowBase(card) is not { } pressedIb)
                    return;
                vm.ToggleBookmark(pressedIb);
                e.Handled = true;
                    },
                    () => $"pressed={(ResolveRowBase(card)?.Id ?? "null")}");
            };

            return card;
        }

        /// <summary>
        /// Issue #120 (v1.0.1.55): перечисляет ВСЕ открытые окна базы (Предприятие и
        /// Конфигуратор) и активирует: одно окно — напрямую, несколько — меню выбора
        /// у курсора, окон нет — ничего. Используется действием «Активировать окно»,
        /// двойным щелчком «Ничего» при запущенной базе и вкладкой «Запущенные».
        /// Перечисление — вне UI-потока, решение — через Dispatcher.
        /// </summary>
        internal static void ActivateAllWindowsOrNothing(
            ViewModels.MainViewModel vm, Infobase ib, Control placement, bool nothingAction)
        {
            // Issue #120 (v1.0.1.58, RafaIS): правило показа меню выбора окна —
            // только при отключённой колонке «Действия» (см. PlanAllWindowsDoubleClick);
            // «Ничего» при включённой колонке — ничего, «Активировать окно»/вкладка
            // «Запущенные» — первое окно. На Linux перечисление окон не поддержано
            // (список пуст) — правило не срабатывает, graceful fallback сохранён.
            var showActionsColumn = vm.ShowActionsColumn;
            System.Threading.Tasks.Task.Run(() => vm.GetRunningWindowsSafeAll(ib))
                .ContinueWith(t =>
                {
                    var windows = t.Result;
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        switch (Services.RunningWindowPlanner.PlanAllWindowsDoubleClick(
                                    windows.Count, showActionsColumn, nothingAction))
                        {
                            case Services.RunningWindowAction.ActivateSingle:
                                vm.ActivateWindowByHandle(windows[0].Handle);
                                break;
                            case Services.RunningWindowAction.ShowPicker:
                                ShowRunningWindowPicker(vm, windows, placement);
                                break;
                        }
                    });
                });
        }

        /// <summary>
        /// Issue #120: меню выбора открытого окна при нескольких запущенных
        /// экземплярах Предприятия. Окна уже перечислены вызывающим кодом (вне
        /// UI-потока); выбор пункта активирует соответствующее окно. Вызывается
        /// из двойного щелчка строки (LeveledTreeView.ActivateRunningEnterpriseOrLaunch)
        /// в UI-потоке.
        /// </summary>
        internal static void ShowRunningWindowPicker(ViewModels.MainViewModel vm,
            System.Collections.Generic.IReadOnlyList<Services.RunningWindowInfo> windows, Control placement)
        {
            var menu = new Avalonia.Controls.ContextMenu();
            // Issue #120 (v1.0.1.55, 7OH): меню выбора — в стиле текущей темы
            // (ModernContextMenu, как у всех контекстных меню программы) и У МЕСТА
            // указателя (PlacementMode.Pointer), а не у края целевого элемента.
            menu.Styled(Themes.ControlThemes.ModernContextMenu);
            menu.PlacementMode = Avalonia.Controls.PlacementMode.Pointer;
            foreach (var window in windows)
            {
                var captured = window;
                var item = new Avalonia.Controls.MenuItem
                {
                    Header = Services.RunningWindowPlanner.FormatWindowTitle(captured)
                };
                item.Click += (_, _) => vm.ActivateWindowByHandle(captured.Handle);
                menu.Items.Add(item);
            }
            menu.Open(placement);
        }

        /// <summary>
        /// База строки дерева на момент события (issue #97): берётся из DataContext
        /// элемента, отправившего событие, а не из замыкания на момент построения
        /// строки. Avalonia переиспользует контейнеры дерева, и захлопнутая в
        /// замыкание база после пересборки плоского списка (поиск перестраивает
        /// список на каждый ввод символа) переставала соответствовать строке —
        /// клик по второй найденной базе открывал данные первой. Для строки узла
        /// «Закреплённые» DataContext — обёртка PinnedInfobaseItem (issue #301),
        /// поэтому она разворачивается в реальную базу.
        /// </summary>
        private Infobase? ResolveRowBase(object? sender) => (sender as StyledElement)?.DataContext switch
        {
            Infobase rowBase => rowBase,
            ViewModels.PinnedInfobaseItem pinned => pinned.Base,
            _ => null
        };

        /// <summary>
        /// Номер слота Alt+N у избранной базы. Пусто, если слот не назначен:
        /// их девять, а избранных может быть больше.
        /// </summary>
        /// <summary>
        /// Ячейка отдельной колонки «Закладка» (issue #228): крупный контрастный бейдж
        /// с цифрой 1–9 и кликом для назначения/снятия слота мышкой.
        /// </summary>
        private Control BuildFavoriteSlotColumnCell(InfobaseRowCard card, Infobase infobase)
        {
            var digit = new TextBlock
            {
                FontSize = 11.5,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            ThemeBrushes.Bind(digit, TextBlock.ForegroundProperty, "AccentTextBrush");

            var badge = new Border
            {
                MinWidth = 18,
                Height = 19,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(2, 0),
                Margin = new Thickness(4, 0, 4, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Child = digit
            };
            ThemeBrushes.Bind(badge, Border.BackgroundProperty, "AccentBrush");

            void Apply()
            {
                var d = infobase.FavoriteHotkeyDisplay;
                digit.Text = d;
                badge.IsVisible = !string.IsNullOrEmpty(d);
            }
            Apply();

            card.AddSubscription(() =>
            {
                void OnChanged(object? _, PropertyChangedEventArgs e)
                {
                    if (e.PropertyName is nameof(Infobase.FavoriteHotkeyDisplay)
                        or nameof(Infobase.FavoriteHotkeyNumber)
                        or nameof(Infobase.IsFavorite))
                        Apply();
                }
                infobase.PropertyChanged += OnChanged;
                return new ActionDisposable(() => infobase.PropertyChanged -= OnChanged);
            });

            var cell = new Border
            {
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = badge
            };
            ToolTip.SetTip(cell, LocalizationManager.T("Column.FavoriteSlot.CellTooltip"));

            cell.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed || _vm is null)
                    return;
                e.Handled = true;
                var targetIb = ResolveRowBase(cell) ?? infobase;
                var menu = new ContextMenu().Styled(Themes.ControlThemes.ModernContextMenu);

                if (targetIb.FavoriteHotkeyNumber >= 1 && targetIb.FavoriteHotkeyNumber <= 9)
                {
                    var clearItem = new MenuItem
                    {
                        Header = LocalizationManager.T("Column.FavoriteSlot.Clear"),
                        Command = new RelayCommand(_ => _vm.RemoveBookmark(targetIb))
                    }.Styled(Themes.ControlThemes.ModernMenuItem);
                    menu.Items.Add(clearItem);
                    menu.Items.Add(new Separator());
                }

                for (var slot = 1; slot <= 9; slot++)
                {
                    var s = slot;
                    var owner = _vm.FindInfobaseByBookmarkSlot(s);
                    var suffix = owner is null
                        ? string.Empty
                        : ReferenceEquals(owner, targetIb)
                            ? " ✓"
                            : $" ({owner.NameDisplay})";
                    var item = new MenuItem
                    {
                        Header = $"{LocalizationManager.T("Column.FavoriteSlot.SlotPrefix")}{s}{suffix}",
                        Command = new RelayCommand(_ => _vm.AssignBookmarkSlot(targetIb, s))
                    }.Styled(Themes.ControlThemes.ModernMenuItem);
                    menu.Items.Add(item);
                }

                menu.Open(cell);
            };

            return cell;
        }

        /// <summary>Аккуратная kbd-плашка «Alt+N» сразу после названия базы (issue #228).</summary>
        private Control BuildFavoriteKbdPill(InfobaseRowCard card, Infobase infobase)
        {
            var text = new TextBlock
            {
                FontSize = 10,
                FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            ThemeBrushes.Bind(text, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");

            var pill = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1),
                Margin = new Thickness(7, 0, 0, 0),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.88,
                Child = text
            };
            ThemeBrushes.Bind(pill, Border.BackgroundProperty, "ContentBackgroundColorBrush");
            ThemeBrushes.Bind(pill, Border.BorderBrushProperty, "BorderColorBrush");

            void Apply()
            {
                var d = infobase.FavoriteHotkeyDisplay;
                text.Text = string.IsNullOrEmpty(d) ? string.Empty : "Alt+" + d;
                // Issue #228: при включённой отдельной колонке «Закладка» скрываем дубль Alt+N у имени.
                pill.IsVisible = _vm?.ShowFavoriteSlotColumn != true
                    && infobase.IsFavorite && !string.IsNullOrEmpty(d);
            }
            Apply();

            card.AddSubscription(() =>
            {
                void OnChanged(object? _, PropertyChangedEventArgs e)
                {
                    if (e.PropertyName is nameof(Infobase.FavoriteHotkeyDisplay)
                        or nameof(Infobase.FavoriteHotkeyNumber)
                        or nameof(Infobase.IsFavorite))
                        Apply();
                }
                infobase.PropertyChanged += OnChanged;
                return new ActionDisposable(() => infobase.PropertyChanged -= OnChanged);
            });
            return pill;
        }

        private Control FavoriteSlotBadge(InfobaseRowCard card, Infobase infobase)
        {
            var text = new TextBlock
            {
                FontSize = UiMetrics.ScaledRowFont(10),
                FontWeight = FontWeight.Bold,
                // Issue #61: тёмный текст на плашке избранного — кисть FavoriteTextBrush
                // (контраст к FavoriteColor по WCAG; раньше фиксированная константа #1C1917,
                // нечитаемая при тёмных пользовательских схемах).
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            ThemeBrushes.Bind(text, TextBlock.ForegroundProperty, "FavoriteTextBrush");

            // Отступы и минимум плашки ужаты против разметки: там колонка звезды
            // шириной 28 и содержимое кнопки выходит за её край, а WPF ничего
            // не обрезает. Здесь оно обрезалось, поэтому звезда с плашкой
            // укладываются в 30 целиком.
            var host = new Border
            {
                Child = text,
                CornerRadius = new CornerRadius(UiMetrics.RadiusSm),
                Padding = new Thickness(3, 0, 3, 1),
                Margin = new Thickness(2, 0, 0, 0),
                MinWidth = UiMetrics.Scaled(13),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            ThemeBrushes.Bind(host, Border.BackgroundProperty, "FavoriteBrush");

            void Apply()
            {
                text.Text = infobase.FavoriteHotkeyDisplay;
                // Issue #228: при включённой отдельной колонке «Закладка» скрываем мини-цифру на звёздочке.
                host.IsVisible = _vm?.ShowFavoriteSlotColumn != true
                    && infobase.IsFavorite && !string.IsNullOrEmpty(infobase.FavoriteHotkeyDisplay);
            }

            void OnChanged(object? _, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(Infobase.FavoriteHotkeyDisplay)
                    || e.PropertyName == nameof(Infobase.FavoriteHotkeyNumber)
                    || e.PropertyName == nameof(Infobase.IsFavorite))
                    Apply();
            }

            card.AddSubscription(() =>
            {
                infobase.PropertyChanged += OnChanged;
                Apply();
                return new ActionDisposable(() => infobase.PropertyChanged -= OnChanged);
            });

            return host;
        }

        private Button RowMarkButton(InfobaseRowCard card, Infobase infobase, string iconKey,
            string activeBrushKey, string stateProperty, Func<bool> isActive,
            string tooltip, string commandPath, Control? trailing = null)
        {
            var iconHost = IconHelper.MakeIcon(iconKey, UiMetrics.Scaled(UiMetrics.IconControl), out var icon);
            Control content = iconHost;
            if (trailing is not null)
            {
                var pair = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                pair.Children.Add(iconHost);
                pair.Children.Add(trailing);
                content = pair;
            }

            IBrush? active = null;
            IBrush? idle = null;
            IBrush? onAccent = null;
            void ApplyState()
            {
                // Issue #233: на выделенной строке и звезда, и закрепление остаются контрастными.
                IBrush? brush;
                if (card.IsRowSelected)
                {
                    brush = onAccent ?? (isActive() ? active : idle);
                    icon.Opacity = isActive() ? 1.0 : 0.9;
                }
                else
                {
                    brush = isActive() ? active : idle;
                    icon.Opacity = 1.0;
                }
                if (brush is not null)
                    icon.Fill = brush;
            }

            card.AddSubscription(() => Application.Current?.GetResourceObservable(activeBrushKey)
                .Subscribe(new BrushObserver(brush => active = brush, ApplyState)));
            card.AddSubscription(() => Application.Current?.GetResourceObservable("TextSecondaryBrush")
                .Subscribe(new BrushObserver(brush => idle = brush, ApplyState)));
            card.AddSubscription(() => Application.Current?.GetResourceObservable("TextOnAccentBrush")
                .Subscribe(new BrushObserver(brush => onAccent = brush, ApplyState)));
            card.AddSubscription(() =>
            {
                void OnSelChanged(bool _) => ApplyState();
                card.SelectionChanged += OnSelChanged;
                return new ActionDisposable(() => card.SelectionChanged -= OnSelChanged);
            });

            void OnInfobaseChanged(object? _, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == stateProperty)
                    ApplyState();
            }

            card.AddSubscription(() =>
            {
                infobase.PropertyChanged += OnInfobaseChanged;
                // Состояние могло измениться, пока строка была отсоединена.
                ApplyState();
                return new ActionDisposable(() => infobase.PropertyChanged -= OnInfobaseChanged);
            });

            var button = new Button
            {
                Content = content,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                MinWidth = 0,
                MinHeight = 0,
                // Своей ширины у кнопки нет: она лежит в ведущем блоке строки
                // и пакуется вплотную к соседям, как в разметке.
                HorizontalAlignment = HorizontalAlignment.Left,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                CommandParameter = infobase
            };
            ToolTip.SetTip(button, tooltip);
            UiAutomation.SetNameFromTip(button);
            // Команда живёт во вьюмодели, а контекстом строки служит сама база,
            // поэтому источник привязки указывается явно.
            button.Bind(Button.CommandProperty, new Binding(commandPath) { Source = _vm });
            return button;
        }

        /// <summary>
        /// Кнопка действия в колонке «Действия» строки базы: значок в круглой
        /// подложке-кружке (issue #121, v1.0.1.54: единый стиль с индикаторами запуска —
        /// кружок + подсветка при выделении строки), команда из вьюмодели, параметром
        /// служит сама информационная база строки. Кнопка выровнена по левому краю колонки.
        /// </summary>
        /// <param name="colorHex">
        /// Явный цвет значка. У автора кнопки строки вторичного цвета, кроме
        /// удаления: оно красное.
        /// </param>
        /// <param name="enterpriseLaunch">
        /// Кнопка запуска Предприятия (issue #120/#103): подложка и значок показывают
        /// индикатор занятости — оранжевый (обычный запуск) / синий (/DEBUG) значок,
        /// зависший процесс — белый значок на красном чипе.
        /// <summary>
        /// «Действия только при наведении» (issue #128): привязывает видимость кнопки
        /// колонки «Действия» к решению чистого <see cref="ActionsHoverPlanner"/>
        /// (обёртка — <see cref="RowActionHoverVisibilityConverter"/>): кнопка видна,
        /// когда настройка выключена, курсор над карточкой строки или запущен
        /// соответствующий режим (для служебной кнопки — только hover).
        /// </summary>
        /// <param name="button">Кнопка колонки «Действия» строки базы.</param>
        /// <param name="card">Карточка строки: её IsPointerOver — курсор над строкой.</param>
        /// <param name="ib">База строки: источник признака запущенного режима.</param>
        /// <param name="runningPath">Имя свойства запущенного режима (IsEnterpriseRunning/
        /// IsConfiguratorRunning) или null для служебной кнопки без индикатора.</param>
        /// <summary>
        /// Фиксированный слот кнопки в колонке «Действия» (issue #128,
        /// v1.0.1.59, 7OH): панель постоянной ширины (кружок 18 px + поля кнопки
        /// 1,0 с двух сторон). В режиме «Действия только при наведении» скрытая
        /// (Collapsed) кнопка не освобождает слот — соседние иконки не сдвигаются:
        /// у строк баз Предприятие всегда первый слот, Конфигуратор — второй.
        /// Issue #128 (v1.0.1.60, 7OH «для папок подвиг повторить»): тот же слот
        /// используется и у строк групп — «править» всегда первый слот,
        /// «удалить» второй; появление/исчезновение кнопок папки не дёргает
        /// раскладку.
        /// </summary>
        /// <param name="button">Кнопка колонки «Действия» (запуск у строк баз,
        /// править/удалить у строк групп).</param>
        private static Panel FixedLaunchSlot(Control button)
        {
            var slot = new Panel
            {
                Width = UiMetrics.Scaled(22),
                Height = UiMetrics.Scaled(22)
            };
            // Кнопка уже выровнена по центру слота (RowActionButton).
            slot.Children.Add(button);
            return slot;
        }

        private void BindActionsHoverVisibility(Control button, InfobaseRowCard card, Infobase ib, string? runningPath)
        {
            if (_vm is null)
                return;
            button.Bind(Visual.IsVisibleProperty, new MultiBinding
            {
                Converter = new RowActionHoverVisibilityConverter(),
                Bindings =
                {
                    new Binding(nameof(MainViewModel.ActionsHoverOnly)) { Source = _vm },
                    new Binding(nameof(InputElement.IsPointerOver)) { Source = card },
                    runningPath is null
                        ? new Binding { Source = false }
                        : new Binding(runningPath) { Source = ib }
                }
            });
        }

        /// <summary>
        /// «Действия только при наведении» для строки ГРУППЫ (issue #128, v1.0.1.60,
        /// 7OH «для папок подвиг повторить»): привязывает видимость кнопки («править»/
        /// «удалить») к решению чистого <see cref="ActionsHoverPlanner"/> (обёртка —
        /// <see cref="RowActionHoverVisibilityConverter"/>): кнопка видна, когда
        /// настройка выключена или курсор над строкой группы. У групп нет кнопок
        /// запуска и чипов-индикаторов запущенных режимов, поэтому третий вход
        /// конвертера — константа false, как у служебной кнопки очистки кеша в
        /// строке базы: «видимой без наведения» кнопки у папки не бывает вовсе.
        /// </summary>
        /// <param name="button">Кнопка колонки «Действия» строки группы.</param>
        /// <param name="rowRoot">Корень строки группы (Border-заголовок из
        /// <see cref="BuildGroupRow"/>): его IsPointerOver — курсор над строкой.</param>
        private void BindGroupActionsHoverVisibility(Control button, Control rowRoot)
        {
            if (_vm is null)
                return;
            button.Bind(Visual.IsVisibleProperty, new MultiBinding
            {
                Converter = new RowActionHoverVisibilityConverter(),
                Bindings =
                {
                    new Binding(nameof(MainViewModel.ActionsHoverOnly)) { Source = _vm },
                    new Binding(nameof(InputElement.IsPointerOver)) { Source = rowRoot },
                    // У групп нет запущенных режимов — чипов-индикаторов без наведения не бывает.
                    new Binding { Source = false }
                }
            });
        }

        /// </param>
        private Control RowActionButton(Infobase ib, string iconKey, string commandPath, string tooltip,
            string? colorHex = null, bool enterpriseLaunch = false, bool configuratorLaunch = false)
        {
            // Issue #125 (v1.0.1.58): масштаб значка внутри кружка по набору иконок —
            // Предприятие (IconPlay) крупнее у Fluent и Material, Конфигуратор
            // (IconWrench) — только у Material; прочие значки чипов и остальные
            // наборы — без изменений (кружок 18 px не меняется).
            var glyphKind = iconKey switch
            {
                "IconPlay" => Themes.ChipGlyphKind.Enterprise,
                "IconWrench" => Themes.ChipGlyphKind.Configurator,
                _ => Themes.ChipGlyphKind.None
            };
            var glyphSize = Themes.ChipGlyphScale.Scale(UiMetrics.Scaled(16), Themes.IconSetState.Instance.Current, glyphKind);
            Control glyph;
            if (enterpriseLaunch || configuratorLaunch)
            {
                // Issue #120/#103: цвет значка — индикатор запуска: мульти-конвертер
                // (запущено / статус отклика / отладка). Ручная привязка Fill —
                // авто-обновление IconHelper по набору иконок отключается.
                // Issue #120 (v1.0.1.55, 7OH): чип Конфигуратора красится так же, как
                // чип Предприятия («красит только у предприятия» — исправлено):
                // запущен — оранжевый значок, зависший процесс — белый на красном чипе.
                // Issue #107 (v1.0.1.55): значок укрупнён 15 → 16 px — пропорция
                // кружка 22 px, как у одобренных чипов-индикаторов 18/16.
                glyph = IconHelper.MakeIcon(iconKey, glyphSize, out var glyphPath);
                IconHelper.Untrack(glyphPath);
                glyphPath.Bind(Avalonia.Controls.Shapes.Path.FillProperty, new MultiBinding
                {
                    Bindings =
                    {
                        configuratorLaunch
                            ? new Binding(nameof(Infobase.IsConfiguratorRunning)) { Source = ib }
                            : new Binding(nameof(Infobase.IsEnterpriseRunning)) { Source = ib },
                        configuratorLaunch
                            ? new Binding(nameof(Infobase.ConfiguratorRunningStatus)) { Source = ib }
                            : new Binding(nameof(Infobase.EnterpriseRunningStatus)) { Source = ib },
                        // У Конфигуратора нет «отладки» — константа false (триггер отладки не сработает).
                        configuratorLaunch
                            ? new Binding { Source = false }
                            : new Binding(nameof(Infobase.IsEnterpriseDebugRunning)) { Source = ib }
                    },
                    Converter = new RowActionGlyphBrushConverter()
                });
            }
            else
            {
                // Issue #107 (v1.0.1.55): значок укрупнён 15 → 16 px (кружок 22 px),
                // центрирование задано ниже явно (HorizontalAlignment/VerticalAlignment).
                glyph = IconHelper.MakeIcon(iconKey, glyphSize,
                    colorHex is null ? "TextSecondaryBrush" : colorHex);
            }

            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;

            // Круглая подложка-кружок (issue #121): единый стиль с чипами индикаторов
            // запуска (BuildRunningChip, issue #101/#103). Кисти — по выделению строки
            // и (у кнопки Предприятия) по статусу зависшего процесса.
            // Issue #121 (v1.0.1.55): кружок уменьшен 22 → 18 px с значком 16 px —
            // пропорция как у одобренных чипов-индикаторов 18/16 (7OH: «кружки явно
            // больше, чем надо»); чип перестаёт распирать низкие строки групп.
            var chip = new Border
            {
                Width = UiMetrics.Scaled(18),
                Height = UiMetrics.Scaled(18),
                CornerRadius = new CornerRadius(UiMetrics.Scaled(9)),
                BorderThickness = new Thickness(1),
                Child = glyph
            };
            // Выделение строки: у контейнера TreeViewItem, не у самой базы
            // (совпадает с выделением фона строки, InfobaseRowCard).
            var selectedBinding = new Binding("IsSelected")
            {
                RelativeSource = new RelativeSource
                {
                    Mode = RelativeSourceMode.FindAncestor,
                    AncestorType = typeof(TreeViewItem)
                }
            };
            // Issue #120 (v1.0.1.55): чип Конфигуратора смотрит на свой статус
            // (ConfiguratorRunningStatus), чип Предприятия — на свой.
            var statusBinding = configuratorLaunch
                ? new Binding(nameof(Infobase.ConfiguratorRunningStatus)) { Source = ib }
                : new Binding(nameof(Infobase.EnterpriseRunningStatus)) { Source = ib };
            chip.Bind(Border.BackgroundProperty, new MultiBinding
            {
                Bindings = { statusBinding, selectedBinding },
                Converter = new RowActionChipBrushConverter(),
                ConverterParameter = enterpriseLaunch
                    ? RowActionChipBrushConverter.BackgroundParameter
                    : RowActionChipBrushConverter.BackgroundPlainParameter
            });
            chip.Bind(Border.BorderBrushProperty, new MultiBinding
            {
                Bindings = { statusBinding, selectedBinding },
                Converter = new RowActionChipBrushConverter(),
                ConverterParameter = enterpriseLaunch
                    ? RowActionChipBrushConverter.BorderParameter
                    : RowActionChipBrushConverter.BorderPlainParameter
            });

            // Оформление берёт тема IconButton разметки: у автора все пять команд
            // строки идут этим стилем с полем 1,0 (MainWindow.xaml:1282).
            // Своя кнопка была нужна, пока темы не было: штатная тема Fluent красит
            // не саму кнопку, а её внутренний ContentPresenter, и локальный
            // прозрачный фон её не перебивал.
            var button = new Button
            {
                Content = chip,
                Margin = new Thickness(1, 0),
                Padding = new Thickness(0),
                Width = UiMetrics.Scaled(20),
                Height = UiMetrics.Scaled(20),
                MinWidth = 0,
                MinHeight = 0,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                CommandParameter = ib
            };
            // Issue #224/#239: контрастная подсветка кнопки действия на строке под мышкой
            // без изменения BorderThickness (исключает сдвиг/дребезг иконки при наведении).
            button.Styled(Themes.ControlThemes.RowActionChipButton);
            button.PointerEntered += (_, _) =>
            {
                Themes.ThemeBrushes.Bind(chip, Border.BackgroundProperty, "CardBackgroundBrush");
                Themes.ThemeBrushes.Bind(chip, Border.BorderBrushProperty, "AccentBrush");
            };
            button.PointerExited += (_, _) =>
            {
                chip.Bind(Border.BackgroundProperty, new MultiBinding
                {
                    Bindings = { statusBinding, selectedBinding },
                    Converter = new RowActionChipBrushConverter(),
                    ConverterParameter = enterpriseLaunch
                        ? RowActionChipBrushConverter.BackgroundParameter
                        : RowActionChipBrushConverter.BackgroundPlainParameter
                });
                chip.Bind(Border.BorderBrushProperty, new MultiBinding
                {
                    Bindings = { statusBinding, selectedBinding },
                    Converter = new RowActionChipBrushConverter(),
                    ConverterParameter = enterpriseLaunch
                        ? RowActionChipBrushConverter.BorderParameter
                        : RowActionChipBrushConverter.BorderPlainParameter
                });
            };
            ToolTip.SetTip(button, tooltip);
            UiAutomation.SetNameFromTip(button);
            // Команда живёт во вьюмодели, а контекстом строки служит сама база.
            button.Bind(Button.CommandProperty, new Binding(commandPath) { Source = _vm });
            return button;
        }

        /// <summary>Объединяет непустые фрагменты в одну строку с разделителем «•».</summary>
        /// <summary>
        /// Значок «запущено 1С:Предприятие» — сплошной треугольник Play (Material Design
        /// «Play»). Прежний IconRunning был кружком с вырезанным треугольником: внутри
        /// круглого чипа он превращался в «кружок в кружке» и читался мелко (issue #101).
        /// </summary>
        internal const string RunningEnterpriseGlyph = "M8,5.14V19.14L19,12.14L8,5.14Z";

        /// <summary>
        /// Круглый чип-подложка значка режима запуска (issue #101, Вариант 4): 18 px,
        /// без внутренних полей (значок центруется сам), фон и обводка — по статусу
        /// отклика процесса через <see cref="RunningChipBrushConverter"/>.
        /// </summary>
        private static Border BuildRunningChip(Infobase ib, string visibilityPath, string statusPath, double leftMargin)
        {
            var chip = new Border
            {
                Width = UiMetrics.Scaled(18),
                Height = UiMetrics.Scaled(18),
                CornerRadius = new CornerRadius(UiMetrics.Scaled(9)),
                VerticalAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(UiMetrics.Scaled(leftMargin), 0, 0, 0)
            };
            // issue #101: фон/обводка чипа — по пер-режимному статусу (statusPath),
            // а не по общему RunningStatus.
            chip.Bind(Border.BackgroundProperty,
                new Avalonia.Data.Binding(statusPath)
                {
                    Source = ib,
                    Converter = new RunningChipBrushConverter(),
                    ConverterParameter = "bg"
                });
            chip.Bind(Border.BorderBrushProperty,
                new Avalonia.Data.Binding(statusPath)
                {
                    Source = ib,
                    Converter = new RunningChipBrushConverter(),
                    ConverterParameter = "border"
                });
            chip.Bind(Visual.IsVisibleProperty,
                new Avalonia.Data.Binding(visibilityPath) { Source = ib });
            return chip;
        }

        private static string JoinSegments(params string?[] parts)
        {
            var nonEmpty = parts
                .Select(p => (p ?? string.Empty).Trim())
                .Where(p => p.Length > 0 && p != "—")
                .ToList();
            return nonEmpty.Count == 0 ? string.Empty : string.Join("  •  ", nonEmpty);
        }

        /// <summary>Строка вторичной информации: приглушённый текст из темы с подсказкой по полному значению.</summary>
        private static TextBlock SecondaryText(string text, InfobaseRowCard? owner = null)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = UiMetrics.RowSecondaryFont,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            ToolTip.SetTip(block, text);
            if (owner is null)
                ThemeBrushes.Bind(block, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            else
                ThemeBrushes.Bind(block, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            return block;
        }

        private Control BuildRightPanel()
        {
            // Компактная правая панель: primary-запуски на всю ширину, вторичные
            // действия — списком в один столбец, секции без тяжёлых карточек.
            // Отступы держит само содержимое, а не Padding у ScrollViewer:
            // его отступ не входит в прокручиваемую высоту, и нижняя кнопка
            // становилась недостижимой, от неё была видна одна рамка.
            // Верхний отступ приведён к стандартному (12), как в WPF-версии и левой
            // колонке: прежний зазор 56 «отодвигал» блок запуска вниз и выглядел
            // «конским отступом перед кнопками справа» (issue #167). Теперь кнопка
            // запуска поднята и стоит вровень с верхними сегментами левой колонки.
            var panel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Spacing = UiMetrics.ActionGridGap,
                Margin = new Thickness(12, 12)
            };
            _rightPanelContent = panel;

            // Заголовок базы
            var nameBlock = new TextBlock
            {
                FontSize = UiMetrics.ScaledFont(16),
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            nameBlock.Bind(TextBlock.TextProperty, new Binding("RightPanelTitle"));

            var groupBlock = new TextBlock
            {
                FontSize = UiMetrics.ScaledFont(12),
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            ThemeBrushes.Bind(groupBlock, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            groupBlock.Bind(TextBlock.TextProperty, new Binding("RightPanelSubtitle"));

            // Заголовок сеткой, а не горизонтальной панелью: в панели подпись
            // получала бы бесконечную ширину и не переносилась бы по словам.
            var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            // Значок базы показывается только когда база выбрана: при выбранной
            // группе и при пустом выборе он висел бы один без подписи.
            // Значок 28 акцентной кистью и правым полем 10, как в разметке
            // (MainWindow.xaml:1709). Контур привязывается к самому Path внутри
            // холста: у Viewbox такого свойства нет, и привязка молча не работала.
            var headerIcon = BuildAvaloniaRightPanelBaseIcon();
            headerIcon.Margin = new Thickness(0, 0, 10, 0);
            headerIcon.Bind(Control.IsVisibleProperty, new Binding("HasRightPanelIcon"));
            header.Children.Add(headerIcon);
            var headerText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            headerText.Children.Add(nameBlock);
            headerText.Children.Add(groupBlock);
            header.Children.Add(headerText);
            Grid.SetColumn(headerText, 1);

            // Подсказка «выберите базу» отдельной строкой под заголовком,
            // как в WPF: там она видна, пока база не выбрана.
            var hintBlock = new TextBlock
            {
                FontSize = UiMetrics.ScaledFont(11.5),
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.7,
                Margin = new Thickness(0, 0, 0, 4)
            };
            hintBlock.Bind(TextBlock.TextProperty, new Binding("RightPanelHint"));
            // Подсказка «выберите базу» скрыта и в компактном режиме правой панели
            // (issue #149): иначе при выделении группы сверху появлялась лишняя строка
            // информации. Видимость — производное от «подробности включены» и «база
            // не выбрана», поэтому вынесено в свойство модели ShowRightPanelHint.
            hintBlock.Bind(Control.IsVisibleProperty, new Binding("ShowRightPanelHint"));
            // Заголовок выбранной базы скрыт вместе с подробностями и при пустом
            // выборе, как в разметке (MainWindow.xaml:1694-1706): раньше он висел
            // в узкой панели всегда.
            header.Bind(Control.IsVisibleProperty, new Binding("ShowRightPanelDetails"));
            panel.Children.Add(header);
            panel.Children.Add(hintBlock);

            // Запуск 1С:Предприятие (primary) — акцентная кнопка запуска с меню
            // дополнительных вариантов.
            var launchEnterpriseBlock = BuildLaunchSplitButton(
                "IconPlay",
                LocalizationManager.T("Main.Enterprise"),
                "LaunchEnterpriseCommand",
                LocalizationManager.T("Main.LaunchEnterpriseTooltip"),
                primary: true,
                new (string, string, string?, string?, string?)[]
                {
                    (LocalizationManager.T("Main.LaunchWithParams"), "LaunchEnterpriseWithParamsCommand", "IconTune", "@InfoBrush", _vm?.HotkeyEnterpriseWithParams),
                    (LocalizationManager.T("Main.LaunchWithAuth"), "LaunchEnterpriseWithAuthCommand", "IconAccountKey", "@PurpleAccentBrush", _vm?.HotkeyEnterpriseWithAuth)
                });

            // Конфигуратор — secondary full-width (без отдельной тяжёлой карточки).
            var launchConfiguratorBlock = BuildLaunchSplitButton(
                "IconWrench",
                LocalizationManager.T("Main.SectionConfigurator"),
                "LaunchConfiguratorCommand",
                LocalizationManager.T("Main.LaunchConfiguratorSectionTooltip"),
                primary: false,
                new (string, string, string?, string?, string?)[]
                {
                    (LocalizationManager.T("Main.LaunchWithParams"), "LaunchConfiguratorWithParamsCommand", "IconTune", "@InfoBrush", _vm?.HotkeyConfiguratorWithParams),
                    (LocalizationManager.T("Main.LaunchWithAuth"), "LaunchConfiguratorWithAuthCommand", "IconAccountKey", "@PurpleAccentBrush", _vm?.HotkeyConfiguratorWithAuth)
                },
                configuratorButton: true);

            // Остальные действия («Очистить кеш», «Изменить настройки», «Удалить»,
            // «Добавить») перенесены в колонку «Действия» строк базы и верхнюю панель
            // команд. Здесь остаются вторичные действия списком.
            // Отдельной кнопки родного стартера 1С больше нет (issue #91): при первом
            // запуске «1С:Стартер» автоматически переносится в группу «Мои программы»,
            // где его можно переименовать, скрыть или удалить.

            // Переход по ссылке идёт после карточки сессии, как в разметке.
            // «Перейти по ссылке» открывает диалог ввода ссылки и не требует выбранной
            // базы, поэтому кнопка активна всегда (подсказку задаёт CompactActionButtonBound).
            var byLinkButton = CompactActionButtonBound("IconLink", "OpenByLinkCaption", "OpenInfobaseByLinkCommand",
                LocalizationManager.T("Main.OpenLinkTooltip"), "@InfoBrush", "IconArrowRight", colorTextToo: false,
                iconSize: UiMetrics.Scaled(16), widePadding: new Thickness(14, 0), narrowPadding: new Thickness(6, 0));
            var byLinkBlock = BuildActionList(byLinkButton);

            // Бейджи «Избранное» и «Закреплено», как в разметке WPF: цвета там
            // заданы явно и одинаковы в обеих темах, поэтому берутся числом.
            var badges = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };

            // Аудит UI P2b: фон и текст бейджа «Избранное» — theme-кисти
            // FavoriteBadgeBrush/FavoriteBadgeTextBrush с вариантами Light/Dark,
            // а не жёсткий #FEF3C7, который «светился» в тёмной теме.
            var favoriteBadge = Badge(null);
            ThemeBrushes.Bind(favoriteBadge, Border.BackgroundProperty, "FavoriteBadgeBrush");
            favoriteBadge.Child = BadgeContent("IconStar", "@WarningBrush", textBinding:
                new MultiBinding
                {
                    StringFormat = "{0} {1}",
                    Bindings =
                    {
                        new Binding { Source = LocalizationManager.T("Main.Favorites") },
                        new Binding("SelectedInfobase.FavoriteHotkeyDisplay")
                    }
                }, themeBrushKey: "FavoriteBadgeTextBrush");
            favoriteBadge.Bind(Control.IsVisibleProperty, new Binding("SelectedInfobase.IsFavorite"));
            badges.Children.Add(favoriteBadge);

            // Плашка закрепления (аудит UI, п. 2.5): фон и текст берутся из темы
            // (PinnedBadgeBrush/PinnedBadgeTextBrush), а не из фиксированных светлых цветов.
            var pinnedBadge = Badge("#EDE9FE");
            ThemeBrushes.Bind(pinnedBadge, Border.BackgroundProperty, "PinnedBadgeBrush");
            pinnedBadge.Child = BadgeContent("IconPin", "@PurpleAccentBrush", null,
                new Binding { Source = LocalizationManager.T("Main.PinnedLabel") }, "PinnedBadgeTextBrush");
            pinnedBadge.Bind(Control.IsVisibleProperty, new Binding("SelectedInfobase.IsPinned"));
            badges.Children.Add(pinnedBadge);

            var tagsHeader = ThemedIconAndText("IconTag", LocalizationManager.T("Main.Tags"),
                "TextSecondaryColorBrush", 14, centered: false);
            var tagsList = new ItemsControl
            {
                Margin = new Thickness(0, 0, 0, 4),
                ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel()),
                ItemTemplate = new FuncDataTemplate<string>((tag, _) =>
                {
                    var chip = new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(8, 3),
                        Margin = new Thickness(0, 0, 4, 4),
                        BorderThickness = new Thickness(1),
                        Child = ThemedIconAndText("IconTag", tag ?? "", "AccentColorBrush", 10, centered: false)
                    };
                    ThemeBrushes.Bind(chip, Border.BackgroundProperty, "ItemHoverBrush");
                    ThemeBrushes.Bind(chip, Border.BorderBrushProperty, "BorderColorBrush");
                    return chip;
                })
            };
            tagsList.Bind(ItemsControl.ItemsSourceProperty, new Binding("SelectedInfobase.Tags"));
            var tagsBlock = new StackPanel { Spacing = 4 };
            tagsBlock.Children.Add(tagsHeader);
            tagsBlock.Children.Add(tagsList);

            // Информация о подключении (issue #138, 1.0.1.84): строки строятся по виду
            // базы (ConnectionInfoPresenter), поэтому у файловых и веб-баз нет
            // дублирования пути, а заголовки соответствуют типу подключения.
            // Блок сведений подчинён переключателю подробностей правой панели,
            // как в WPF: там по нему прячется та же таблица.
            var connectionLabel = SectionLabel(LocalizationManager.T("Main.SectionConnInfo"));

            // Кнопка «Открыть каталог» рядом с заголовком — только для файловой базы
            // (issue #138, 1.0.1.84); видимостью управляет ShowOpenFolderLink.
            var openFolderButton = new Button
            {
                Content = LocalizationManager.T("Main.ConnectionInfo.OpenFolder"),
                Padding = new Thickness(10, 3),
                FontSize = UiMetrics.ScaledFont(11)
            };
            openFolderButton.Styled(ControlThemes.SecondaryButton);
            openFolderButton.Bind(Control.IsVisibleProperty, new Binding("ShowOpenFolderLink"));
            openFolderButton.Bind(Button.CommandProperty, new Binding("OpenInfobaseFolderCommand"));

            var connectionHeader = new Grid();
            connectionHeader.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            connectionHeader.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(connectionLabel, 0);
            Grid.SetColumn(openFolderButton, 1);
            connectionHeader.Children.Add(connectionLabel);
            connectionHeader.Children.Add(openFolderButton);

            var connectionCard = PlainCard(new ItemsControl
            {
                ItemsSource = _vm?.ConnectionInfoFields,
                ItemTemplate = new FuncDataTemplate<ConnectionInfoFieldInfo>((row, _) => BuildConnectionInfoRow(row))
            });
            connectionCard.Bind(Control.IsVisibleProperty, new Binding("ShowConnectionInfo"));

            // Блок «Текущая сессия»: значения действуют только на следующий запуск.
            var sessionCard = BuildSessionCard();

            // Описание (стиль из Workspace1C): значение TextPrimaryBrush, нижний отступ.
            var desc = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = UiMetrics.ScaledFont(12),
                Margin = new Thickness(0, 0, 0, 10)
            };
            ThemeBrushes.Bind(desc, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            desc.Bind(TextBlock.TextProperty, new Binding("SelectedInfobase.Description"));
            var descriptionLabel = SectionLabel(LocalizationManager.T("Main.Description"), smallCaps: false);

            // Порядок блоков взят из разметки WPF: сведения о подключении, описание,
            // теги, затем действия и текущая сессия. Раньше действия стояли первыми.
            // Подписи секций подчинены тем же условиям, что и их содержимое:
            // иначе в компактной панели и без выбранной базы висели заголовки
            // без содержимого.
            // Плашки «Избранное»/«Закреплено» видны вместе с подробностями (issue #300):
            // в WPF они лежат внутри сворачиваемого блока подробностей, а здесь висели
            // над кнопками запуска в узкой панели, где их принимали за артефакты.
            badges.Bind(Control.IsVisibleProperty, new Binding("ShowConnectionInfo"));
            connectionHeader.Bind(Control.IsVisibleProperty, new Binding("ShowConnectionInfo"));
            descriptionLabel.Bind(Control.IsVisibleProperty, new Binding("ShowConnectionInfo"));
            desc.Bind(Control.IsVisibleProperty, new Binding("ShowConnectionInfo"));
            tagsBlock.Bind(Control.IsVisibleProperty, new Binding("ShowConnectionInfo"));

            panel.Children.Add(badges);
            panel.Children.Add(connectionHeader);
            panel.Children.Add(connectionCard);
            panel.Children.Add(descriptionLabel);
            panel.Children.Add(desc);
            panel.Children.Add(tagsBlock);

            // Линия и заголовок «Действия» перед кнопками запуска, как в разметке.
            // Обе видны только при показанных подробностях правой панели.
            var actionsSeparator = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 4, 0, 12)
            };
            ThemeBrushes.Bind(actionsSeparator, Border.BackgroundProperty, "BorderColorBrush");
            actionsSeparator.Bind(Control.IsVisibleProperty, new Binding("ShowRightPanelDetails"));
            panel.Children.Add(actionsSeparator);

            var actionsLabel = new TextBlock
            {
                Text = LocalizationManager.T("Main.Actions"),
                FontSize = UiMetrics.ScaledFont(12),
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            ThemeBrushes.Bind(actionsLabel, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            actionsLabel.Bind(Control.IsVisibleProperty, new Binding("ShowRightPanelDetails"));
            panel.Children.Add(actionsLabel);

            panel.Children.Add(launchEnterpriseBlock);
            panel.Children.Add(launchConfiguratorBlock);

            // Популярные быстрые команды по выбранной базе (стиль Концепта 1):
            // Кэш, Бэкап, Папка, Править.
            var quickActionsGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,4,*,4,*,4,*"),
                Margin = new Thickness(0, 4, 0, 6)
            };
            quickActionsGrid.Bind(Control.IsVisibleProperty, new Binding("ShowRightPanelDetails"));
            quickActionsGrid.Bind(Control.IsEnabledProperty, new Binding("IsInfobaseSelected"));

            Button BuildQuickActionTile(string iconKey, string labelKey, string commandPath, string tooltipKey, string? iconBrushKey, bool passSelectedBase = false)
            {
                var tileIcon = IconHelper.MakeIcon(iconKey, UiMetrics.Scaled(16), iconBrushKey ?? "TextSecondaryBrush");
                tileIcon.HorizontalAlignment = HorizontalAlignment.Center;
                var tileLabel = new TextBlock
                {
                    Text = LocalizationManager.T(labelKey),
                    FontSize = UiMetrics.ScaledFont(10.5),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                ThemeBrushes.Bind(tileLabel, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
                var tileBtn = new Button
                {
                    Padding = new Thickness(4, 7),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Content = new StackPanel
                    {
                        Spacing = 3,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Children = { tileIcon, tileLabel }
                    }
                };
                tileBtn.Styled(Themes.ControlThemes.SecondaryButton);
                ToolTip.SetTip(tileBtn, LocalizationManager.T(tooltipKey));
                tileBtn.Bind(Button.CommandProperty, new Binding(commandPath));
                if (passSelectedBase)
                    tileBtn.Bind(Button.CommandParameterProperty, new Binding("SelectedInfobase"));
                return tileBtn;
            }

            var qaCache = BuildQuickActionTile("IconBroom", "Main.QuickAction.Cache", "ClearCacheCommand", "Main.ClearCacheTooltip", "@WarningBrush", passSelectedBase: true);
            var qaBackup = BuildQuickActionTile("IconBackup", "Main.QuickAction.Backup", "ShowBackupScenariosCommand", "Backup.ScenariosTitle", "@InfoBrush");
            var qaFolder = BuildQuickActionTile("IconFolderOpen", "Main.QuickAction.Folder", "OpenInfobaseFolderCommand", "Main.OpenFolder", "@AccentBrush");
            var qaEdit = BuildQuickActionTile("IconEdit", "Main.QuickAction.Edit", "EditInfobaseCommand", "Main.EditBaseTooltip", "TextSecondaryBrush");
            Grid.SetColumn(qaCache, 0);
            Grid.SetColumn(qaBackup, 2);
            Grid.SetColumn(qaFolder, 4);
            Grid.SetColumn(qaEdit, 6);
            quickActionsGrid.Children.Add(qaCache);
            quickActionsGrid.Children.Add(qaBackup);
            quickActionsGrid.Children.Add(qaFolder);
            quickActionsGrid.Children.Add(qaEdit);
            panel.Children.Add(quickActionsGrid);

            // Группа «Мои программы» (issue #91): свои программы под кнопками запуска
            // конфигуратора; скрыта, если программ нет.
            panel.Children.Add(BuildCustomProgramsBlock());

            // Линия между запуском и остальными действиями (MainWindow.xaml:2097).
            var afterStarterSeparator = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 10, 0, 10),
                Opacity = 0.7
            };
            ThemeBrushes.Bind(afterStarterSeparator, Border.BackgroundProperty, "BorderColorBrush");
            panel.Children.Add(afterStarterSeparator);

            panel.Children.Add(sessionCard);

            // Линия между текущей сессией и переходом по ссылке видна вместе
            // с самой карточкой сессии (MainWindow.xaml:2191).
            var beforeByLinkSeparator = new Border { Height = 1, Margin = new Thickness(0, 6, 0, 10) };
            ThemeBrushes.Bind(beforeByLinkSeparator, Border.BackgroundProperty, "BorderColorBrush");
            beforeByLinkSeparator.Bind(Control.IsVisibleProperty, new Binding("ShowSessionLaunchPanel"));
            panel.Children.Add(beforeByLinkSeparator);

            panel.Children.Add(byLinkBlock);

            // Линия между переходом по ссылке и выходом, как в разметке.
            var exitSeparator = new Border { Height = 1, Margin = new Thickness(0, 10) };
            ThemeBrushes.Bind(exitSeparator, Border.BackgroundProperty, "BorderColorBrush");
            panel.Children.Add(exitSeparator);

            // Выход — компактная кнопка внизу, без лишней «карточки».
            // Аудит UI, P1-3 (1.0.1.90): «Выход» нейтральный — красный в продукте
            // означает удаление/ошибку, поэтому цвет берётся из темы, без #DC2626.
            var exitBtn = CompactActionButton("IconExitToApp", LocalizationManager.T("Main.Exit"), "ExitCommand",
                LocalizationManager.T("Main.ExitTooltip"), colorHex: null, trailingIconKey: "IconClose",
                iconSize: UiMetrics.Scaled(16), widePadding: new Thickness(14, 0), narrowPadding: new Thickness(6, 0));
            // Нижний отступ обязателен: без него последний элемент не попадает
            // в прокручиваемую высоту целиком и снизу остаётся видна только рамка.
            exitBtn.Margin = new Thickness(0, UiMetrics.ActionGridGap, 0, UiMetrics.ActionGridGap);
            panel.Children.Add(exitBtn);

            return panel;
        }

        /// <summary>
        /// Переключатель «Уведомлять о длительных операциях» (issue #131): колокольчик
        /// в подвале главного окна рядом с кнопкой «Текущая сессия». Уведомления
        /// включены — акцентный колокольчик, выключены — перечёркнутый колокольчик
        /// цвета текста подвала. Клик переключает и сохраняет настройку; подсказка
        /// отражает состояние.
        /// </summary>
        private static Control BuildLongOperationAlarmToggle()
        {
            // Две копии одной геометрии: цвет зависит от состояния, а кисть каждой
            // копии остаётся привязкой к ресурсу темы и меняется вместе со схемой.
            var bellOn = IconHelper.MakeIcon("Pack.BellOutline", UiMetrics.Scaled(UiMetrics.IconToolbar), "AccentBrush");
            var bellOff = IconHelper.MakeIcon("Pack.BellOutline", UiMetrics.Scaled(UiMetrics.IconToolbar), "SidebarTextBrush");
            var cross = new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(2, 16),
                EndPoint = new Point(16, 2),
                StrokeThickness = 1.6,
                StrokeLineCap = PenLineCap.Round
            };
            // Аудит UI P0-5: цвет перечёркивания — ErrorBrush темы, не жёсткий #DC2626.
            ThemeBrushes.Bind(cross, Avalonia.Controls.Shapes.Shape.StrokeProperty, "ErrorBrush");

            var content = new Grid
            {
                Width = 18,
                Height = 18,
                Children = { bellOn, bellOff, cross }
            };

            var toggle = new ToggleButton
            {
                Content = content,
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand)
            };

            // В подвале не нужна «залитая» кнопка темы Fluent при включении: как у
            // соседних значковых кнопок, только подсветка при наведении.
            Border? surface = null;
            IBrush hoverBrush = Brushes.Transparent;
            var hovered = false;

            void ApplySurface()
                => surface?.SetValue(Border.BackgroundProperty, hovered ? hoverBrush : (IBrush)Brushes.Transparent);

            toggle.Theme = new ControlTheme(typeof(ToggleButton))
            {
                Setters =
                {
                    new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<ToggleButton>((_, _) =>
                    {
                        surface = new Border
                        {
                            Background = Brushes.Transparent,
                            BorderThickness = new Thickness(0),
                            CornerRadius = new CornerRadius(UiMetrics.RadiusLg),
                            Padding = new Thickness(4)
                        };
                        var presenter = new ContentPresenter
                        {
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        presenter[!ContentPresenter.ContentProperty] = new TemplateBinding(ContentControl.ContentProperty);
                        surface.Child = presenter;
                        return surface;
                    }))
                }
            };

            ThemeBrushes.Observe(toggle, "SidebarHoverBrush", brush =>
            {
                hoverBrush = brush;
                ApplySurface();
            });
            toggle.PointerEntered += (_, _) => { hovered = true; ApplySurface(); };
            toggle.PointerExited += (_, _) => { hovered = false; ApplySurface(); };

            toggle.Bind(ToggleButton.IsCheckedProperty,
                new Binding("LongOperationNotificationsEnabled") { Mode = BindingMode.TwoWay });
            // Подсказка — вычисляемое свойство VM (issue #131): конвертер по
            // IsChecked/настройке не пересчитывался при смене языка и расходился
            // с поведением WPF-версии.
            toggle.Bind(ToolTip.TipProperty, new Binding("LongOperationAlarmTooltip"));

            var isOn = new Avalonia.Data.Converters.FuncValueConverter<bool?, bool>(value => value == true);
            var isOff = new Avalonia.Data.Converters.FuncValueConverter<bool?, bool>(value => value != true);
            bellOn.Bind(Visual.IsVisibleProperty, new Binding("IsChecked") { Source = toggle, Converter = isOn });
            bellOff.Bind(Visual.IsVisibleProperty, new Binding("IsChecked") { Source = toggle, Converter = isOff });
            cross.Bind(Visual.IsVisibleProperty, new Binding("IsChecked") { Source = toggle, Converter = isOff });
            return toggle;
        }

        /// <summary>
        /// Группа «Мои программы» (issue #91): под кнопками запуска конфигуратора —
        /// заголовок с шестерёнкой (открывает редактор группы) и две формы отображения,
        /// переключаемые настройкой: «Списком» — полноширинные кнопки «иконка + подпись»
        /// (как родной стартер 1С), «Иконками» — квадратные кнопки в строку с переносом.
        /// Issue #158: группа видна всегда — даже когда программ нет; в этом случае
        /// показывается подсказка «Добавьте программу» и кнопка настройки.
        /// </summary>
        private Control BuildCustomProgramsBlock()
        {
            var root = new StackPanel { Spacing = 0 };

            // Заголовок группы + быстрый переход в настройки (шестерёнка).
            var header = new Grid { Margin = new Thickness(0, 4, 0, 2) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var label = new TextBlock
            {
                Text = LocalizationManager.T("Launch.CustomPrograms.Header"),
                FontSize = UiMetrics.ScaledFont(11),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            ThemeBrushes.Bind(label, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            header.Children.Add(label);

            var gear = new Button
            {
                // Issue #158: в наборах иконок нет ключа IconCog, резолвер откатывался
                // на «папку». Шестерёнка настроек — существующий ключ IconSettings.
                Content = IconHelper.MakeIcon("IconSettings", UiMetrics.IconControl, "TextSecondaryBrush"),
                Width = 24,
                MinWidth = 24,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            gear.Bind(Button.CommandProperty, new Binding("ShowCustomProgramsSettingsCommand"));
            ToolTip.SetTip(gear, LocalizationManager.T("Launch.CustomPrograms.SettingsTooltip"));
            Grid.SetColumn(gear, 1);
            header.Children.Add(gear);
            root.Children.Add(header);

            // Режим «Списком»: полноширинные кнопки «иконка + подпись».
            var listView = new ItemsControl();
            listView.Bind(ItemsControl.ItemsSourceProperty, new Binding("CustomPrograms"));
            // Issue #158: список виден только при наличии программ (пустая группа
            // показывает подсказку и кнопку настройки вместо пустого ItemsControl).
            listView.Bind(Control.IsVisibleProperty, new Binding("CustomProgramsListView"));
            listView.ItemTemplate = new FuncDataTemplate<CustomProgram>(
                (program, _) => CreateCustomProgramListButton(program));
            root.Children.Add(listView);

            // Режим «Иконками»: квадратные кнопки в строку с переносом, подсказка — имя.
            var iconsView = new ItemsControl
            {
                Margin = new Thickness(0, 0, 0, 4),
                ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel())
            };
            iconsView.Bind(ItemsControl.ItemsSourceProperty, new Binding("CustomPrograms"));
            iconsView.Bind(Control.IsVisibleProperty, new Binding("CustomProgramsIconsView"));
            iconsView.ItemTemplate = new FuncDataTemplate<CustomProgram>(
                (program, _) => CreateCustomProgramIconButton(program));
            root.Children.Add(iconsView);

            // Issue #158: пустая группа — подсказка «Добавьте программу» и кнопка
            // настройки, чтобы группа была полезной и без установленной 1С/стартера.
            var empty = new StackPanel
            {
                Spacing = 4,
                Margin = new Thickness(0, 2, 0, 6)
            };
            empty.Bind(Control.IsVisibleProperty, new Binding("ShowCustomProgramsEmptyHint"));

            var emptyHint = new TextBlock
            {
                Text = LocalizationManager.T("Launch.CustomPrograms.EmptyHint"),
                FontSize = UiMetrics.ScaledFont(12),
                TextWrapping = TextWrapping.Wrap
            };
            ThemeBrushes.Bind(emptyHint, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            empty.Children.Add(emptyHint);

            var emptySettings = new Button
            {
                Content = LocalizationManager.T("Launch.CustomPrograms.SettingsButton"),
                Padding = new Thickness(10, 5),
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            emptySettings.Styled(ControlThemes.ModernButton);
            emptySettings.Bind(Button.CommandProperty, new Binding("ShowCustomProgramsSettingsCommand"));
            ToolTip.SetTip(emptySettings, LocalizationManager.T("Launch.CustomPrograms.SettingsTooltip"));
            empty.Children.Add(emptySettings);
            root.Children.Add(empty);

            return root;
        }

        /// <summary>Кнопка программы в режиме «Списком»: иконка + имя, клик — запуск.</summary>
        private Control CreateCustomProgramListButton(CustomProgram program)
        {
            var content = new Grid
            {
                ColumnSpacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.Children.Add(CreateCustomProgramIcon(program, UiMetrics.ActionIconSize));

            var name = new TextBlock
            {
                Text = program.Name,
                FontSize = UiMetrics.ActionFontSize,
                FontWeight = FontWeight.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            ThemeBrushes.Bind(name, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
            Grid.SetColumn(name, 1);
            content.Children.Add(name);

            var button = new PanelButton(
                "CardBackgroundBrush",
                "ItemHoverBrush",
                "ItemHoverBrush",
                "BorderColorBrush",
                new CornerRadius(UiMetrics.RadiusMd))
            {
                Content = content,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                // Карточка «1С:Стартер»/«Мои программы» выровнена с кнопками панели
                // и остаётся нейтральной: фон карточки + контур (аудит UI, P1-3).
                Height = UiMetrics.ActionPanelButtonHeight,
                MinHeight = UiMetrics.ActionPanelButtonHeight,
                Padding = new Thickness(UiMetrics.ActionButtonPadH, UiMetrics.ActionButtonPadV),
                Margin = new Thickness(0, 0, 0, UiMetrics.ActionGridGap)
            };
            BindActionPadding(button, new Thickness(8, 6), new Thickness(6, 8));
            ToolTip.SetTip(button, program.FilePath);
            BindCustomProgramLaunch(button, program);
            return button;
        }

        /// <summary>Кнопка программы в режиме «Иконками»: квадрат с иконкой и подсказкой-именем.</summary>
        private Control CreateCustomProgramIconButton(CustomProgram program)
        {
            var button = new PanelButton(
                "CardBackgroundBrush",
                "ItemHoverBrush",
                "ItemHoverBrush",
                "BorderColorBrush",
                new CornerRadius(UiMetrics.RadiusMd))
            {
                Content = CreateCustomProgramIcon(program, UiMetrics.Scaled(24)),
                Width = UiMetrics.Scaled(40),
                Height = UiMetrics.Scaled(40),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 4, 4),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            ToolTip.SetTip(button, program.Name);
            BindCustomProgramLaunch(button, program);
            return button;
        }

        /// <summary>
        /// Иконка программы (issue #91): при включённой галочке «Иконка из файла» —
        /// картинка из файла, иначе основная иконка исполняемого файла (на Linux
        /// не извлекается — стандартная иконка группы). Картинки кэшируются, поэтому
        /// файл не читается на каждую перерисовку панели.
        /// </summary>
        private static Control CreateCustomProgramIcon(CustomProgram program, double size)
        {
            var source = Workspace1C.Converters.CustomProgramIconSource.Load(program);
            if (source is not null)
            {
                return new Image
                {
                    Source = source,
                    Width = size,
                    Height = size,
                    Stretch = Stretch.Uniform
                };
            }
            // Нет иконки (галочка снята и извлечь не удалось, файл нечитаем) —
            // стандартная иконка группы; панель не падает. Жёлтый WarningBrush
            // оставлен только семантическим предупреждениям (аудит UI, P1-3).
            return IconHelper.MakeIcon("IconApplication", size, "TextSecondaryBrush");
        }

        /// <summary>Привязывает кнопку программы к команде запуска (issue #91).</summary>
        private void BindCustomProgramLaunch(Button button, CustomProgram program)
        {
            if (_vm is null)
                return;
            button.Command = _vm.LaunchCustomProgramCommand;
            button.CommandParameter = program;
        }

        /// <summary>
        /// Двухколоночная сетка компактных кнопок действий правой панели.
        /// Равномерно заполняет ширину и заметно экономит вертикальное место
        /// по сравнению со стеком полноширинных secondary-кнопок.
        /// </summary>
        private static Control BuildActionList(params Control[] buttons)
        {
            // Кнопки идут в один столбец, как в версии для Windows. Двухколоночная
            // раскладка экономила высоту, но подписи в неё не помещались ни при
            // какой ширине панели: при её пределе 340 на ячейку остаётся около 160
            // пикселей, а «Ярлык на рабочем столе» требует почти 190, и подпись
            // обрывалась на середине слова.
            var stack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Spacing = UiMetrics.ActionGridGap,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            foreach (var btn in buttons)
                stack.Children.Add(btn);

            return stack;
        }

        /// <summary>
        /// Компактная кнопка действия правой панели: иконка + текст, низкая высота,
        /// растягивается на всю ширину панели.
        /// </summary>
        /// <param name="colorHex">
        /// Явный цвет значка и подписи. У автора так покрашен «Выход»: #DC2626
        /// одинаково в обеих темах.
        /// </param>
        private static Control CompactActionButton(string iconKey, string text, string commandPath, string tooltip,
            string? colorHex = null, string? trailingIconKey = null, bool colorTextToo = true,
            double? iconSize = null, Thickness? widePadding = null, Thickness? narrowPadding = null)
        {
            // Фон карточки + hover вместо SecondaryButton*: в тёмной теме кисти
            // SecondaryButton* светлые (#FFF3CD), и подложка кнопок «1С:Стартер»,
            // «По ссылке», «Выход» не читалась на тёмном фоне (issue #107). Контракт
            // вторичной кнопки — как у ModalWindowBase.BuildCancelActionButton:
            // фон карточки, контур и текст темы.
            var btn = new PanelButton(
                "CardBackgroundBrush",
                "ItemHoverBrush",
                "ItemHoverBrush",
                "BorderColorBrush",
                new CornerRadius(UiMetrics.RadiusMd))
            {
                // Подпись и значок вторичной кнопки панели действий берут основной цвет
                // темы (TextPrimaryColorBrush), а не ButtonTextBrush: последний чёрный
                // в обеих темах и на тёмной подложке карточки не читается (issue #26).
                Content = CompactIconAndText(iconKey, text, "TextPrimaryColorBrush", colorHex: colorHex, trailingIconKey: trailingIconKey, colorTextToo: colorTextToo, iconSize: iconSize),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = UiMetrics.ActionPanelButtonHeight,
                MinHeight = UiMetrics.ActionPanelButtonHeight,
                Padding = new Thickness(UiMetrics.ActionButtonPadH, UiMetrics.ActionButtonPadV),
                Margin = new Thickness(0)
            };
            BindActionPadding(btn, widePadding, narrowPadding);
            ToolTip.SetTip(btn, tooltip);
            btn.Bind(Button.CommandProperty, new Binding(commandPath));
            return btn;
        }

        /// <summary>
        /// Отступ кнопки действия меняется вместе с шириной правой панели, как
        /// в разметке: у перехода по ссылке и выхода 14 на 11 в полной панели
        /// и 6 на 8 в узкой (MainWindow.xaml:2205 и 2264).
        /// </summary>
        private static void BindActionPadding(Control button, Thickness? wide, Thickness? narrow)
        {
            if (wide is not { } w || narrow is not { } n)
                return;
            button.Bind(TemplatedControl.PaddingProperty, new Binding("ShowRightPanelDetails")
            {
                Converter = new Avalonia.Data.Converters.FuncValueConverter<bool, Thickness>(v => v ? w : n)
            });
        }

        /// <summary>
        /// Аудит UI, P1-3 (1.0.1.90): кнопки запуска доступны только при выбранной базе.
        /// При отсутствии выбора — disabled и подсказка «Выберите информационную базу»;
        /// подсказка показывается и у недоступной кнопки.
        /// </summary>
        private static void BindActionAvailability(Control control, string enabledTooltip)
        {
            control.Bind(InputElement.IsEnabledProperty, new Binding("IsInfobaseSelected"));
            control.Bind(ToolTip.TipProperty, new Binding("IsInfobaseSelected")
            {
                Converter = new Avalonia.Data.Converters.FuncValueConverter<bool, string>(
                    selected => selected ? enabledTooltip : LocalizationManager.T("Main.SelectInfobaseHint"))
            });
            ToolTip.SetShowOnDisabled(control, true);
        }

        /// <summary>
        /// Вариант кнопки действия с подписью из привязки: нужен там, где текст
        /// меняется по состоянию, как короткая подпись открытия по ссылке.
        /// </summary>
        private static Control CompactActionButtonBound(string iconKey, string textPath, string commandPath, string tooltip,
            string? colorHex = null, string? trailingIconKey = null, bool colorTextToo = true,
            double? iconSize = null, Thickness? widePadding = null, Thickness? narrowPadding = null)
        {
            // Фон карточки + hover вместо SecondaryButton* (issue #107, см.
            // комментарий в CompactActionButton).
            var btn = new PanelButton(
                "CardBackgroundBrush",
                "ItemHoverBrush",
                "ItemHoverBrush",
                "BorderColorBrush",
                new CornerRadius(UiMetrics.RadiusMd))
            {
                Content = CompactIconAndText(iconKey, "", "TextPrimaryColorBrush", textPath, colorHex, trailingIconKey, colorTextToo, iconSize),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = UiMetrics.ActionPanelButtonHeight,
                MinHeight = UiMetrics.ActionPanelButtonHeight,
                Padding = new Thickness(UiMetrics.ActionButtonPadH, UiMetrics.ActionButtonPadV),
                Margin = new Thickness(0)
            };
            BindActionPadding(btn, widePadding, narrowPadding);
            ToolTip.SetTip(btn, tooltip);
            btn.Bind(Button.CommandProperty, new Binding(commandPath));
            return btn;
        }

        private static Control CompactIconAndText(string iconKey, string text, string brushKey, string? textPath = null,
            string? colorHex = null, string? trailingIconKey = null, bool colorTextToo = true, double? iconSize = null)
        {
            // Сеткой, а не горизонтальной панелью: панель меряет подпись
            // бесконечной шириной, поэтому обрезка многоточием не срабатывает
            // и длинный текст вылезает за кнопку вместо того, чтобы сократиться.
            var sp = new Grid
            {
                ColumnSpacing = 6,
                VerticalAlignment = VerticalAlignment.Center,
                // Растягиваем на ширину кнопки, иначе хвостовой значок липнет
                // к подписи, а у автора он прижат к правому краю.
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            sp.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sp.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (trailingIconKey is not null)
                sp.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (colorHex is null)
            {
                sp.Children.Add(IconHelper.MakeIcon(iconKey, iconSize ?? UiMetrics.ActionIconSize, brushKey));
            }
            else
            {
                sp.Children.Add(IconHelper.MakeIcon(iconKey, iconSize ?? UiMetrics.ActionIconSize,
                    SpecBrush(colorHex)));
            }
            var tb = new TextBlock
            {
                Text = text,
                FontSize = UiMetrics.ActionFontSize,
                FontWeight = FontWeight.Medium,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            // У автора цвет значка и подписи совпадает не всегда: у выхода
            // красное и то и другое, у перехода по ссылке значок голубой,
            // а подпись обычная.
            if (colorHex is null || !colorTextToo)
                ThemeBrushes.Bind(tb, TextBlock.ForegroundProperty, brushKey);
            else
                tb.Foreground = SpecBrush(colorHex);
            if (textPath is not null)
                tb.Bind(TextBlock.TextProperty, new Binding(textPath));
            Grid.SetColumn(tb, 1);
            sp.Children.Add(tb);
            if (trailingIconKey is not null)
            {
                // Хвостовой значок справа, как в разметке: стрелка у перехода
                // по ссылке и крестик у выхода.
                // Цвет и прозрачность как в разметке, и прячется вместе
                // с подробностями правой панели, а не висит всегда.
                var trailingHost = IconHelper.MakeIcon(trailingIconKey, 12, out var trailing);
                trailingHost.Opacity = 0.75;
                if (colorTextToo && colorHex is not null)
                    trailing.Fill = SpecBrush(colorHex);
                else
                    ThemeBrushes.Bind(trailing, Avalonia.Controls.Shapes.Path.FillProperty, brushKey);
                trailingHost.Bind(Control.IsVisibleProperty, new Binding("ShowRightPanelDetails"));
                Grid.SetColumn(trailingHost, 2);
                sp.Children.Add(trailingHost);
            }
            return sp;
        }

        /// <summary>
        /// Блок «Текущая сессия»: режим клиента и разрядность только для
        /// следующего запуска, сохранённые настройки базы он не меняет.
        /// Видимостью управляет настройка, как и в WPF-версии.
        /// </summary>
        private Control BuildSessionCard()
        {
            var hint = new TextBlock
            {
                Text = LocalizationManager.T("Main.SessionOnceHint"),
                FontSize = UiMetrics.ScaledFont(11),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            ThemeBrushes.Bind(hint, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            ToolTip.SetTip(hint, LocalizationManager.T("Main.CurrentSessionHelp"));
            // Подсказка и подписи групп скрыты в узкой панели, как в разметке
            // (MainWindow.xaml:2137 и 2170): без этого она выходила заметно выше.
            hint.Bind(Control.IsVisibleProperty, new Binding("ShowRightPanelDetails"));

            // Переключатели идут вплотную, как у автора: карточка добавляет свой
            // интервал между каждым дочерним элементом, и от этого строки
            // расходились. Внутри контейнера интервала нет, работают только
            // собственные отступы переключателей.
            var options = new StackPanel { Spacing = 0 };
            // Кружки мельче штатных Fluent, как у автора. Части шаблона
            // адресуются по именам: общий OfType<Ellipse> сделал бы одинаковыми
            // все три окружности и раздул бы внутреннюю точку.
            foreach (var (part, size) in new[] { ("OuterEllipse", 14d), ("CheckOuterEllipse", 14d), ("CheckGlyph", 6d) })
            {
                options.Styles.Add(new Style(x => x.OfType<RadioButton>().Class("compactRadio")
                    .Template().Name(part))
                {
                    Setters =
                    {
                        new Setter(Layoutable.WidthProperty, size),
                        new Setter(Layoutable.HeightProperty, size)
                    }
                });
            }
            // Внутри шаблона Fluent обойма кружков задана фиксированной высотой,
            // и одного MinHeight на самой кнопке мало: строка оставалась 32
            // пикселя против плотных строк версии для Windows.
            options.Styles.Add(new Style(x => x.OfType<RadioButton>().Class("compactRadio")
                .Template().OfType<Grid>())
            {
                Setters = { new Setter(Layoutable.HeightProperty, UiMetrics.Scaled(22)) }
            });

            void AddOption(params Control[] items)
            {
                foreach (var item in items)
                    options.Children.Add(item);
            }

            var clientOptions = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 8)
            };
            clientOptions.Children.Add(
                SessionOption(LocalizationManager.T("Main.SessionClientAutoFull"), "SessionClient", "IsSessionClientAuto"));
            clientOptions.Children.Add(
                SessionOption(LocalizationManager.T("Main.SessionClientOrdinary"), "SessionClient", "IsSessionClientOrdinary"));
            // Тултипа «Полный клиент…» нет (issue #45). Подписи радиокнопок — краткие, без
            // скобок (1.0.0.53); детали режима клиента (формы, ключи запуска) — только в
            // подсказке «?» (Main.CurrentSessionHelp).
            clientOptions.Children.Add(
                SessionOption(LocalizationManager.T("Main.SessionClientThickManaged"), "SessionClient", "IsSessionClientThick"));
            clientOptions.Children.Add(
                SessionOption(LocalizationManager.T("Main.SessionClientThin"), "SessionClient", "IsSessionClientThin"));

            var archOptions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    SessionOption(LocalizationManager.T("Main.SessionClientAuto"), "SessionArch", "IsSessionArchAuto",
                        margin: new Thickness(0, 2, 10, 2)),
                    SessionOption("32", "SessionArch", "IsSessionArch32",
                        margin: new Thickness(0, 2, 10, 2)),
                    SessionOption("64", "SessionArch", "IsSessionArch64")
                }
            };

            AddOption(
                SessionGroupLabel(LocalizationManager.T("Main.ClientMode")),
                clientOptions,
                SessionGroupLabel(LocalizationManager.T("Main.Bitness")),
                archOptions);

            var card = SectionCard(LocalizationManager.T("Main.CurrentSession"), "Main.CurrentSessionHelp",
                SessionPinToggle(),
                hint,
                options);

            card.Bind(Control.IsVisibleProperty, new Binding("ShowSessionLaunchPanel"));
            return card;
        }

        /// <summary>
        /// «Скрепка» блока «Текущая сессия» (issue #156, A2): включена — выбранные
        /// значения не сбрасываются после успешного запуска «Предприятия» (S2);
        /// отжата — после запуска возвращается «Авто» (S1). Состояние только
        /// runtime, в настройки не пишется и при перезапуске всегда отжато (S3).
        /// Оформление повторяет значковые переключатели подвала: прозрачный фон,
        /// подсветка при наведении, акцентная иконка во включённом состоянии —
        /// паритет с WPF-стилем ToolbarToggleButton.
        /// </summary>
        private static Control SessionPinToggle()
        {
            // Две копии одной геометрии, как у колокольчика уведомлений: цвет зависит
            // от состояния, а кисть каждой копии остаётся привязкой к ресурсу темы
            // и меняется вместе со схемой.
            var pinOn = IconHelper.MakeIcon("IconPin", UiMetrics.Scaled(14), "AccentBrush");
            var pinOff = IconHelper.MakeIcon("IconPin", UiMetrics.Scaled(14), "TextSecondaryBrush");

            var content = new Grid
            {
                Width = UiMetrics.Scaled(14),
                Height = UiMetrics.Scaled(14),
                Children = { pinOn, pinOff }
            };

            var toggle = new ToggleButton
            {
                Content = content,
                Width = UiMetrics.Scaled(22),
                Height = UiMetrics.Scaled(22),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Cursor = new Cursor(StandardCursorType.Hand)
            };

            // В заголовке карточки не нужна «залитая» кнопка Fluent при включении:
            // как у соседних значковых кнопок, только подсветка при наведении.
            Border? surface = null;
            IBrush hoverBrush = Brushes.Transparent;
            var hovered = false;

            void ApplySurface()
                => surface?.SetValue(Border.BackgroundProperty, hovered ? hoverBrush : (IBrush)Brushes.Transparent);

            toggle.Theme = new ControlTheme(typeof(ToggleButton))
            {
                Setters =
                {
                    new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<ToggleButton>((_, _) =>
                    {
                        surface = new Border
                        {
                            Background = Brushes.Transparent,
                            BorderThickness = new Thickness(0),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(3)
                        };
                        var presenter = new ContentPresenter
                        {
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        presenter[!ContentPresenter.ContentProperty] = new TemplateBinding(ContentControl.ContentProperty);
                        surface.Child = presenter;
                        return surface;
                    }))
                }
            };

            ThemeBrushes.Observe(toggle, "ItemHoverBrush", brush =>
            {
                hoverBrush = brush;
                ApplySurface();
            });
            toggle.PointerEntered += (_, _) => { hovered = true; ApplySurface(); };
            toggle.PointerExited += (_, _) => { hovered = false; ApplySurface(); };

            // Состояние ведёт ViewModel: кнопка только переключает его командой,
            // поэтому IsChecked односторонний (иначе клик переключил бы дважды).
            toggle.Bind(ToggleButton.IsCheckedProperty,
                new Binding("IsSessionPinned") { Mode = BindingMode.OneWay });
            toggle.Bind(Button.CommandProperty, new Binding("ToggleSessionPinCommand"));
            toggle.Bind(ToolTip.TipProperty, new Binding("SessionPinTooltip"));

            var isOn = new FuncValueConverter<bool?, bool>(value => value == true);
            var isOff = new FuncValueConverter<bool?, bool>(value => value != true);
            pinOn.Bind(Visual.IsVisibleProperty, new Binding("IsChecked") { Source = toggle, Converter = isOn });
            pinOff.Bind(Visual.IsVisibleProperty, new Binding("IsChecked") { Source = toggle, Converter = isOff });
            return toggle;
        }

        /// <summary>Подпись группы переключателей в блоке текущей сессии.</summary>
        private Control SessionGroupLabel(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = UiMetrics.ScaledFont(11),
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 4)
            };
            ThemeBrushes.Bind(block, TextBlock.ForegroundProperty, "TextSecondaryBrush");
            block.Bind(Control.IsVisibleProperty, new Binding("ShowRightPanelDetails"));
            return block;
        }

        /// <summary>Переключатель в блоке текущей сессии: одна из взаимоисключающих опций.</summary>
        private static Control SessionOption(string text, string group, string propertyPath, string? tooltip = null,
            Thickness? margin = null)
        {
            var option = new RadioButton
            {
                Content = text,
                GroupName = group,
                FontSize = UiMetrics.ScaledFont(12),
                // Штатная строка Fluent высотой 32 растягивала список вдвое
                // против версии для Windows: там строки идут вплотную.
                MinHeight = UiMetrics.Scaled(22),
                Padding = new Thickness(6, 0, 0, 0),
                Margin = margin ?? new Thickness(0, 2)
            };
            // Класс нужен не для оформления, а чтобы поднять приоритет сеттеров:
            // Fluent задаёт размеры частей шаблона приоритетом Template, который
            // старше безусловного стиля. Условный селектор становится
            // StyleTrigger и Template перебивает.
            option.Classes.Add("compactRadio");
            option.Bind(RadioButton.IsCheckedProperty, new Binding(propertyPath) { Mode = BindingMode.TwoWay });
            if (tooltip is not null)
                ToolTip.SetTip(option, tooltip);
            return option;
        }

        /// <summary>Ключ значка в геометрию из Icons.axaml для привязок заголовка.</summary>
        private static readonly Avalonia.Data.Converters.FuncMultiValueConverter<object?, Geometry?> IconKeyConverter =
            new(values =>
            {
                // values: ключ значка и активный набор иконок (последний — только триггер).
                string? key = null;
                foreach (var v in values)
                {
                    key = v as string;
                    break;
                }
                return string.IsNullOrEmpty(key) ? null : IconHelper.Geometry(key);
            });

        /// <summary>
        /// Рамка бейджа правой панели. Фон можно задать явно (как в разметке WPF)
        /// либо оставить <c>null</c> и привязать theme-кисть снаружи (аудит UI P2b).
        /// </summary>
        private static Border Badge(string? backHex) =>
            new()
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 3),
                Margin = new Thickness(0, 0, 6, 4),
                Background = backHex is null
                    ? Brushes.Transparent
                    : new SolidColorBrush(Color.Parse(backHex))
            };

        /// <summary>Содержимое бейджа: значок и подпись из привязки.</summary>
        private static Control BadgeContent(string iconKey, string iconHex, string? textHex = null,
            IBinding? textBinding = null, string? themeBrushKey = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            row.Children.Add(IconHelper.MakeIcon(iconKey, 12, SpecBrush(iconHex)));
            var text = new TextBlock
            {
                FontSize = 11,
                // У автора подпись бейджа закрепления обычного начертания.
                FontWeight = themeBrushKey is null ? FontWeight.Normal : FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (themeBrushKey is not null || string.IsNullOrWhiteSpace(textHex))
            {
                // Без явного цвета подпись бейджа обязана следовать теме: раньше при
                // отсутствии textHex подставлялся фиксированный чёрный (#000000), который
                // в тёмной теме давал «тёмный текст на тёмном фоне» (issue #61).
                ThemeBrushes.Bind(text, TextBlock.ForegroundProperty, themeBrushKey ?? "TextPrimaryBrush");
            }
            else
                text.Foreground = SpecBrush(textHex);
            if (textBinding is not null)
                text.Bind(TextBlock.TextProperty, textBinding);
            row.Children.Add(text);
            return row;
        }

        private static Control SectionLabel(string text, bool smallCaps = true)
        {
            // У автора подпись набрана малыми капителями (Typography.Capitals).
            // В Avalonia 11.3 такого свойства у TextBlock нет, поэтому приближаем:
            // прописные буквы кеглем помельче дают тот же рисунок строки.
            var block = new TextBlock
            {
                Text = smallCaps ? text.ToUpperInvariant() : text,
                FontSize = UiMetrics.ScaledFont(smallCaps ? 10.5 : 12),
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, UiMetrics.ActionGridGap, 0, smallCaps ? 8 : 4)
            };
            ThemeBrushes.Bind(block, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            return block;
        }

        /// <summary>Рамка секции без собственного заголовка: подпись живёт снаружи.</summary>
        private static Control PlainCard(params Control[] children)
        {
            // Числа из разметки (MainWindow.xaml:1756): скругление 12,
            // отступ 12 на 10, нижнее поле 14.
            var card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10),
                Margin = new Thickness(0, 0, 0, 14),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            // У автора панель светлее карточки, а не наоборот: панель
            // CardBackgroundBrush, карточка ContentBackgroundBrush.
            ThemeBrushes.Bind(card, Border.BackgroundProperty, "ContentBackgroundColorBrush");
            ThemeBrushes.Bind(card, Border.BorderBrushProperty, "BorderColorBrush");
            UiMetrics.AddBrushTransition(card);
            var content = new StackPanel { Spacing = UiMetrics.Gap };
            foreach (var child in children)
                content.Children.Add(child);
            card.Child = content;
            return card;
        }

        /// <summary>
        /// Карточка-секция с заголовком и значком внутри рамки. Осталась только
        /// у карточки текущей сессии: у остальных секций подпись вынесена наружу.
        /// <paramref name="headerTrailing"/> — необязательный контрол в правом углу
        /// заголовка (скрепка «Текущей сессии», issue #156, A2).
        /// </summary>
        private Control SectionCard(string title, string helpKey, Control? headerTrailing, params Control[] children)
        {
            // Числа из разметки (MainWindow.xaml:2101-2113): скругление 8, фон
            // ItemHover, отступ 10 на 8 и 6 на 6 в узкой панели, поле 8,0,8,10.
            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8),
                Margin = new Thickness(8, 0, 8, 10),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            _sessionCard = card;
            ThemeBrushes.Bind(card, Border.BackgroundProperty, "ItemHoverBrush");
            ThemeBrushes.Bind(card, Border.BorderBrushProperty, "BorderColorBrush");
            UiMetrics.AddBrushTransition(card);

            var content = new StackPanel { Spacing = 0 };

            // Заголовок — сетка «подпись + справка» / «скрепка» (issue #156, A2):
            // trailing-контрол прижимается к правому краю и не растягивает вёрстку.
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            // Значка у заголовка в разметке нет, зато есть кнопка справки
            // рядом с подписью (MainWindow.xaml:2118-2136). Подпись основным
            // цветом, а не вторичным.
            var headerLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6
            };
            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = UiMetrics.ScaledFont(12),
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 6),
                VerticalAlignment = VerticalAlignment.Center
            };
            _sessionTitleBlock = titleBlock;
            ThemeBrushes.Bind(titleBlock, TextBlock.ForegroundProperty, "TextPrimaryColorBrush");
            headerLeft.Children.Add(titleBlock);
            if (!string.IsNullOrEmpty(helpKey))
                headerLeft.Children.Add(new Controls.HelpLink
                {
                    Margin = new Thickness(6, 0, 0, 4),
                    HelpText = LocalizationManager.T(helpKey),
                    // Справка «Текущая сессия» содержит длинные строки с ключами запуска
                    // (/RunModeOrdinaryApplication) — подсказка шире стандартной (issue #45).
                    PopupMaxWidth = helpKey == "Main.CurrentSessionHelp" ? 616 : 460
                });
            Grid.SetColumn(headerLeft, 0);
            header.Children.Add(headerLeft);
            if (headerTrailing is not null)
            {
                headerTrailing.HorizontalAlignment = HorizontalAlignment.Right;
                headerTrailing.VerticalAlignment = VerticalAlignment.Top;
                Grid.SetColumn(headerTrailing, 1);
                header.Children.Add(headerTrailing);
            }
            content.Children.Add(header);

            foreach (var child in children)
                content.Children.Add(child);

            card.Child = content;
            return card;
        }

        /// <summary>Крупная primary-кнопка на акцентном фоне с контрастным текстом/иконкой.</summary>
        private static Control PrimaryActionButton(string iconKey, string text, string commandPath, string tooltip)
        {
            var btn = new PanelButton("AccentBrush", "AccentHoverBrush", "AccentPressedBrush", "AccentBrush")
            {
                Content = ThemedIconAndText(iconKey, text, "TextOnAccentBrush", UiMetrics.ScaledFont(18), centered: true),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, UiMetrics.SectionMarginBottom),
                Padding = new Thickness(UiMetrics.ButtonPadH, UiMetrics.ButtonPadV)
            };
            // В Avalonia подсказка это присоединённое свойство, а не свойство контрола.
            ToolTip.SetTip(btn, tooltip);
            btn.Bind(Button.CommandProperty, new Binding(commandPath));
            return btn;
        }

        /// <summary>
        /// Кнопка запуска со стрелкой и меню дополнительных вариантов, как
        /// в WPF-версии. Пункт «от имени администратора» не переносится:
        /// на Linux нет повышения прав через оболочку, параметр runAsAdmin
        /// в лаунчере не используется, а запуск клиента 1С от root оставил бы
        /// в домашнем каталоге пользователя файлы, которые ему не принадлежат.
        /// </summary>
        private static Control BuildLaunchSplitButton(
            string iconKey,
            string text,
            string commandPath,
            string tooltip,
            bool primary,
            IReadOnlyList<(string Header, string Command, string? IconKey, string? IconColor, string? Gesture)> menuItems,
            bool configuratorButton = false)
        {
            var radius = UiMetrics.RadiusLg;
            var mainCorner = new CornerRadius(radius, 0, 0, radius);

            // Вторичная кнопка запуска у автора прозрачная с рамкой, а не залитая:
            // залит только первичный запуск, а кремовым остаётся штатный стартер.
            var main = primary
                ? new PanelButton("AccentBrush", "AccentHoverBrush", "AccentPressedBrush", "AccentBrush", mainCorner)
                : new PanelButton("", "ItemHoverBrush",
                    "SecondaryButtonPressedBrush", "BorderColorBrush", mainCorner);

            // У вторичной кнопки подпись и значок берут основной цвет текста,
            // как в разметке: ButtonTextBrush чёрный в обеих темах и на прозрачной
            // кнопке тёмной темы не читается.
            var contentBrush = primary ? "TextOnAccentBrush" : "TextPrimaryColorBrush";
            // Числа из разметки (MainWindow.xaml:1904): содержимое прижато влево,
            // отступ 8,8,4,8, минимальная высота 34, значок 16, подпись 12.
            main.Content = ThemedIconAndText(iconKey, text, contentBrush, UiMetrics.Scaled(16), centered: false);
            main.HorizontalContentAlignment = HorizontalAlignment.Left;
            main.HorizontalAlignment = HorizontalAlignment.Stretch;
            // Аудит UI, P1-3 (1.0.1.90): единая высота кнопок панели — 34, как в WPF.
            main.Height = UiMetrics.ActionPanelButtonHeight;
            main.MinHeight = UiMetrics.ActionPanelButtonHeight;
            main.Padding = new Thickness(UiMetrics.Scaled(8), 0, UiMetrics.Scaled(4), 0);
            main.Margin = new Thickness(0);
            main.Bind(Button.CommandProperty, new Binding(commandPath));
            if (configuratorButton)
            {
                // Issue #180: для базы на веб-сервере Конфигуратор недоступен —
                // кнопка неактивна (CanExecute команды), а подсказка объясняет причину.
                main.Bind(InputElement.IsEnabledProperty, new Binding("IsInfobaseSelected"));
                main.Bind(ToolTip.TipProperty, new Binding("ConfiguratorLaunchToolTip"));
                ToolTip.SetShowOnDisabled(main, true);
            }
            else
            {
                ToolTip.SetTip(main, tooltip);
                // Без выбранной базы запуск недоступен: disabled-вид даёт PanelButton,
                // подсказка меняется на «Выберите информационную базу».
                BindActionAvailability(main, tooltip);
            }

            var menu = new ContextMenu().Styled(Themes.ControlThemes.ModernContextMenu);
            foreach (var (header, command, itemIcon, itemColor, gesture) in menuItems)
            {
                if (header.Length == 0)
                {
                    menu.Items.Add(MenuSeparator());
                    continue;
                }

                // Значки пунктов заданы в разметке явным цветом
                // (MainWindow.xaml:1954 и 1962): настройка параметров голубая,
                // запуск с авторизацией фиолетовый.
                var item = new MenuItem { Header = header };
                item.Styled(Themes.ControlThemes.ModernMenuItem);
                if (itemIcon is not null)
                    // Фолбэк значка без явного цвета — тематизированная нейтральная кисть,
                    // как в Hotkeys/ServerMonitor (аудит UI v100114, вместо Brushes.Gray).
                    item.Icon = IconHelper.MakeIcon(itemIcon, UiMetrics.IconToolbar,
                        itemColor is not null
                            ? Themes.ThemeBrushes.FromSpec(itemColor)
                            : Themes.ThemeBrushes.Get("TextSecondaryBrush", "#64748B"));
                // Производный хоткей (issue #48) показывается рядом с пунктом,
                // как в остальных меню программы; пустая строка — не показываем.
                if (!string.IsNullOrWhiteSpace(gesture)
                    && Controls.HotkeyBox.TryParse(gesture, out var parsed) && parsed is not null)
                    item.InputGesture = parsed;
                item.Bind(MenuItem.CommandProperty, new Binding(command));
                menu.Items.Add(item);
            }

            var arrowCorner = new CornerRadius(0, radius, radius, 0);
            var arrow = primary
                ? new PanelButton("AccentBrush", "AccentHoverBrush", "AccentPressedBrush", "AccentBrush", arrowCorner)
                // Стрелка вторичной кнопки прозрачная, как и её основная часть.
                : new PanelButton("", "ItemHoverBrush",
                    "SecondaryButtonPressedBrush", "BorderColorBrush", arrowCorner);
            arrow.Width = UiMetrics.Scaled(28);
            arrow.Height = UiMetrics.ActionPanelButtonHeight;
            arrow.MinHeight = UiMetrics.ActionPanelButtonHeight;
            arrow.Padding = new Thickness(0);
            arrow.Margin = new Thickness(0);
            // Стрелка в разметке это контур ChevronDown 16, а не текстовый знак.
            arrow.Content = IconHelper.MakeIcon("IconChevronDown", UiMetrics.Scaled(16), contentBrush);
            ToolTip.SetTip(arrow, LocalizationManager.T("Main.MoreLaunchOptions"));
            BindActionAvailability(arrow, LocalizationManager.T("Main.MoreLaunchOptions"));
            arrow.ContextMenu = menu;
            arrow.Click += (_, _) => menu.Open(arrow);

            // Между частями в разметке стоит линия шириной 1 с полем 0,8:
            // у первичной кнопки полупрозрачная белая, у вторичной цвет рамки.
            var divider = new Border { Width = 1, Margin = new Thickness(0, 8) };
            if (primary)
                divider.Background = new SolidColorBrush(Color.Parse("#55FFFFFF"));
            else
                ThemeBrushes.Bind(divider, Border.BackgroundProperty, "BorderColorBrush");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            Grid.SetColumn(main, 0);
            Grid.SetColumn(divider, 1);
            Grid.SetColumn(arrow, 2);
            grid.Children.Add(main);
            grid.Children.Add(divider);
            grid.Children.Add(arrow);
            return grid;
        }

        /// <summary>Содержимое кнопки: иконка + подпись, окрашенные кистью ресурса темы.</summary>
        private static Control ThemedIconAndText(string iconKey, string text, string brushKey, double iconSize, bool centered,
            double? fontSize = null)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            if (centered)
                sp.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(IconHelper.MakeIcon(iconKey, iconSize, brushKey));
            var tb = new TextBlock
            {
                Text = text,
                FontSize = fontSize ?? UiMetrics.ActionFontSize + (centered ? 0.5 : 0),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            ThemeBrushes.Bind(tb, TextBlock.ForegroundProperty, brushKey);
            sp.Children.Add(tb);
            return sp;
        }

        private Control DetailRow(string label, Binding binding)
        {
            // Отступ между строками меньше восьми из разметки: у системного шрифта
            // строка выше, чем у Segoe UI, и при восьми карточка выходила заметно
            // разреженнее версии для Windows при том же кегле.
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Высота строки задана явно: без неё шаг строк определяют метрики
            // системного шрифта, и карточка выходила заметно разреженнее, чем
            // в версии для Windows при том же кегле и тех же отступах.
            var labelBlock = new TextBlock
            {
                Text = label,
                FontSize = UiMetrics.ScaledFont(12),
                LineHeight = UiMetrics.ScaledFont(16)
            };
            ThemeBrushes.Bind(labelBlock, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            grid.Children.Add(labelBlock);
            Grid.SetColumn(labelBlock, 0);

            // Значение полужирное, как в разметке WPF: подпись вторичная, значение основное.
            var valueBlock = new TextBlock
            {
                FontSize = UiMetrics.ScaledFont(12),
                LineHeight = UiMetrics.ScaledFont(16),
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            valueBlock.Bind(TextBlock.TextProperty, binding);
            grid.Children.Add(valueBlock);
            Grid.SetColumn(valueBlock, 1);
            return grid;
        }

        /// <summary>
        /// Строка блока «Информация о подключении» (issue #138, 1.0.1.84): подпись и
        /// значение; кликабельные значения копируются в буфер обмена по клику.
        /// </summary>
        private Control BuildConnectionInfoRow(ConnectionInfoFieldInfo row)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var labelBlock = new TextBlock
            {
                Text = row.Label,
                FontSize = UiMetrics.ScaledFont(12),
                LineHeight = UiMetrics.ScaledFont(16)
            };
            ThemeBrushes.Bind(labelBlock, TextBlock.ForegroundProperty, "TextSecondaryColorBrush");
            grid.Children.Add(labelBlock);
            Grid.SetColumn(labelBlock, 0);

            var valueBlock = new TextBlock
            {
                Text = row.Value,
                FontSize = UiMetrics.ScaledFont(12),
                LineHeight = UiMetrics.ScaledFont(16),
                FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap
            };
            // Issue #141/#138 (1.0.1.95): значение — основная кисть темы (как desc ниже).
            // Без явной привязки в тёмной теме оно наследовало чёрный и сливалось с фоном.
            ThemeBrushes.Bind(valueBlock, TextBlock.ForegroundProperty, "TextPrimaryBrush");
            if (row.Copyable)
            {
                valueBlock.Cursor = new Cursor(StandardCursorType.Hand);
                ToolTip.SetTip(valueBlock, LocalizationManager.T("Main.ConnectionInfo.CopyTooltip"));
                valueBlock.PointerPressed += async (_, _) =>
                {
                    await CopyConnectionInfoValue(row.Value);
                    var preview = row.Value.Length > 48 ? row.Value[..45] + "…" : row.Value;
                    Services.ToastService.Success(string.Format(LocalizationManager.T("Main.CopiedToast"), preview));
                };

                var copyBtn = new Button
                {
                    Content = IconHelper.MakeIcon("IconCopy", 13, "TextSecondaryBrush"),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(4, 1),
                    Margin = new Thickness(4, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Opacity = 0.72
                };
                ToolTip.SetTip(copyBtn, LocalizationManager.T("Main.CopyValueTooltip"));
                copyBtn.Click += async (_, _) =>
                {
                    await CopyConnectionInfoValue(row.Value);
                    var preview = row.Value.Length > 48 ? row.Value[..45] + "…" : row.Value;
                    Services.ToastService.Success(string.Format(LocalizationManager.T("Main.CopiedToast"), preview));
                };
                grid.Children.Add(copyBtn);
                Grid.SetColumn(copyBtn, 2);
            }
            grid.Children.Add(valueBlock);
            Grid.SetColumn(valueBlock, 1);
            return grid;
        }

        /// <summary>
        /// Копирует значение строки блока «Информация о подключении» в буфер обмена
        /// (issue #138, 1.0.1.84). Если буфер недоступен — молча пропускаем.
        /// </summary>
        private async System.Threading.Tasks.Task CopyConnectionInfoValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            try
            {
                if (this.Clipboard is { } cb)
                    await cb.SetTextAsync(value);
            }
            catch
            {
                // Буфер обмена может быть занят другим процессом — не роняем окно.
            }
        }

        /// <summary>
        /// Подменю «Утилиты» общей панели (issue #262): глобальные команды, не привязанные
        /// к конкретной базе. Раньше они жили в контекстном меню строки базы; теперь собраны
        /// в общее подменю, куда в будущем можно добавлять новые общие команды.
        /// Сюда же перенесена «Консоль администрирования серверов» из контекстного меню
        /// базы (issue #287): она не связана с конкретной базой и стоит сразу после
        /// «Списка типовых конфигураций», между разделителями.
        /// </summary>
        private ContextMenu BuildUtilitiesMenu(string? sectionGroupId = null)
        {
            var menu = new ContextMenu().Styled(Themes.ControlThemes.ModernContextMenu);
            if (_vm is null)
                return menu;
            var vm = _vm;

            // Компоновка меню «Утилиты» (issue #374): сохранённая пользовательская из
            // utilities_menu_layout.json, если файл есть (issue #146 — независимо от
            // флага правки), иначе стандартная (обратная совместимость).
            var store = AppServices.TryGetService<IUtilitiesMenuLayoutStore>();
            // «Новинки программы» (issue #4): группа автоматически добавляется в компоновку
            // (даже если её нет в файле), в неё попадают пункты, отсутствующие в файле.
            // Видимость группы зафиксирована — скрытие в редакторе не влияет на отображение.
            var fullLayout = UtilitiesMenuResolver.ResolveForDisplay(vm.Settings, store);
            if (fullLayout is null)
                return menu;

            // Навигация 1.0.1.99: кнопка раздела открывает только свой раздел.
            // Issue #146: кнопка «Утилиты» без идентификатора раздела открывает группу
            // «Утилиты» (куда миграция перенесла пользовательское меню); если такой группы
            // нет — полную компоновку. Скрытый раздел не открывается (ExtractSection → null).
            if (sectionGroupId is null
                && fullLayout.Root.Any(n => n is not null
                    && string.Equals(n.Kind, "group", StringComparison.Ordinal)
                    && string.Equals(n.GroupId, UtilitiesMenuCatalog.GroupUtilities, StringComparison.Ordinal)))
            {
                sectionGroupId = UtilitiesMenuCatalog.GroupUtilities;
            }

            UtilitiesMenuLayout? layout = fullLayout;
            if (sectionGroupId is not null
                && !UtilitiesSectionMenuPlanner.IsUtilitiesSection(sectionGroupId))
            {
                // Issue #146: стандартный раздел — по GroupId, пользовательская группа
                // верхнего уровня — по стабильному NodeId.
                layout = UtilitiesMenuLayouts.ExtractSection(fullLayout, sectionGroupId)
                         ?? UtilitiesMenuLayouts.ExtractSectionByNodeId(fullLayout, sectionGroupId);
                if (layout is null)
                    return menu;
                // В «Ещё» и «Утилитах» показываем новинки программы: это служебные группы.
                if (string.Equals(sectionGroupId, UtilitiesMenuCatalog.GroupMore, StringComparison.Ordinal)
                    || string.Equals(sectionGroupId, UtilitiesMenuCatalog.GroupUtilities, StringComparison.Ordinal))
                {
                    var newItems = fullLayout.Root.FirstOrDefault(n =>
                        string.Equals(n.Kind, "group", StringComparison.Ordinal)
                        && string.Equals(n.GroupId, UtilitiesMenuCatalog.GroupNewItems, StringComparison.Ordinal));
                    if (newItems is not null)
                        layout.Root.Add(newItems);
                }
            }

            AppendAvaloniaNodes(menu.Items, layout.Root);

            // issue #146 (1.0.1.103): сноска «* — доступно в версии PRO» убрана
            // (непонятно, к какому пункту относится); у закрытых функций остаётся
            // подсказка о редакции PRO.

            // Меню строится один раз при старте (в отличие от WPF, где оно пересобирается
            // при каждом открытии), поэтому динамическую доступность «Отменить последнюю
            // замену строк подключения» обновляем при открытии меню.
            menu.Opening += (_, _) =>
            {
                if (_undoConnectionReplaceItem is not null)
                    _undoConnectionReplaceItem.IsEnabled = vm.CanUndoConnectionReplace;
            };

            return menu;
        }

        /// <summary>Рекурсивно добавляет узлы компоновки в целевой список пунктов меню (issue #374).</summary>
        /// <param name="isTopLevel">true — узлы корня (группы видны на основной панели);
        /// false — вложенные группы (issue #146: всегда с подписью).</param>
        private void AppendAvaloniaNodes(ItemCollection target, List<UtilitiesMenuNode> nodes, bool isTopLevel = true)
        {
            if (nodes is null || target is null)
                return;
            foreach (var node in nodes)
            {
                if (node is null || !node.Visible)
                    continue;
                if (node.SeparatorBefore && target.Count > 0)
                    target.Add(MenuSeparator());
                if (string.Equals(node.Kind, "separator", StringComparison.Ordinal))
                {
                    // Узел-разделитель (issue #374): отдельный элемент дерева компоновки.
                    if (target.Count > 0)
                        target.Add(MenuSeparator());
                    continue;
                }
                if (string.Equals(node.Kind, "placeholder", StringComparison.Ordinal))
                {
                    // Публичная сборка: 2.x-функция отсутствует. Недоступный пункт
                    // «только в официальной сборке» без External-экшена (issue #119, T5).
                    var placeholder = CreateAvaloniaPlaceholderItem(node);
                    if (placeholder is not null)
                        target.Add(placeholder);
                    continue;
                }
                if (string.Equals(node.Kind, "group", StringComparison.Ordinal))
                {
                    var title = AvaloniaGroupTitle(node);
                    // issue #146: режим «Иконка» / «С надписью» — единый расчёт для WPF
                    // и Avalonia (UtilitiesMenuGroupPresentation). Для вложенных групп
                    // подпись показывается всегда, даже если в layout сохранён Icon.
                    var presentation = UtilitiesMenuGroupPresentation.Build(node, title, isTopLevel);
                    var icon = AvaloniaGroupIcon(node);
                    var sub = new MenuItem();
                    if (presentation.ShowLabel)
                    {
                        sub.Header = title;
                        sub.Icon = icon;
                    }
                    else
                    {
                        // Только иконка с подсказкой: заголовком служит сама иконка.
                        sub.Header = icon;
                    }
                    ToolTip.SetTip(sub, presentation.ToolTip);
                    sub.Styled(Themes.ControlThemes.ModernMenuItem);
                    AppendAvaloniaNodes(sub.Items, node.Children, isTopLevel: false);
                    target.Add(sub);
                }
                else
                {
                    var item = CreateAvaloniaItem(node);
                    if (item is not null)
                        target.Add(item);
                }
            }
        }

        /// <summary>Заголовок группы: пользовательский или локализованный стандартный.</summary>
        private string AvaloniaGroupTitle(UtilitiesMenuNode node)
        {
            if (!string.IsNullOrWhiteSpace(node.CustomTitle))
                return node.CustomTitle!;
            var key = UtilitiesMenuCatalog.GroupTitleKey(node.GroupId ?? string.Empty);
            return string.IsNullOrEmpty(key) ? string.Empty : LocalizationManager.T(key);
        }

        /// <summary>Иконка группы: внешний файл → пользовательская → стандартная каталога.</summary>
        private Control? AvaloniaGroupIcon(UtilitiesMenuNode node)
        {
            if (!string.IsNullOrWhiteSpace(node.ExternalIconPath))
                return CreateAvaloniaExternalIcon(node.ExternalIconPath!);
            // issue #146: иконка группы берётся из сохранённого узла; PackIcon-ключ
            // каталога отображается на парную геометрию Icon* (как в WPF), иначе —
            // стандартная иконка группы или детерминированная «папка». Особый путь
            // для «Новинок программы» убран — все группы рисуются одной геометрией,
            // поэтому дерево, правка группы, поле выбора и меню совпадают.
            var iconKey = UtilitiesMenuCatalog.ResolveGroupIconKeyAvalonia(node.GroupId, node.IconKey);
            var color = !string.IsNullOrWhiteSpace(node.IconColor)
                ? node.IconColor!
                : UtilitiesMenuCatalog.ResolveGroupIconColor(
                    node.GroupId ?? string.Empty, ThemeManager.CurrentScheme,
                    ThemeManager.CurrentTheme == ThemeManager.DarkThemeName);
            if (string.IsNullOrWhiteSpace(color))
                color = "#6B7280";
            return MenuIcon(iconKey, color);
        }

        /// <summary>Создаёт пункт меню по узлу-ссылке на пункт каталога (null — неизвестный пункт).</summary>
        private MenuItem? CreateAvaloniaItem(UtilitiesMenuNode node)
        {
            var catalogItem = UtilitiesMenuCatalog.Find(node.ItemId);
            if (catalogItem is null || (catalogItem.WindowsOnly && !OperatingSystem.IsWindows()))
                return null;

            var item = new MenuItem { Header = catalogItem.DisplayText() };
            item.Styled(Themes.ControlThemes.ModernMenuItem);
            // Новые 2.x-пункты без ключа: подсказка «требуется ключ» (Pro.RequiredFormat).
            var toolTip = catalogItem.DisplayToolTip();
            if (!string.IsNullOrWhiteSpace(toolTip))
                ToolTip.SetTip(item, toolTip);
            if (!string.IsNullOrWhiteSpace(node.ExternalIconPath))
            {
                item.Icon = CreateAvaloniaExternalIcon(node.ExternalIconPath!);
            }
            else
            {
                // issue #146: пользовательский PackIcon-ключ отображается на геометрию
                // Icon* (иначе иконка не находилась); неизвестный — иконка каталога.
                var iconKey = string.IsNullOrWhiteSpace(node.IconKey)
                    ? catalogItem.AvaloniaIconKey
                    : UtilitiesMenuCatalog.WpfIconGeometryKey(node.IconKey);
                if (string.IsNullOrWhiteSpace(iconKey))
                    iconKey = catalogItem.AvaloniaIconKey;
                var color = !string.IsNullOrWhiteSpace(node.IconColor)
                    ? node.IconColor!
                    : UtilitiesMenuCatalog.ResolveItemIconColor(
                        catalogItem, ThemeManager.CurrentScheme,
                        ThemeManager.CurrentTheme == ThemeManager.DarkThemeName);
                if (!string.IsNullOrWhiteSpace(iconKey) && !string.IsNullOrWhiteSpace(color))
                    item.Icon = MenuIcon(iconKey, color);
            }
            var gesture = AvaloniaHotkey(catalogItem.HotkeyKey);
            if (Controls.HotkeyBox.TryParse(gesture, out var parsed) && parsed is not null)
                item.InputGesture = parsed;
            ApplyAvaloniaCommand(item, catalogItem);

            // issue #135: внешняя консоль администрирования серверов — оснастка MMC,
            // её в Linux нет. Пункт остаётся видимым, но недоступен и подсказывает причину
            // (раньше нажатие «молча ничего не делало»).
            if (catalogItem.CommandKind is UtilitiesMenuCommandKind.OpenServerConsole
                or UtilitiesMenuCommandKind.RegisterServerConsoleComponents)
            {
                item.IsEnabled = false;
                ToolTip.SetTip(item, LocalizationManager.T("Admin.ServerConsoleWindowsOnlyHint"));
            }

            return item;
        }

        /// <summary>
        /// Пункт-заглушка публичной сборки: новая 2.x-функция отсутствует физически.
        /// Пункт недоступен, показывает «только в официальной сборке» и НЕ вызывает
        /// несуществующий External-экшен (issue #119, T5).
        /// </summary>
        private MenuItem? CreateAvaloniaPlaceholderItem(UtilitiesMenuNode node)
        {
            if (!Enum.TryParse<Services.Licensing.ProFeature>(node.ItemId, out var feature))
                return null;
            var title = LocalizationManager.T(Services.Licensing.ProFeatures.TitleKey(feature));
            var item = new MenuItem
            {
                Header = title + " — " + LocalizationManager.T("Pro.FeatureStatus.OfficialBuildOnly"),
                IsEnabled = false
            };
            // Ключ здесь не поможет: кода функции в публичной сборке нет.
            ToolTip.SetTip(item, string.Format(LocalizationManager.T("Pro.OfficialBuildOnlyFormat"), title));
            item.Styled(Themes.ControlThemes.ModernMenuItem);
            return item;
        }

        /// <summary>Изображение из внешнего файла (иконка «извне», назначается в редакторе структуры).</summary>
        private Control? CreateAvaloniaExternalIcon(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            try
            {
                return new Image
                {
                    Source = new Avalonia.Media.Imaging.Bitmap(path),
                    Width = 16,
                    Height = 16
                };
            }
            catch
            {
                // Нечитаемый/отсутствующий файл иконки не должен ронять построение меню.
                return null;
            }
        }

        /// <summary>Хоткей пункта по имени свойства MainViewModel (из каталога); null — нет хоткея.</summary>
        private string? AvaloniaHotkey(string? hotkeyKey)
        {
            if (string.IsNullOrWhiteSpace(hotkeyKey))
                return null;
            switch (hotkeyKey)
            {
                case "HotkeyCommandPalette": return _vm?.HotkeyCommandPalette;
                case "HotkeyActualReleases": return _vm?.HotkeyActualReleases;
                case "HotkeyCollectDiagnostics": return _vm?.HotkeyCollectDiagnostics;
                case "HotkeyPlatformUpdate": return _vm?.HotkeyPlatformUpdate;
                case "HotkeyServerConsole": return _vm?.HotkeyServerConsole;
                case "HotkeyServices": return _vm?.HotkeyServices;
                case "HotkeyLockApp": return _vm?.HotkeyLockApp;
                case "HotkeyRunBackup": return _vm?.HotkeyRunBackup;
                default: return null;
            }
        }

        /// <summary>Привязывает команду/действие к пункту меню по виду команды каталога.</summary>
        private void ApplyAvaloniaCommand(MenuItem item, UtilitiesMenuItem catalogItem)
        {
            switch (catalogItem.CommandKind)
            {
                case UtilitiesMenuCommandKind.CommandPalette:
                    item.Command = _vm!.CommandPaletteCommand; break;
                case UtilitiesMenuCommandKind.ShowActualReleases:
                    item.Command = _vm!.ShowActualReleasesCommand; break;
                case UtilitiesMenuCommandKind.ShowPlatformUpdate:
                    item.Command = _vm!.ShowPlatformUpdateCommand; break;
                case UtilitiesMenuCommandKind.ShowPlatformDownload:
                    item.Command = _vm!.ShowPlatformDownloadCommand; break;
                case UtilitiesMenuCommandKind.ServerMonitor:
                    item.Command = _vm!.ServerMonitorCommand; break;
                case UtilitiesMenuCommandKind.Services:
                    item.Command = _vm!.ShowServicesCommand; break;
                case UtilitiesMenuCommandKind.OpenServerConsole:
                    item.Command = _vm!.OpenServerConsoleCommand; break;
                // Регистрация компонентов консоли (issue #135, Windows-only).
                case UtilitiesMenuCommandKind.RegisterServerConsoleComponents:
                    item.Command = _vm!.RegisterServerConsoleComponentsCommand; break;
                case UtilitiesMenuCommandKind.LockApp:
                    item.Command = _vm!.LockAppCommand; break;
                case UtilitiesMenuCommandKind.UnlockPrivateBases:
                    item.Command = _vm!.UnlockPrivateBasesCommand; break;
                case UtilitiesMenuCommandKind.ChangeAppLock:
                    item.Command = _vm!.ChangeAppLockCommand; break;
                case UtilitiesMenuCommandKind.RunBackupScenario:
                    item.Command = _vm!.RunBackupScenarioCommand; break;
                case UtilitiesMenuCommandKind.MaintenanceCenter:
                    item.Command = _vm!.MaintenanceCenterCommand; break;
                case UtilitiesMenuCommandKind.OpenConfigTypesEdit:
                    item.Click += (_, _) => _vm!.OpenConfigTypesEdit(); break;
                case UtilitiesMenuCommandKind.OpenItsAccounts:
                    item.Click += (_, _) => _vm!.OpenItsAccounts(); break;
                case UtilitiesMenuCommandKind.OpenNotificationChannels:
                    item.Click += (_, _) => _vm!.OpenNotificationChannels(); break;
                case UtilitiesMenuCommandKind.OpenScheduledTasks:
                    item.Click += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        var win = new ScheduledTasksWindow();
                        win.ShowSync(this);
                    }); break;
                case UtilitiesMenuCommandKind.ShowBackupScenarios:
                    item.Command = _vm!.ShowBackupScenariosCommand; break;
                case UtilitiesMenuCommandKind.ShowScriptsSettings:
                    item.Command = _vm!.ShowScriptsSettingsCommand; break;
                case UtilitiesMenuCommandKind.UsageStatistics:
                    item.Command = _vm!.UsageStatisticsCommand; break;
                case UtilitiesMenuCommandKind.ConfigDiff:
                    item.Command = _vm!.ConfigDiffCommand; break;
                case UtilitiesMenuCommandKind.MetadataExplorer:
                    item.Command = _vm!.MetadataExplorerCommand; break;
                case UtilitiesMenuCommandKind.EventLog:
                    item.Command = _vm!.EventLogCommand; break;
                case UtilitiesMenuCommandKind.SharedLists:
                    item.Command = _vm!.SharedListsCommand; break;
                case UtilitiesMenuCommandKind.TelegramBot:
                    item.Command = _vm!.TelegramBotCommand; break;
                case UtilitiesMenuCommandKind.DbmsBackup:
                    item.Command = _vm!.DbmsBackupCommand; break;
                case UtilitiesMenuCommandKind.ServerAlerts:
                    item.Command = _vm!.ServerAlertsCommand; break;
                case UtilitiesMenuCommandKind.TechLog:
                    item.Command = _vm!.TechLogCommand; break;
                case UtilitiesMenuCommandKind.GitVersioning:
                    item.Command = _vm!.GitVersioningCommand; break;
                case UtilitiesMenuCommandKind.ConfigExtensions:
                    item.Command = _vm!.ExtensionsCommand; break;
                case UtilitiesMenuCommandKind.InfobaseUsers:
                    item.Command = _vm!.InfobaseUsersCommand; break;
                case UtilitiesMenuCommandKind.InfobaseScheduledJobs:
                    item.Command = _vm!.ScheduledJobsCommand; break;
                case UtilitiesMenuCommandKind.InfobaseAccessAudit:
                    item.Command = _vm!.InfobaseAccessAuditCommand; break;
                case UtilitiesMenuCommandKind.ServerCheck:
                    item.Command = _vm!.ServerCheckCommand; break;
                case UtilitiesMenuCommandKind.DiskUsage:
                    item.Command = _vm!.DiskUsageCommand; break;
                case UtilitiesMenuCommandKind.TeamProfileExport:
                    item.Command = _vm!.ExportTeamProfileCommand; break;
                case UtilitiesMenuCommandKind.TeamProfileImport:
                    item.Command = _vm!.ImportTeamProfileCommand; break;
                case UtilitiesMenuCommandKind.UserRights:
                    item.Command = _vm!.UserRightsCommand; break;
                case UtilitiesMenuCommandKind.RepositoryBatchUpdate:
                    item.Command = _vm!.RepositoryBatchUpdateCommand; break;
                case UtilitiesMenuCommandKind.RepositoryBrowser:
                    item.Command = _vm!.RepositoryBrowserCommand; break;
                // Массовые операции по списку баз (issue #91).
                case UtilitiesMenuCommandKind.BatchDumpDt:
                    item.Command = _vm!.BatchDumpDtCommand; break;
                case UtilitiesMenuCommandKind.BatchLoadCf:
                    item.Command = _vm!.BatchLoadCfCommand; break;
                case UtilitiesMenuCommandKind.ExportBasesCsv:
                    item.Command = _vm!.ExportBasesCsvCommand; break;
                case UtilitiesMenuCommandKind.ExportBasesHtml:
                    item.Command = _vm!.ExportBasesHtmlCommand; break;
                case UtilitiesMenuCommandKind.ExportBasesJson:
                    item.Command = _vm!.ExportBasesJsonCommand; break;
                case UtilitiesMenuCommandKind.ImportBasesJson:
                    item.Command = _vm!.ImportBasesJsonCommand; break;
                // Экспорт/импорт в произвольный файл *.v8i (issue #29): те же методы, что
                // в настройках (вкладка «Базы» → «Список баз»), с теми же диалогами.
                case UtilitiesMenuCommandKind.ExportBasesV8iFile:
                    item.Click += (_, _) => _vm!.ExportToIbasesFileInteractive(); break;
                case UtilitiesMenuCommandKind.ImportBasesV8iFile:
                    item.Click += (_, _) => _vm!.ImportFromIbasesFileInteractive(); break;
                case UtilitiesMenuCommandKind.ImportClusterInfobases:
                    item.Command = _vm!.ImportClusterInfobasesCommand; break;
                case UtilitiesMenuCommandKind.MigrateClusterInfobases:
                    item.Command = _vm!.MigrateClusterInfobasesCommand; break;
                // Issue #146 (A4): «Инспектор процессов 1С» — снова пункт «Утилит»
                // (по умолчанию на верхнем уровне панели), хоткей Ctrl+Alt+I сохранён.
                case UtilitiesMenuCommandKind.ProcessInspector:
                    item.Command = _vm!.ProcessInspectorCommand; break;
                case UtilitiesMenuCommandKind.KillOneCProcesses:
                    // В Avalonia-версии MainViewModel это методы, а не команды.
                    item.Click += (_, _) => _vm!.KillOneCProcesses(); break;
                case UtilitiesMenuCommandKind.ConnectionReplace:
                    item.Click += (_, _) => OnUtilitiesConnectionReplaceClick(); break;
                case UtilitiesMenuCommandKind.UndoConnectionReplace:
                    item.IsEnabled = _vm!.CanUndoConnectionReplace;
                    // Запоминаем пункт, чтобы обновлять его доступность при открытии меню
                    // и по событию PropertyChanged (MainWindow.Avalonia.cs).
                    _undoConnectionReplaceItem = item;
                    item.Click += (_, _) => OnUtilitiesUndoConnectionReplaceClick(); break;
                case UtilitiesMenuCommandKind.RemoveMissingFileBases:
                    // В Avalonia-версии MainViewModel это методы, а не команды.
                    item.Click += (_, _) => _vm!.RemoveMissingFileBases(); break;
                case UtilitiesMenuCommandKind.ShowLicense:
                    item.Click += (_, _) => new LicenseWindow().ShowDialogSync(this);
                    break;
                case UtilitiesMenuCommandKind.ShowHowToBuy:
                    item.Click += (_, _) => new HowToBuyWindow().ShowDialogSync(this);
                    break;
                case UtilitiesMenuCommandKind.External:
                    // Единый гейт на уровне меню: без ключа — окно «Лицензия», действие
                    // не выполняется; повторного окна из команды модуля нет (issue #119, T5).
                    item.Click += (_, _) => UtilitiesMenuCatalog.ExecuteExternalGated(catalogItem.Id);
                    break;
                case UtilitiesMenuCommandKind.CheckForUpdates:
                    item.Click += async (_, _) =>
                    {
                        try
                        {
                            var updateService = AppServices.GetRequiredService<UpdateService>();
                            await updateService.CheckForUpdatesManualAsync();
                        }
                        catch
                        {
                            // Внутренние ошибки уже показаны в UpdateService; здесь только страхуемся.
                        }
                    }; break;
                case UtilitiesMenuCommandKind.CollectDiagnostics:
                    // «Собрать диагностику» (issue #99): тот же сбор ZIP, что и на вкладке
                    // «О программе» настроек, без открытия окна настроек.
                    item.Click += async (_, _) => await OnCollectDiagnosticsMenuClickAsync(); break;
                // Команды панели, перенесённые в разделы (навигация 1.0.1.99).
                case UtilitiesMenuCommandKind.ClearCache:
                    item.Command = _vm!.ClearCacheCommand; break;
                case UtilitiesMenuCommandKind.SyncIbases:
                    item.Command = _vm!.SynchronizeWithIbasesCommand; break;
                case UtilitiesMenuCommandKind.CheckAvailability:
                    item.Command = _vm!.CheckAvailabilityCommand; break;
                case UtilitiesMenuCommandKind.ToggleTheme:
                    item.Command = _vm!.ToggleThemeCommand; break;
                case UtilitiesMenuCommandKind.SwitchUser:
                    item.Command = _vm!.SwitchUserCommand; break;
                case UtilitiesMenuCommandKind.ToggleCompact:
                    item.Click += (_, _) =>
                    {
                        if (_vm is null)
                            return;
                        var next = !_vm.CompactMode;
                        _vm.CompactMode = next;
                        ApplyCompactMode(next);
                    };
                    break;
            }
        }

        /// <summary>
        /// «Утилиты» → «Информация» → «Собрать диагностику» (issue #99): создаёт архив
        /// диагностики (журналы приложения, трассировка модальных окон, trace.json,
        /// systeminfo.txt), копирует путь в буфер обмена и показывает сообщение.
        /// </summary>
        private async Task OnCollectDiagnosticsMenuClickAsync()
        {
            try
            {
                var result = await Services.DiagnosticsBundleService.CreateBundleAsync();
                if (this.Clipboard is { } cb)
                    await cb.SetTextAsync(result.ZipPath);
                await new MaterialMessageWindowAvalonia(
                        string.Format(LocalizationManager.T("Settings.About.DiagnosticsDone"), result.ZipPath),
                        LocalizationManager.T("Common.Information"), MaterialMessageKind.Info)
                    .ShowDialog(this);
            }
            catch (Exception ex)
            {
                await new MaterialMessageWindowAvalonia(
                        LocalizationManager.T("Settings.About.DiagnosticsFailed") + "\n" + ex.Message,
                        LocalizationManager.T("Common.Error"), MaterialMessageKind.Error)
                    .ShowDialog(this);
            }
        }

        private ContextMenu BuildRowContextMenu()
        {
            var menu = new ContextMenu().Styled(Themes.ControlThemes.ModernContextMenu);
            if (_vm is null)
                return menu;
            _customActionsMenu = null;
            _customActionsSeparator = null;
            _batchMenu = null;

            // Компоновка контекстного меню базы (issue #56): стандартная при выключенной
            // правке структуры (обратная совместимость: меню выглядит как раньше — структура,
            // хоткеи, batch-блок, пользовательские действия) или пользовательская из
            // context_menu_layout.json при включённой (ContextMenuEditingEnabled).
            // «Новинки программы» (issue #4) и Essential-пункты («Пользовательские действия»,
            // «Для выделенных») гарантируются резолвером.
            var store = AppServices.TryGetService<IContextMenuLayoutStore>();
            var layout = ContextMenuResolver.PrepareForMenu(ContextMenuResolver.Resolve(_vm.Settings, store));
            if (layout is null)
                return menu;

            // Issue #105 (запрос 7OH): для выбранной группы показываем только применимые
            // пункты (скрытие, а не блокировка; пустые подменю не показываются).
            // Issue #113: узел «Без группы» — тоже групповой контекст, но «Удалить» скрыт.
            var forGroup = IsRowMenuGroupContext();
            _rowContextMenuBuiltForGroup = forGroup;
            var isNoGroup = forGroup && IsRowMenuNoGroupContext(_vm);
            AppendRowAvaloniaNodes(menu.Items,
                forGroup ? ContextMenuResolver.FilterForGroup(layout.Root, isNoGroup) : layout.Root);

            // Заголовок «Для выделенных (N)…» актуален на момент открытия: клики
            // Ctrl/Shift меняют набор между открытиями меню, а само меню живёт
            // долго (одно на всё дерево), поэтому обновляем его в Opening.
            // В режиме «Пользователь» пакетные операции — системные, как в WPF.
            // Пользовательские действия (0.3.9.198) перестраиваются так же каждый раз.
            menu.Opening += (_, _) =>
            {
                // Issue #105: смена целевого контекста (группа ↔ база) между открытиями
                // меню — содержимое перестраивается с фильтрацией по применимости.
                if (_vm is not null && _rowContextMenuBuiltForGroup != IsRowMenuGroupContext())
                    RebuildRowAvaloniaContextMenu(menu);

                var count = _vm?.BatchOperationTargetCountIncludingGroup ?? 0;
                var restricted = _vm?.IsSystemMenuRestricted ?? false;
                if (_batchMenu is not null)
                {
                    // Счёт целей включает и одну выделенную базу без Ctrl (issue #53):
                    // пакетный блок виден при count >= 1 (в режиме «Пользователь» — системный).
                    // Issue #85 (v1.0.1.32): при выделенной группе цели — базы группы,
                    // заголовок — «Для группы (N)…».
                    var batchTitleKey = _vm is { IsGroupBatchTarget: true }
                        ? "Main.BatchForGroup"
                        : "Main.BatchForSelected";
                    _batchMenu.Header = _vm is null
                        ? _batchMenu.Header
                        : string.Format(LocalizationManager.T(batchTitleKey), count);
                    _batchMenu.IsVisible = !restricted && count >= 1;
                }
                if (_customActionsMenu is not null)
                {
                    // Контекст/действия/цели могли измениться с прошлого открытия
                    // (выделение, приватность, правки окна настроек) — подменю
                    // перестраивается каждый раз, как batch-блок.
                    PopulateCustomActionsMenu();
                }

                // Чистка «висячих» разделителей (issue #105, доработка 7OH): разделитель
                // показывается только между двумя видимыми пунктами — в начале/в конце
                // меню, рядом со скрытыми (batch-блок, пользовательские действия) и
                // подряд идущие скрываются/схлопываются. Выполняется после установки
                // финальной видимости пунктов (batch и пользовательские действия).
                CollapseDanglingSeparators(menu.Items);
            };

            return menu;
        }

        /// <summary>
        /// Скрывает «висячие» и подряд идущие разделители меню (issue #105, доработка 7OH):
        /// разделитель отображается, только если сверху и снизу от него есть видимый пункт
        /// (сквозь любые скрытые); из нескольких показанных подряд остаётся первый.
        /// Корневой уровень меню, не рекурсивно (подменю чистит резолвер при фильтрации).
        /// </summary>
        private static void CollapseDanglingSeparators(ItemCollection items)
        {
            var list = items.Cast<Avalonia.Controls.Control>().ToList();
            var count = list.Count;
            if (count == 0)
                return;

            var visibleItem = new bool[count];
            for (var i = 0; i < count; i++)
                visibleItem[i] = list[i] is Avalonia.Controls.MenuItem m && m.IsVisible;

            var show = new bool[count];
            // Шаг 1: у разделителя есть видимый пункт сверху.
            var seenVisible = false;
            for (var i = 0; i < count; i++)
            {
                if (list[i] is Separator)
                    show[i] = seenVisible;
                else if (visibleItem[i])
                    seenVisible = true;
            }
            // Шаг 2: у разделителя есть видимый пункт снизу.
            seenVisible = false;
            for (var i = count - 1; i >= 0; i--)
            {
                if (list[i] is Separator)
                    show[i] &= seenVisible;
                else if (visibleItem[i])
                    seenVisible = true;
            }
            // Шаг 3: из нескольких показанных подряд (без видимого пункта между) — первый.
            var lastShownIndex = -1;
            for (var i = 0; i < count; i++)
            {
                if (list[i] is not Separator)
                {
                    if (visibleItem[i])
                        lastShownIndex = -1; // между разделителями появился видимый пункт
                    continue;
                }
                if (!show[i])
                    continue;
                if (lastShownIndex >= 0)
                    show[i] = false; // подряд — скрываем второй и далее
                else
                    lastShownIndex = i;
            }
            // Применяем видимость.
            for (var i = 0; i < count; i++)
            {
                if (list[i] is Separator sep)
                    sep.IsVisible = show[i];
            }
        }

        /// <summary>Целевой контекст меню — выбранная группа дерева (без мультивыделения
        /// и без выделенной базы). Узел «Закреплённые» не считается; узел «Без группы»
        /// считается групповым контекстом (issue #113): для него доступны групповые
        /// операции (очистка кэша баз группы, пакетные операции), кроме требующих
        /// реальной группы (удаление).</summary>
        private bool IsRowMenuGroupContext() =>
            _vm is { } vm &&
            vm.SelectedInfobase is null &&
            (vm.SelectedGroupNode?.Group is not null || IsRowMenuNoGroupContext(vm));

        /// <summary>Выбран служебный узел «Без группы» (Group == null, маркер NoGroup).</summary>
        private static bool IsRowMenuNoGroupContext(ViewModels.MainViewModel vm) =>
            vm.SelectedGroupNode is { Group: null } node &&
            string.Equals(node.Marker, GroupNodeViewModel.NoGroupMarker, StringComparison.Ordinal);

        /// <summary>
        /// Перестраивает содержимое контекстного меню дерева по актуальной компоновке
        /// (issue #105): вызывается из Opening при смене целевого контекста (группа ↔ база).
        /// Для группы узлы компоновки фильтруются по применимости
        /// (<see cref="ContextMenuResolver.FilterForGroup"/>).
        /// </summary>
        private void RebuildRowAvaloniaContextMenu(ContextMenu menu)
        {
            if (_vm is null)
                return;
            var store = AppServices.TryGetService<IContextMenuLayoutStore>();
            var layout = ContextMenuResolver.PrepareForMenu(ContextMenuResolver.Resolve(_vm.Settings, store));
            if (layout is null)
                return;
            menu.Items.Clear();
            _customActionsMenu = null;
            _customActionsSeparator = null;
            _batchMenu = null;
            var forGroup = IsRowMenuGroupContext();
            var isNoGroup = forGroup && IsRowMenuNoGroupContext(_vm);
            _rowContextMenuBuiltForGroup = forGroup;
            AppendRowAvaloniaNodes(menu.Items,
                forGroup ? ContextMenuResolver.FilterForGroup(layout.Root, isNoGroup) : layout.Root);
        }

        /// <summary>Рекурсивно добавляет узлы компоновки контекстного меню в целевой
        /// список пунктов меню (issue #56); аналог <see cref="AppendAvaloniaNodes"/>
        /// для меню «Утилиты».</summary>
        private void AppendRowAvaloniaNodes(ItemCollection target, List<ContextMenuNode> nodes)
        {
            if (nodes is null || target is null)
                return;
            Separator? lastSeparator = null;
            foreach (var node in nodes)
            {
                if (node is null || !node.Visible)
                    continue;
                if (node.SeparatorBefore && target.Count > 0)
                {
                    var s = MenuSeparator();
                    target.Add(s);
                    lastSeparator = s;
                }
                if (string.Equals(node.Kind, "separator", StringComparison.Ordinal))
                {
                    // Узел-разделитель (issue #374): отдельный элемент дерева компоновки.
                    if (target.Count > 0)
                    {
                        var s = MenuSeparator();
                        target.Add(s);
                        lastSeparator = s;
                    }
                    continue;
                }
                if (string.Equals(node.Kind, "group", StringComparison.Ordinal))
                {
                    var sub = new MenuItem
                    {
                        Header = RowAvaloniaGroupTitle(node),
                        Icon = RowAvaloniaGroupIcon(node)
                    };
                    sub.Styled(Themes.ControlThemes.ModernMenuItem);
                    AppendRowAvaloniaNodes(sub.Items, node.Children);
                    target.Add(sub);
                }
                else
                {
                    var item = CreateRowAvaloniaItem(node);
                    if (item is null)
                        continue;
                    var catalog = ContextMenuCatalog.Find(node.ItemId);
                    if (catalog?.CommandKind == ContextMenuCommandKind.CustomActions)
                    {
                        _customActionsMenu = item;
                        _customActionsSeparator = lastSeparator;
                        if (_customActionsSeparator is not null)
                            _customActionsSeparator.IsVisible = false;
                    }
                    target.Add(item);
                }
            }
        }

        /// <summary>Заголовок группы контекстного меню: пользовательский или локализованный стандартный.</summary>
        private string RowAvaloniaGroupTitle(ContextMenuNode node)
        {
            if (!string.IsNullOrWhiteSpace(node.CustomTitle))
                return node.CustomTitle!;
            var key = ContextMenuCatalog.GroupTitleKey(node.GroupId ?? string.Empty);
            return string.IsNullOrEmpty(key) ? string.Empty : LocalizationManager.T(key);
        }

        /// <summary>Иконка группы контекстного меню: из компоновки → стандартная каталога.</summary>
        private static Control? RowAvaloniaGroupIcon(ContextMenuNode node)
        {
            var iconKey = !string.IsNullOrWhiteSpace(node.IconKey)
                ? node.IconKey!
                : ContextMenuCatalog.GroupAvaloniaIconKey(node.GroupId ?? string.Empty);
            var color = !string.IsNullOrWhiteSpace(node.IconColor)
                ? node.IconColor!
                : ContextMenuCatalog.GroupIconColor(node.GroupId ?? string.Empty);
            if (string.IsNullOrWhiteSpace(iconKey) || string.IsNullOrWhiteSpace(color))
                return null;
            return MenuIcon(iconKey, color);
        }

        /// <summary>Создаёт пункт контекстного меню по узлу-ссылке на пункт каталога
        /// (null — неизвестный пункт или платформенный фильтр).</summary>
        private MenuItem? CreateRowAvaloniaItem(ContextMenuNode node)
        {
            var catalogItem = ContextMenuCatalog.Find(node.ItemId);
            if (catalogItem is null)
                return null;
            // Платформенные фильтры: «Зарегистрировать COM-коннектор» — только Windows/WPF
            // (в Linux регистрировать нечего); «История запусков» — сервиса запусков
            // на Linux нет (прежнее поведение Avalonia-меню).
            if (catalogItem.CommandKind is ContextMenuCommandKind.RegisterComConnector
                or ContextMenuCommandKind.LaunchHistory)
                return null;

            // DisplayText(): ключ локализации + отметка «ПРО» для пунктов с
            // RequiredFeature без лицензии (как в меню «Утилиты», issue #56).
            var item = new MenuItem { Header = catalogItem.DisplayText() };
            item.Styled(Themes.ControlThemes.ModernMenuItem);

            // Иконки пунктов (пара «ключ Icon* → цвет») воспроизводят прежнее
            // Avalonia-меню v1.0.0.66 (обратная совместимость при выключенной правке).
            var (iconKey, iconColor) = RowAvaloniaItemIcon(catalogItem.CommandKind);
            if (!string.IsNullOrWhiteSpace(iconKey) && !string.IsNullOrWhiteSpace(iconColor))
                item.Icon = MenuIcon(iconKey, iconColor);

            var gesture = AvaloniaRowHotkey(catalogItem.HotkeyKey);
            if (Controls.HotkeyBox.TryParse(gesture, out var parsed) && parsed is not null)
                item.InputGesture = parsed;

            // Динамические узлы стартуют скрытыми (как в прежнем меню): видимость
            // устанавливает Opening (batch-блок, пользовательские действия).
            if (catalogItem.CommandKind is ContextMenuCommandKind.CustomActions
                or ContextMenuCommandKind.BatchOperations)
                item.IsVisible = false;

            ApplyRowAvaloniaCommand(item, catalogItem);
            return item;
        }

        /// <summary>Иконки пунктов контекстного меню (Avalonia): прежние пары «ключ/цвет»
        /// из BuildRowContextMenu v1.0.0.66; null — без иконки (как было в Avalonia-меню).</summary>
        private static (string? Icon, string? Color) RowAvaloniaItemIcon(ContextMenuCommandKind kind) => kind switch
        {
            ContextMenuCommandKind.LaunchEnterprise => ("IconPlay", "@SuccessBrush"),
            ContextMenuCommandKind.LaunchConfigurator => ("IconSettings", "@InfoBrush"),
            ContextMenuCommandKind.RunScript => ("IconScript", "@InfoBrush"),
            ContextMenuCommandKind.CustomActions => ("IconScript", "@InfoBrush"),
            ContextMenuCommandKind.ToFavorites => ("IconStar", "@WarningBrush"),
            ContextMenuCommandKind.Pin => ("IconPin", "@PurpleAccentBrush"),
            ContextMenuCommandKind.AddBase => ("IconAdd", "@SuccessBrush"),
            ContextMenuCommandKind.RefreshConfigInfo => ("IconCloudDownload", "@InfoBrush"),
            ContextMenuCommandKind.CheckUpdate => ("IconCloudDownload", "@InfoBrush"),
            ContextMenuCommandKind.SessionLock => ("IconRights", "@ErrorBrush"),
            ContextMenuCommandKind.NetworkDiagnostics => ("IconNetwork", "@InfoBrush"),
            ContextMenuCommandKind.OpenInfobaseFolder => ("IconFolderOpen", "@InfoBrush"),
            ContextMenuCommandKind.CloneBase => ("IconCopy", "@InfoBrush"),
            ContextMenuCommandKind.TestDeploy => ("IconCloudUpload", "@SuccessBrush"),
            ContextMenuCommandKind.CheckIntegrity => ("IconDatabase", "@SuccessBrush"),
            ContextMenuCommandKind.DumpToDt => ("IconDatabaseExport", "@InfoBrush"),
            ContextMenuCommandKind.DumpConfigToCf => ("IconFileExport", "@InfoBrush"),
            ContextMenuCommandKind.Delete => ("IconDelete", "@ErrorBrush"),
            ContextMenuCommandKind.FindInList => ("IconSearch", "@InfoBrush"),
            ContextMenuCommandKind.CreateDesktopShortcut => ("IconDesktopClassic", "@PurpleAccentBrush"),
            ContextMenuCommandKind.CopyConnectionString => ("IconCopy", "@InfoBrush"),
            ContextMenuCommandKind.EditSettings => ("IconEdit", "@InfoBrush"),
            ContextMenuCommandKind.Notes => ("IconNote", "@PurpleAccentBrush"),
            _ => (null, null) // ConfigLink/ShowExportsList/кэш-пункты — без иконки (как было)
        };

        /// <summary>Хоткей пункта контекстного меню по имени свойства MainViewModel (из каталога).</summary>
        private string? AvaloniaRowHotkey(string? hotkeyKey)
        {
            if (string.IsNullOrWhiteSpace(hotkeyKey))
                return null;
            switch (hotkeyKey)
            {
                case "HotkeyEnterprise": return _vm?.HotkeyEnterprise;
                case "HotkeyConfigurator": return _vm?.HotkeyConfigurator;
                case "HotkeyRunScript": return _vm?.HotkeyRunScript;
                case "HotkeyFavorite": return _vm?.HotkeyFavorite;
                case "HotkeyPin": return _vm?.HotkeyPin;
                case "HotkeyAdd": return _vm?.HotkeyAdd;
                case "HotkeyCheckUpdate": return _vm?.HotkeyCheckUpdate;
                case "HotkeySessionLock": return _vm?.HotkeySessionLock;
                case "HotkeyCheckIntegrity": return _vm?.HotkeyCheckIntegrity;
                case "HotkeyExportsList": return _vm?.HotkeyExportsList;
                case "HotkeyClearCache": return _vm?.HotkeyClearCache;
                case "HotkeyDelete": return _vm?.HotkeyDelete;
                case "HotkeyFindInList": return _vm?.HotkeyFindInList;
                case "HotkeyEdit": return _vm?.HotkeyEdit;
                default: return null;
            }
        }

        /// <summary>Привязывает команду/действие к пункту контекстного меню (Avalonia).</summary>
        private void ApplyRowAvaloniaCommand(MenuItem item, ContextMenuItem catalogItem)
        {
            switch (catalogItem.CommandKind)
            {
                case ContextMenuCommandKind.LaunchEnterprise:
                    item.Command = _vm!.LaunchEnterpriseCommand; break;
                case ContextMenuCommandKind.LaunchConfigurator:
                    item.Command = _vm!.LaunchConfiguratorCommand; break;
                case ContextMenuCommandKind.RunScript:
                    item.Command = _vm!.RunScriptForSelectedCommand; break;
                case ContextMenuCommandKind.CustomActions:
                    break; // динамическое подменю — наполняется в Opening
                case ContextMenuCommandKind.ToFavorites:
                    item.Command = _vm!.ToggleFavoriteCommand; break;
                case ContextMenuCommandKind.Pin:
                    item.Command = _vm!.TogglePinCommand; break;
                case ContextMenuCommandKind.AddBase:
                    item.Command = _vm!.AddInfobaseCommand; break;
                case ContextMenuCommandKind.BatchOperations:
                    PopulateRowAvaloniaBatchMenu(item); break; // блок «Для выделенных (N)…»
                case ContextMenuCommandKind.RefreshConfigInfo:
                    item.Command = _vm!.RefreshConfigurationInfoCommand; break;
                case ContextMenuCommandKind.CheckUpdate:
                    item.Command = _vm!.CheckUpdateCommand; break;
                case ContextMenuCommandKind.ConfigLink:
                    item.Click += (_, _) =>
                    {
                        if (_vm!.SelectedInfobase is not null)
                            _vm.OpenConfigUpdateLink(_vm.SelectedInfobase);
                    }; break;
                case ContextMenuCommandKind.SessionLock:
                    item.Command = _vm!.ShowSessionLockCommand; break;
                case ContextMenuCommandKind.RegisterComConnector:
                    break; // не строится на Linux (фильтр CreateRowAvaloniaItem)
                case ContextMenuCommandKind.NetworkDiagnostics:
                    item.Command = _vm!.NetworkDiagnosticsCommand; break;
                case ContextMenuCommandKind.OpenInfobaseFolder:
                    item.Command = _vm!.OpenInfobaseFolderCommand; break;
                case ContextMenuCommandKind.CloneBase:
                    item.Command = _vm!.CloneInfobaseCommand; break;
                case ContextMenuCommandKind.TestDeploy:
                    item.Command = _vm!.TestDeployCommand; break;
                case ContextMenuCommandKind.CheckIntegrity:
                    item.Command = _vm!.CheckIntegrityCommand; break;
                case ContextMenuCommandKind.WebPublish:
                    item.Command = _vm!.WebPublishCommand; break;
                case ContextMenuCommandKind.LaunchHistory:
                    break; // команды нет на Linux (фильтр CreateRowAvaloniaItem)
                case ContextMenuCommandKind.DumpToDt:
                    item.Command = _vm!.DumpInfobaseDtCommand; break;
                case ContextMenuCommandKind.DumpConfigToCf:
                    item.Command = _vm!.DumpConfigurationCfCommand; break;
                case ContextMenuCommandKind.ShowExportsList:
                    item.Command = _vm!.ShowExportsListCommand; break;
                case ContextMenuCommandKind.ClearProgramCache:
                    item.Command = _vm!.ClearProgramCacheCommand; break;
                case ContextMenuCommandKind.ClearUserCache:
                    item.Command = _vm!.ClearUserCacheCommand; break;
                case ContextMenuCommandKind.ClearCacheBoth:
                    item.Command = _vm!.ClearCacheBothCommand; break;
                // Открытие папок кеша (issue #110).
                case ContextMenuCommandKind.OpenProgramCacheFolder:
                    item.Command = _vm!.OpenProgramCacheFolderCommand; break;
                case ContextMenuCommandKind.OpenUserCacheFolder:
                    item.Command = _vm!.OpenUserCacheFolderCommand; break;
                case ContextMenuCommandKind.Delete:
                    item.Command = _vm!.DeleteInfobaseCommand; break;
                case ContextMenuCommandKind.FindInList:
                    item.Command = _vm!.FindInListCommand; break;
                case ContextMenuCommandKind.CreateDesktopShortcut:
                    item.Command = _vm!.CreateDesktopShortcutCommand; break;
                case ContextMenuCommandKind.CopyConnectionString:
                    item.Command = _vm!.CopyConnectionStringCommand; break;
                case ContextMenuCommandKind.EditSettings:
                    item.Command = _vm!.EditInfobaseCommand; break;
                case ContextMenuCommandKind.Notes:
                    item.Command = _vm!.ShowBaseNotesCommand; break;
                case ContextMenuCommandKind.MassLoadCf:
                    item.Command = _vm!.MassLoadCfCommand; break;
            }
        }

        /// <summary>Наполняет блок «Для выделенных (N)…» (мультивыделение, 0.3.9.90) —
        /// состав прежнего Avalonia-меню (MainWindow.Avalonia.Tree.cs:2034–2050).</summary>
        private void PopulateRowAvaloniaBatchMenu(MenuItem batchMenu)
        {
            batchMenu.Header = _vm?.BatchMenuTitle ?? LocalizationManager.T("Main.BatchForSelected");
            batchMenu.Icon = MenuIcon("IconTag", "@PurpleAccentBrush");
            batchMenu.Styled(Themes.ControlThemes.ModernMenuItem);
            batchMenu.Items.Add(BatchMenuAction("Main.BatchAssignTag", OnBatchAssignTagClick, "IconTag", "@InfoBrush"));
            batchMenu.Items.Add(BatchMenuAction("Main.BatchMoveToGroup", OnBatchMoveToGroupClick, "IconFolder", "@InfoBrush"));
            batchMenu.Items.Add(BatchMenuAction("Main.BatchAddFavorites", OnBatchAddFavoritesClick, "IconStar", "@WarningBrush"));
            // Групповой запуск Предприятие/Конфигуратор (issue #85, v1.0.1.43):
            // последовательный запуск всех целей блока — сценарий «открыть сразу
            // все нужные базы»; подтверждение, сводка, ошибки не прерывают остальные.
            batchMenu.Items.Add(BatchMenuAction("Main.BatchRunEnterprise", OnBatchRunEnterpriseClick, "IconPlay", "@SuccessBrush"));
            batchMenu.Items.Add(BatchMenuAction("Main.BatchRunConfigurator", OnBatchRunConfiguratorClick, "IconSettings", "@InfoBrush"));
            batchMenu.Items.Add(BatchMenuAction("Main.BatchRunBackup", OnBatchRunBackupClick, "IconDatabaseExport", "@SuccessBrush"));
            // Массовая выгрузка выделенных баз в DT/CF с шаблоном имени (issue #92).
            batchMenu.Items.Add(BatchMenuAction("Main.BatchDumpDtCf", OnBatchDumpDtCfClick, "IconDatabaseExport", "@SuccessBrush"));
            // Массовая загрузка конфигурации из .cf по списку выделенных баз (issue #92, v1.0.1.24).
            batchMenu.Items.Add(BatchMenuAction("Main.BatchLoadCf", OnBatchLoadCfClick, "IconImport", "@WarningBrush"));
            // Пакетные Блокировка/Разблокировка сеансов (issue #85, v1.0.1.32, запрос
            // leonvlas: «команда "Блокировка" (разблокировка) сеансов информационных
            // баз могла применяться к группам или к выделенным строкам»).
            batchMenu.Items.Add(BatchMenuAction("Main.BatchLockSessions", OnBatchLockSessionsClick, "IconLock", "@WarningBrush"));
            batchMenu.Items.Add(BatchMenuAction("Main.BatchUnlockSessions", OnBatchUnlockSessionsClick, "IconLockOpen", "@InfoBrush"));
            batchMenu.Items.Add(BatchMenuAction("Main.BatchCheckAvailability", OnBatchCheckAvailabilityClick, "IconCloudDownload", "@InfoBrush"));
            // Массовая загрузка cf через Конфигуратор (issue #106, автор aepkugesi):
            // опции перед загрузкой (выгрузка .dt, завершение сеансов, блокировки).
            batchMenu.Items.Add(BatchMenuAction("Main.BatchLoadCfCfg", OnBatchMassLoadCfClick, "IconImport", "@ErrorBrush"));
            // Массовая замена строк подключения (0.3.9.191, функция 6): окно с правилом
            // «найти → заменить на» по полям строк подключения выделенных баз.
            batchMenu.Items.Add(BatchMenuAction("Main.BatchConnectionReplace", OnBatchConnectionReplaceClick, "IconFindReplace", "@WarningBrush"));
            // Смена платформы выделенных баз (issue #54, переработка по комментарию 7OH):
            // отдельное окно выбора установленной версии вместо галочки в «Замене строк…».
            batchMenu.Items.Add(BatchMenuAction("Main.BatchChangePlatform", OnBatchChangePlatformClick, "IconPackageVariant", "@SuccessBrush"));
            batchMenu.Items.Add(BatchMenuAction("Main.BatchDelete", OnBatchDeleteClick, "IconDelete", "@ErrorBrush"));
            _batchMenu = batchMenu;
        }

        /// <summary>
        /// Значок пункта меню. Цвет задаётся явно, а не ресурсом темы: в разметке
        /// WPF у каждого пункта свой цвет, и он один и тот же в светлой и тёмной.
        /// </summary>
        private static Control MenuIcon(string iconKey, string colorHex)
            => IconHelper.MakeIcon(iconKey, 16, Themes.ThemeBrushes.FromSpec(colorHex));

        /// <summary>
        /// Кисть из строковой спецификации: «@КлючКисти» — ресурс темы,
        /// иначе HEX вида «#RRGGBB». Прямой Color.Parse на «@»-спецификациях
        /// кидал FormatException и валил старт окна на Linux (issue #89):
        /// ключи кистей («@WarningBrush», «@InfoBrush», «@PurpleAccentBrush»)
        /// приходят сюда из тех же параметров, что и HEX-литералы.
        /// </summary>
        private static IBrush SpecBrush(string spec) => ThemeBrushes.FromSpec(spec);

        // ======================= Пользовательские действия (0.3.9.198) =======================

        /// <summary>
        /// Перестраивает подменю «Пользовательские действия…» для текущего контекста строки
        /// дерева. Вызывается из <c>Opening</c> контекстного меню: контекст, отбор действий
        /// и проверка целей — в едином <see cref="MainViewModel.BuildCustomActionMenuItems"/>
        /// (та же логика, что в WPF-версии <see cref="MainWindow.PopulateCustomActionsMenu"/>).
        /// Пустое подменю и его разделитель скрываются целиком (Avalonia не открывает
        /// пустое меню — пунктов нет вовсе).
        /// </summary>
        private void PopulateCustomActionsMenu()
        {
            if (_vm is null || _customActionsMenu is null || _customActionsSeparator is null)
            {
                HideCustomActionsBlock();
                return;
            }

            var items = _vm.BuildCustomActionMenuItems(out var context, out var targetCount);
            if (items.Count == 0)
            {
                HideCustomActionsBlock();
                return;
            }

            // Индикация выполнения: заголовок показывает текст текущего действия,
            // пункты действий недоступны (повторный запуск блокируется и в VM).
            var running = _vm.IsCustomActionRunning;
            var header = context == CustomActionContext.Batch
                ? string.Format(LocalizationManager.T("Main.CustomActionsBatchTitle"), targetCount)
                : LocalizationManager.T("Main.CustomActionsMenu");
            _customActionsMenu.Header = running && !string.IsNullOrEmpty(_vm.RunningCustomActionText)
                ? _vm.RunningCustomActionText
                : header;

            _customActionsMenu.Items.Clear();
            foreach (var info in items)
            {
                var action = info.Action;
                var item = new MenuItem { Header = action.Name, IsEnabled = !running };
                item.Styled(Themes.ControlThemes.ModernMenuItem);
                item.Icon = MenuIcon("IconScript", "@InfoBrush");
                if (Controls.HotkeyBox.TryParse(action.Hotkey, out var gesture) && gesture is not null)
                    item.InputGesture = gesture;
                item.Click += async (_, _) => await _vm.ExecuteCustomActionAsync(action, info.Context);
                _customActionsMenu.Items.Add(item);
            }

            _customActionsMenu.Items.Add(MenuSeparator());

            var settingsItem = new MenuItem { Header = LocalizationManager.T("Main.CustomActionsSettings") };
            settingsItem.Styled(Themes.ControlThemes.ModernMenuItem);
            settingsItem.Icon = MenuIcon("IconTune", "@InfoBrush");
            settingsItem.Click += (_, _) => _vm.ShowCustomActionsSettingsCommand.Execute(null);
            _customActionsMenu.Items.Add(settingsItem);

            _customActionsMenu.IsVisible = true;
            _customActionsSeparator.IsVisible = true;
        }

        /// <summary>Скрывает подменю действий и его разделитель (нет контекста, действий или целей).</summary>
        private void HideCustomActionsBlock()
        {
            if (_customActionsMenu is not null)
                _customActionsMenu.IsVisible = false;
            if (_customActionsSeparator is not null)
                _customActionsSeparator.IsVisible = false;
        }

        /// <summary>Пункт пакетной операции (0.3.9.90): подпись из словаря, значок, клик.</summary>
        private static MenuItem BatchMenuAction(string textKey, Action onClick, string? iconKey = null, string? iconColor = null)
        {
            var item = new MenuItem { Header = LocalizationManager.T(textKey) };
            item.Styled(Themes.ControlThemes.ModernMenuItem);
            if (iconKey is not null && iconColor is not null)
                item.Icon = MenuIcon(iconKey, iconColor);
            item.Click += (_, _) => onClick();
            return item;
        }

        // ======================= Пакетные операции (0.3.9.90) =======================

        /// <summary>
        /// Назначить теги всем целевым базам — мультивыделению либо выбранной группе
        /// (issue #315; группа — issue #137: guard раньше считал только мультивыделение).
        /// </summary>
        private void OnBatchAssignTagClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            var dlg = new TagPickWindow(_vm.TagFilterItems.Select(t => t.Name));
            // Пустой выбор (ничего не отмечено и новый тег не добавлен)
            // трактуется как отмена: назначение не выполняется.
            if (!dlg.ShowDialogSync(this) || dlg.Result.Count == 0)
                return;
            _vm.AssignTagsToBatch(dlg.Result);
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Переместить целевые базы (мультивыделение либо выбранную группу) в другую
        /// группу (issue #137: для группы пункт молча ничего не делал).
        /// </summary>
        private void OnBatchMoveToGroupClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            var picker = new GroupPickerWindow(_vm.Groups, allowNone: true);
            if (!picker.ShowDialogSync(this))
                return;
            _vm.MoveBatchToGroup(picker.ResultFullPath);
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Добавить целевые базы (мультивыделение либо группу) в избранное
        /// (issue #137: для группы пункт молча ничего не делал).
        /// </summary>
        private void OnBatchAddFavoritesClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.AddBatchToFavorites();
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Групповой запуск «Предприятие» по выделенным базам/группе
        /// (issue #85, v1.0.1.43): подтверждение, последовательный запуск, сводка.
        /// </summary>
        private void OnBatchRunEnterpriseClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.ExecuteBatchLaunchEnterpriseForSelected();
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Групповой запуск «Конфигуратор» по выделенным базам/группе
        /// (issue #85, v1.0.1.43): подтверждение, последовательный запуск, сводка.
        /// </summary>
        private void OnBatchRunConfiguratorClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.ExecuteBatchLaunchConfiguratorForSelected();
            _vm.ClearBatchSelection();
        }

        /// <summary>Выполнить сценарий резервирования для всех баз мультивыделения.</summary>
        private async void OnBatchRunBackupClick()
        {
            // v100120: async void — исключение не должно уходить в глобальный обработчик
            // без контекста операции (аудит async void, шаблон RelayCommand.Execute).
            try
            {
                if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                    return;
                await _vm.RunBatchBackupAsync();
                _vm.ClearBatchSelection();
            }
            catch (Exception ex)
            {
                try { AppServices.TryGetService<Services.IAppLogger>()?.Error("Ошибка массового резервирования", ex); } catch { /* лог не роняет обработчик */ }
            }
        }

        /// <summary>Массовая выгрузка выделенных баз/группы в DT/CF с шаблоном имени (issue #92; группа — issue #85).</summary>
        private void OnBatchDumpDtCfClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.ExecuteBatchDumpForSelected();
            _vm.ClearBatchSelection();
        }

        /// <summary>Массовая загрузка конфигурации из .cf по выделенным базам/группе (issue #92; группа — issue #85).</summary>
        private void OnBatchLoadCfClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.ExecuteBatchLoadCfForSelected();
            _vm.ClearBatchSelection();
        }

        /// <summary>Пакетная блокировка сеансов выделенных баз/группы (issue #85, v1.0.1.32).</summary>
        private void OnBatchLockSessionsClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.ExecuteBatchLockSessionsForSelected();
            _vm.ClearBatchSelection();
        }

        /// <summary>Пакетная разблокировка сеансов выделенных баз/группы (issue #85, v1.0.1.32).</summary>
        private void OnBatchUnlockSessionsClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.ExecuteBatchUnlockSessionsForSelected();
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Массовая загрузка cf через Конфигуратор по выделенным базам/группе
        /// (issue #106, автор aepkugesi): опции перед загрузкой (выгрузка .dt,
        /// завершение сеансов, блокировка начала сеансов, блокировка регламентных
        /// заданий), загрузка — /LoadCfg + /UpdateDBCfg.
        /// </summary>
        private void OnBatchMassLoadCfClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.ExecuteMassLoadCfForSelected();
            _vm.ClearBatchSelection();
        }

        /// <summary>Проверить доступность целевых баз — мультивыделения либо группы.</summary>
        private void OnBatchCheckAvailabilityClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.CheckBatchAvailability();
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Удалить целевые базы — мультивыделение либо группу (по каждой базе отдельное
        /// окно подтверждения с её именем).
        /// </summary>
        private void OnBatchDeleteClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _vm.DeleteBatch();
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Массовая замена в строках подключения выделенных баз (0.3.9.191, функция 6):
        /// окно получает кандидатов области BatchSelected и колбэки моста MainViewModel;
        /// после закрытия окна выделение снимается (как у остальных пакетных операций).
        /// </summary>
        private void OnBatchConnectionReplaceClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            var candidates = _vm.GetConnectionReplaceCandidates(ConnectionReplaceScope.BatchSelected);
            if (candidates.Count == 0)
                return;
            var vm = new ConnectionReplaceViewModel(
                candidates,
                ConnectionReplaceScope.BatchSelected,
                onApplied: _vm.ApplyConnectionReplace,
                onUndone: _vm.UndoLastConnectionReplace);
            var win = new ConnectionReplaceWindow(vm);
            win.ShowDialogSync(this);
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Массовая замена в строках подключения всех видимых баз («Утилиты»): кандидаты
        /// области AllBases строит MainViewModel (скрытые приватные исключены), в окне
        /// пользователь может сменить область на «Выделенные»/«Текущую группу».
        /// </summary>
        private void OnUtilitiesConnectionReplaceClick()
        {
            if (_vm is null)
                return;
            var candidates = _vm.GetConnectionReplaceCandidates(ConnectionReplaceScope.AllBases);
            if (candidates.Count == 0)
                return;
            var vm = new ConnectionReplaceViewModel(
                candidates,
                ConnectionReplaceScope.AllBases,
                onApplied: _vm.ApplyConnectionReplace,
                onUndone: _vm.UndoLastConnectionReplace);
            var win = new ConnectionReplaceWindow(vm);
            win.ShowDialogSync(this);
        }

        /// <summary>
        /// «Сменить платформу» («Для выделенных (N)…», issue #54, переработка): отдельное
        /// окно выбора версии платформы из установленных; по «Сменить» заменяет её
        /// выделенным базам через <see cref="ConnectionReplacementPlanner.ApplyPlatform"/> и
        /// мост MainViewModel (та же undo-история и персистентность, что у замены строк).
        /// После закрытия окна выделение снимается (как у остальных пакетных операций).
        /// </summary>
        private void OnBatchChangePlatformClick()
        {
            if (_vm is null || _vm.BatchOperationTargetCountIncludingGroup == 0)
                return;
            var candidates = _vm.GetConnectionReplaceCandidates(ConnectionReplaceScope.BatchSelected);
            if (candidates.Count == 0)
                return;
            var vm = new PlatformChangeViewModel(
                candidates,
                installedPlatformVersions: _vm.InstalledPlatformVersions,
                installedPlatformInfos: PlatformVersionService.FindInstalledVersionInfos(_vm.AdditionalPlatformSearchPaths),
                onApplied: _vm.ApplyConnectionReplace);
            var win = new PlatformChangeWindow(vm);
            win.ShowDialogSync(this);
            _vm.ClearBatchSelection();
        }

        /// <summary>
        /// Отменить последнюю замену строк подключения («Утилиты»): восстанавливает прежние
        /// настройки через мост MainViewModel (IsEnabled пункта обновляется по PropertyChanged).
        /// </summary>
        private void OnUtilitiesUndoConnectionReplaceClick()
        {
            _vm?.UndoLastConnectionReplace();
        }

        /// <summary>Пункт меню с подписью из словаря, командой и подсказкой сочетания клавиш.</summary>
        private static MenuItem MenuAction(string textKey, System.Windows.Input.ICommand command, string? gesture = null,
            string? iconKey = null, string? iconColor = null, string? tooltipKey = null)
        {
            var item = new MenuItem
            {
                Header = LocalizationManager.T(textKey),
                Command = command
            };
            item.Styled(Themes.ControlThemes.ModernMenuItem);
            if (iconKey is not null && iconColor is not null)
                item.Icon = MenuIcon(iconKey, iconColor);
            if (Controls.HotkeyBox.TryParse(gesture, out var parsed) && parsed is not null)
                item.InputGesture = parsed;
            if (tooltipKey is not null)
                ToolTip.SetTip(item, LocalizationManager.T(tooltipKey));
            return item;
        }

        /// <summary>
        /// Разделитель пунктов меню: тонкая линия с минимальным вертикальным отступом.
        /// Значения задаются на самом элементе, а не стилем темы: у значения из шаблона
        /// Fluent приоритет выше, чем у именованного стиля (issue #287 — компактнее меню).
        /// </summary>
        private static Separator MenuSeparator() => new()
        {
            Height = 1,
            Margin = new Thickness(4, 2)
        };
    }
}
#endif

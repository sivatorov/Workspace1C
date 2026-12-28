#if LINUX
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Прокрутка дерева и восстановление выделения главного окна (Avalonia/Linux).
    /// </summary>
    public partial class MainWindow : Window
    {
        /// <summary>Позиция прокрутки списка, снятая перед пересборкой дерева.</summary>
        private Avalonia.Vector? _treeScrollOffset;

        /// <summary>
        /// Был ли активен фильтр (поиск/теги) на момент предыдущей пересборки дерева
        /// (issue #189). Обновляется в <c>TreeRebuilt</c> (когда модель уже отражает
        /// НОВОЕ состояние): на входе в <c>TreeRebuilding</c>
        /// <see cref="ViewModels.MainViewModel.SearchText"/> уже очищен, поэтому «прежнее»
        /// состояние хранится здесь. По переходу «фильтр был → снят» сохранённый offset
        /// не применяется, а список доводится до выделенной строки
        /// (<see cref="FilterResetScrollPolicy"/>).
        /// </summary>
        private bool _filterActiveBeforeRebuild;

        /// <summary>
        /// Выделение модели, снятое перед пересборкой дерева (issue #189): при сбросе
        /// фильтра плоский список заменяется сгруппированным, и выбранная строка может
        /// потерять контейнер. Снимок позволяет восстановить именно её.
        /// </summary>
        private object? _selectionBeforeRebuild;

        /// <summary>
        /// Зафиксирован сброс фильтра (issue #189): список нужно довести до сохранённой
        /// строки, а не применять offset короткого отфильтрованного списка. Устанавливается
        /// в <c>TreeRebuilt</c>, снимается после применения в <see cref="RestoreTreeSelection"/>.
        /// </summary>
        private bool _filterResetPending;

        /// <summary>Цель сброса фильтра (issue #189): снимок выделения до пересборки.</summary>
        private object? _filterResetTarget;

        /// <summary>
        /// Идёт целевая навигация «переход к строке» (issue #31): цель уже захвачена, и окну
        /// нужно придти к ней, а не восстанавливать прежнюю позицию прокрутки. Устанавливается
        /// обработчиком RevealFindInListRequested и сбрасывается после применения/исчерпания
        /// попыток. Используется в TreeRebuilt: восстановление выполняется и при чистой смене
        /// вкладки, если запрошен переход к строке (паритет с WPF).
        /// </summary>
        private bool _revealFindInListPending;

        /// <summary>Цель восстановления последней активной строки при запуске (issue #182).</summary>
        private object? _selectionRestoreTarget;

        /// <summary>
        /// Домашний узел восстановления с учётом сохранённой секции выделения (issue #187):
        /// для Home — физическая группа строки, для Pinned — узел «Закреплённые».
        /// </summary>
        private GroupNodeViewModel? _selectionRestoreHome;

        /// <summary>
        /// Секция выделения восстанавливаемой строки (issue #187): определяет, какую
        /// копию базы (Pinned/Home) выделять и прокручивать.
        /// </summary>
        private LastSelectionScope _selectionRestoreScope = LastSelectionScope.Auto;

        /// <summary>
        /// Область подавления записи секции выделения на время программного
        /// восстановления (issue #187).
        /// </summary>
        private IDisposable? _selectionRestoreScopeSuppression;

        /// <summary>Идёт восстановление последней активной строки при запуске (issue #182).</summary>
        private bool _selectionRestorePending;

        /// <summary>Повторное применение выбора по модели уже стоит в очереди диспетчера (issue #182).</summary>
        private bool _selectionReapplyQueued;

        /// <summary>
        /// Идёт раскрытие/сворачивание группы: контейнеры строк пересоздаются, подсветка
        /// выбранной строки может слететь (issue #182). Окно сохранения выбора держится
        /// до восстановления подсветки или исчерпания попыток (issue #182, 1.0.1.135).
        /// </summary>
        private bool _groupExpansionGuardActive;

        /// <summary>Номер текущей попытки вернуть подсветку после раскрытия группы (issue #182).</summary>
        private int _groupExpansionReapplyAttempt;

        /// <summary>
        /// Подсветка выбранной строки ещё не восстановлена после раскрытия/сворачивания
        /// группы (issue #182, 1.0.1.135). Возвращается при следующем проходе раскладки,
        /// когда контейнер строки существует; прокрутка при этом не выполняется.
        /// </summary>
        private bool _selectionHighlightDirty;

        /// <summary>Максимум отложенных попыток довести строку до видимой области (issue #285).</summary>
        private const int MaxRevealAttempts = 8;

        /// <summary>Внутренняя прокрутка дерева: вертикаль ведёт сам TreeView.</summary>
        private ScrollViewer? TreeScroll =>
            _tree?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

        /// <summary>
        /// Связывает внешнюю полосу прокрутки с деревом. Полоса стоит отдельным
        /// столбцом, вне горизонтальной прокрутки, поэтому остаётся у правого
        /// края области даже когда колонки шире окна.
        /// </summary>
        private void AttachVerticalScrollBar()
        {
            // Компактный режим пересобирает окно целиком, и дерево с полосой
            // становятся другими объектами. Поэтому сверяемся с самой прокруткой,
            // а не с признаком «уже привязывались»: иначе после переключения
            // полоса остаётся подписанной на выброшенный ScrollViewer.
            if (_listVerticalBar is not { } bar || TreeScroll is not { } scroll)
                return;
            if (ReferenceEquals(_boundTreeScroll, scroll) && ReferenceEquals(_boundScrollBar, bar))
                return;

            // Собственные полосы дерева скрываем не только присоединённым свойством
            // на самом дереве (оно может не дойти до внутреннего ScrollViewer шаблона),
            // но и напрямую на найденной прокрутке. Иначе её вертикальная полоса
            // рисуется у правого края содержимого дерева, а когда колонки шире окна
            // и включается горизонтальная прокрутка, оказывается поверх строк списка,
            // а не у правого края области. Полоса прячется, прокрутка остаётся.
            // Горизонталь тоже скрываем, но НЕ отключаем (Hidden, не Disabled):
            // контенту нужно разрешение быть шире области, чтобы внешний общий
            // ScrollViewer (listArea) получил горизонтальный extent и показал полосу
            // (issue #309). Сам внутренний скроллер по X не прокручивает — его
            // содержимое двигает внешний контейнер, поэтому Offset.X держится на нуле.
            ScrollViewer.SetVerticalScrollBarVisibility(scroll, ScrollBarVisibility.Hidden);
            ScrollViewer.SetHorizontalScrollBarVisibility(scroll, ScrollBarVisibility.Hidden);

            foreach (var link in _scrollBarLinks)
                link.Dispose();
            _scrollBarLinks.Clear();
            _boundTreeScroll = scroll;
            _boundScrollBar = bar;

            void Sync()
            {
                if (_syncingScrollBar)
                    return;
                _syncingScrollBar = true;
                try
                {
                    // Горизонтальная прокрутка дерева не используется (её ведёт внешний
                    // заголовок), но при пересборке/старте внутренняя прокрутка может получить
                    // ненулевую горизонталь — из-за неё появляется «необоснованный»
                    // горизонтальный скролл (issue #255). Держим её на нуле.
                    if (scroll.Offset.X != 0)
                        scroll.Offset = scroll.Offset.WithX(0);

                    var hidden = Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height);
                    bar.Maximum = hidden;
                    bar.ViewportSize = scroll.Viewport.Height;
                    // Шаги берёт сама прокрутка по своему содержимому. Без этого
                    // у отдельной полосы остаются значения RangeBase по умолчанию,
                    // и щелчок по дорожке двигает список на десять точек вместо
                    // страницы, а стрелка на одну точку вместо строки.
                    bar.SmallChange = scroll.SmallChange.Height;
                    bar.LargeChange = scroll.LargeChange.Height;
                    bar.Value = Math.Min(scroll.Offset.Y, hidden);
                }
                finally { _syncingScrollBar = false; }
            }

            var lastOffsetY = scroll.Offset.Y;
            _scrollBarLinks.Add(scroll.GetObservable(ScrollViewer.OffsetProperty)
                .Subscribe(new PropertyObserver<Vector>(offset =>
                {
                    Sync();
                    // Issue #130: при вертикальной прокрутке меняется набор видимых строк —
                    // высота линий (низ последней реализованной строки) пересчитывается
                    // после раскладки, когда геометрия строк уже обновлена.
                    if (Math.Abs(offset.Y - lastOffsetY) > 0.01)
                    {
                        lastOffsetY = offset.Y;
                        Dispatcher.UIThread.Post(() =>
                        {
                            RefreshGridLinesOverlay();
                            RefreshStickyGroupHeaders();
                        }, DispatcherPriority.Loaded);
                    }
                })));
            _scrollBarLinks.Add(scroll.GetObservable(ScrollViewer.ExtentProperty)
                .Subscribe(new PropertyObserver<Size>(_ => Sync())));
            _scrollBarLinks.Add(scroll.GetObservable(ScrollViewer.ViewportProperty)
                .Subscribe(new PropertyObserver<Size>(_ => Sync())));
            _scrollBarLinks.Add(scroll.GetObservable(ScrollViewer.SmallChangeProperty)
                .Subscribe(new PropertyObserver<Size>(_ => Sync())));
            _scrollBarLinks.Add(scroll.GetObservable(ScrollViewer.LargeChangeProperty)
                .Subscribe(new PropertyObserver<Size>(_ => Sync())));

            // Ширина контента внешней полосы считается по сумме видимых колонок
            // и вьюпорту (SyncListWidthToViewport, issue #309): изменения Extent/Viewport
            // внутренней прокрутки дерева пересчитывают её; сравнение внутри
            // SyncListWidthToViewport не даёт лишних присвоений при прокрутке.
            _scrollBarLinks.Add(scroll.GetObservable(ScrollViewer.ExtentProperty)
                .Subscribe(new PropertyObserver<Size>(_ => SyncListWidthToViewport(scroll))));
            _scrollBarLinks.Add(scroll.GetObservable(ScrollViewer.ViewportProperty)
                .Subscribe(new PropertyObserver<Size>(_ => SyncListWidthToViewport(scroll))));

            Sync();
            // При (пере)привязке прокрутки сразу выставляем ширину контента списка по её
            // фактическому extent/вьюпорту: при пересборке окна (компактный режим) вьюпорт
            // уже ненулевой, и отложенная до первого ScrollChanged синхронизация оставила бы
            // полосу без последней колонки до следующего изменения размеров (issue #309).
            SyncListWidthToViewport(scroll);
        }

        /// <summary>
        /// Запоминает позицию прокрутки до пересборки: список опустеет, и после
        /// неё прежнюю позицию узнать уже неоткуда.
        /// </summary>
        private void RememberTreeScroll()
            // Значение перезаписывается каждой пересборкой и не обнуляется после
            // применения: две пересборки подряд тогда восстановят одну и ту же
            // позицию, а не потеряют её из-за уже отработавшего вызова.
            => _treeScrollOffset = TreeScroll?.Offset ?? _treeScrollOffset;

        /// <summary>
        /// Возвращает выделение строки после пересборки дерева: узлы групп
        /// пересоздаются, и дерево теряет подсветку вместе с ними. Объекты баз
        /// при этом те же самые, поэтому выбранная база ищется по ссылке.
        /// Установка откладывается ниже компоновки, чтобы попасть после
        /// перестроения строк, а цель читается в момент выполнения: вызывающие
        /// меняют выбор уже после возврата из пересборки (создание, регистрация
        /// и удаление базы), и снятая заранее цель подсветила бы чужую строку.
        /// </summary>
        private void RestoreTreeSelection()
        {
            if (_vm is null)
                return;

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_vm is null)
                    return;

                // Issue #189: переход «фильтр активен → фильтр снят» зафиксирован в
                // TreeRebuilt (UpdateFilterResetState). Здесь решение не зависит от того,
                // нашлась ли строка с первой попытки; при потере выбора используется снимок.
                var filterReset = _filterResetPending;
                _filterResetPending = false;
                var filterResetTarget = _filterResetTarget;
                _filterResetTarget = null;

                var target = (object?)_vm.SelectedInfobase ?? _vm.SelectedGroupNode;
                if (target is null && filterReset)
                    target = filterResetTarget;

                // Issue #187: при сбросе фильтра строку ищем в секции, где пользователь
                // её выделил (Pinned/Home), а не в первом вхождении.
                var scope = filterReset ? _vm.SavedSelectionScope : LastSelectionScope.Auto;
                var home = filterReset && target is not null
                    ? RevealPlanner.PlanRestoreLeaf(_vm.GroupNodes, target, scope)
                    : null;

                if (target is not null)
                {
                    // Выбор ставится напрямую на конкретный контейнер, а не через
                    // SelectedItem: закреплённая база присутствует в дереве дважды
                    // («Закреплённые» и своя группа), и разрешение по данным всегда
                    // находит первую копию — подсветка «перепрыгивала» бы в узел
                    // «Закреплённые» в начало списка (issue #301). Для базы строка
                    // ищется внутри её настоящей группы, как в «Найти в списке».
                    // Обработчик отключаем: выбор уже согласован с вьюмоделью, и
                    // повторный проход только сбросил бы парное поле.
                    var needSelect = !ReferenceEquals(_tree.SelectedItem, target)
                        || (filterReset && FindRestoreRow(target, home, scope) is null);
                    if (needSelect)
                    {
                        _tree.SelectionChanged -= OnTreeSelectionChanged;
                        try
                        {
                            var row = filterReset
                                ? FindRestoreRow(target, home, scope)
                                : FindFindInListRow(target);
                            if (row is null)
                            {
                                // issue #182: контейнер вне вьюпорта — прокручиваем к строке,
                                // иначе после пересборки восстанавливались только видимые
                                // строки. Для базы — домашний узел текущего режима списка.
                                var scrollHome = home ?? RevealPlanner.PlanLeaf(
                                    _vm.GroupNodes, target, revealToHome: false);
                                if (_tree.EnsureDataVisible(target, scrollHome) ||
                                    (scrollHome is not null && _tree.EnsureDataVisible(target, null)))
                                {
                                    row = filterReset
                                        ? FindRestoreRow(target, home, scope)
                                        : FindFindInListRow(target);
                                }
                            }

                            if (row is not null)
                            {
                                _tree.SelectRow(row);
                                // Показываем восстановленную строку: AutoScrollToSelectedItem
                                // отключено, чтобы разметка данных не прокручивала список
                                // к ПЕРВОЙ копии базы (issue #301).
                                row.BringIntoView();
                            }
                        }
                        finally { _tree.SelectionChanged += OnTreeSelectionChanged; }
                    }
                }

                // Issue #189: при снятии фильтра сохранённый offset относится к короткому
                // плоскому списку (обычно 0) — его применение прокрутило бы список к началу
                // и спрятало выделенную строку. Вместо этого доводим до видимой области
                // именно выделенную строку.
                if (filterReset && target is not null)
                {
                    var selectedRow = FindRestoreRow(target, home, scope);
                    selectedRow?.BringIntoView();
                }
                // В остальных случаях прокрутка возвращается последней: показываем прежнее
                // место списка. Горизонталь восстанавливается только вертикалью: смена набора
                // колонок (удаление/добавление) меняет ширину контента, и восстановление
                // прежнего Offset.X уводило бы позицию вправо (регресс issue #309) — внутренняя
                // горизонталь дерева всё равно не используется (её ведёт внешний контейнер).
                else if (_treeScrollOffset is { } offset && TreeScroll is { } scroll)
                    scroll.Offset = offset.WithX(0);

                // Вернуть клавиатурный фокус строке после закрытия модального
                // диалога (например, сохранения настроек базы): контейнер прежней
                // строки уничтожен пересборкой, и фокус осел на окне. Если сейчас
                // идёт ввод в текстовом поле (поиск, теги), фокус не трогаем,
                // чтобы не выбивать курсор из поля во время набора. Строка та же,
                // что выделена выше (для базы — не первая копия в «Закреплённых»).
                // Issue #189: при сбросе фильтра активная строка должна получить фокус
                // списка даже если он был в поле поиска/тегов (сброс — завершающее
                // действие). В остальных случаях фокус не выбиваем из текстового поля.
                if (target is not null
                    && (filterReset || FocusManager?.GetFocusedElement() is not TextBox))
                {
                    var focusRow = filterReset
                        ? FindRestoreRow(target, home, scope)
                        : FindFindInListRow(target);
                    focusRow?.Focus();
                }
            }, Avalonia.Threading.DispatcherPriority.Background);
        }

        /// <summary>
        /// Обновляет сохранённое состояние фильтра и сообщает, был ли переход
        /// «фильтр активен → снят» (issue #189). Вызывается в <c>TreeRebuilt</c>, когда
        /// модель уже отражает НОВОЕ состояние поиска/тегов, а прежнее хранится в
        /// <see cref="_filterActiveBeforeRebuild"/>.
        /// </summary>
        private bool UpdateFilterResetState()
        {
            if (_vm is null)
                return false;

            var wasFilterActive = _filterActiveBeforeRebuild;
            var isFilterActive = FilterResetScrollPolicy.IsFilterActive(
                _vm.SearchText, _vm.HasActiveTagFilter);
            _filterActiveBeforeRebuild = isFilterActive;
            return FilterResetScrollPolicy.IsFilterReset(wasFilterActive, isFilterActive);
        }

        /// <summary>
        /// Issue #189: после сброса фильтра возвращает в модель выделение, снятое перед
        /// пересборкой, и раскрывает путь к строке, чтобы её контейнер материализовался
        /// в сгруппированном дереве. Вызывается до отложенного
        /// <see cref="RestoreTreeSelection"/>.
        /// </summary>
        private void PrepareFilterResetSelection(bool filterReset)
        {
            _filterResetTarget = null;
            _filterResetPending = false;
            if (!filterReset || _vm is null)
                return;

            var current = (object?)_vm.SelectedInfobase ?? _vm.SelectedGroupNode;
            var snapshot = _selectionBeforeRebuild;
            // Узлы групп пересоздаются пересборкой — ссылка из снимка устарела,
            // восстанавливаем группу по её полному пути.
            if (snapshot is GroupNodeViewModel group)
                snapshot = _vm.FindGroupNodeByPathForRestore(group.FullPath) ?? group;

            var target = FilterResetScrollPolicy.ResolveSelectionAfterFilterReset(
                current, snapshot, filterReset: true);
            if (target is null)
                return;

            if (!ReferenceEquals(current, target))
            {
                switch (target)
                {
                    case Infobase infobase:
                        _vm.SelectedInfobase = infobase;
                        _vm.SelectedGroupNode = null;
                        break;
                    case GroupNodeViewModel node:
                        _vm.SelectedInfobase = null;
                        _vm.SelectedGroupNode = node;
                        break;
                }
            }

            _filterResetTarget = target;
            _filterResetPending = true;

            // После снятия фильтра группы возвращаются в сохранённое свёрнутое
            // состояние — раскрываем только путь к выбранной строке.
            switch (target)
            {
                case Infobase infobase:
                    _vm.ExpandRestorePathForNode(RevealPlanner.PlanRestoreLeaf(
                        _vm.GroupNodes, infobase, _vm.SavedSelectionScope));
                    break;
                case GroupNodeViewModel node:
                    _vm.ExpandRestorePathForNode(node.Parent);
                    break;
            }

            RevealTrace.Log($"Avalonia FilterReset: target={DescribeAvaloniaTarget(target)}, " +
                            $"scope={_vm.SavedSelectionScope}, " +
                            $"selectionRestored={!ReferenceEquals(current, target)}");
        }

        /// <summary>
        /// «Найти в списке» (issue #285): команда переключила вкладку на «Все базы», раскрыла
        /// группы-предки и пересобрала дерево; цель уже выставлена во вьюмодели. Возврат
        /// прежней позиции прокрутки здесь отменяется (обнуляем offset, запомненный
        /// RememberTreeScroll), а строка цели выделяется и доводится до видимой области.
        /// </summary>
        private void RevealFindInList()
        {
            // Возврат прежней позиции прокрутки здесь отменяется (обнуляем offset, запомненный
            // RememberTreeScroll) — цель «Найти в списке» показать строку базы, а не старое место
            // списка (issue #285; кейс #252 «возврат после „Нет"» не затрагивается — у него свой
            // путь через RestoreTreeScrollAfterCancel).
            _treeScrollOffset = null;
            // Липкая цель (issue #31): захватываем базу в момент запроса. Последующая
            // пересборка (сброс поиска/тегов внутри Ctrl+T) может очистить SelectedInfobase
            // раньше, чем отработает отложенный reveal, — reveal продолжит искать захваченную цель.
            var target = (object?)_vm?.SelectedInfobase ?? _vm?.SelectedGroupNode;
            if (target is null)
                return;
            _revealFindInListPending = true;
            RevealTrace.Log($"Avalonia RevealFindInList: start, target={DescribeAvaloniaTarget(target)}");
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_vm is null || _tree is null)
                    return;

                // Ищем строку во «Все базы»: для базы — внутри её настоящей группы (или узла
                // «Без группы»), а не первую копию в «Закреплённых». Если контейнер ещё не
                // создан (не прошёл проход компоновки) — дожимаем попытками ниже.
                if (FindFindInListRow(target) is { } row)
                {
                    SelectAndReveal(row);
                    _revealFindInListPending = false;
                    RevealTrace.Log($"Avalonia Reveal: attempt=first, SELECTED target={DescribeAvaloniaTarget(target)}");
                    return;
                }

                RevealFindInListAttempt(target, 0);
            }, Avalonia.Threading.DispatcherPriority.Background);
        }

        /// <summary>
        /// Строка-цель команды «Найти в списке»: для базы — контейнер внутри домашнего узла
        /// во «Все базы» (настоящая группа или «Без группы»), для группы — первый найденный.
        /// Общий поиск по данным для закреплённой базы вернул бы строку «Закреплённых»
        /// (она первая в дереве), поэтому он используется только как запасной вариант.
        /// Домашний узел считается ЧИСТОЙ логикой планирования (<see cref="RevealPlanner"/>),
        /// а у найденного контейнера дополнительно проверяются предки — путь обязан дойти
        /// до домашнего узла без узла «Закреплённые» (issue #31).
        /// </summary>
        private TreeViewItem? FindFindInListRow(object target)
        {
            if (_vm is not null
                && target is Infobase ib
                && RevealPlanner.PlanLeaf(_vm.GroupNodes, ib, revealToHome: true) is { } home)
            {
                var row = _tree.ContainerForItemWithin(home, ib);
                var ok = row is not null && _tree.IsRowWithinHome(row, home);
                RevealTrace.Log($"Avalonia FindFindInListRow: target={ib.Id}, home={DescribeAvaloniaLeaf(home)}, " +
                                $"row={row is not null}, withinHome={ok}");
                return ok ? row : null;
            }
            return _tree.ContainerForItem(target);
        }

        /// <summary>
        /// Выделяет конкретный контейнер строки и доводит его до видимой области. Выделение
        /// ставится на контейнер, а не через SelectedItem: закреплённая база есть в дереве
        /// дважды, и SelectedItem всегда резолвился бы в первое вхождение вверху
        /// («Закреплённые»). Из контейнера выбор поднимается штатно (тот же приём,
        /// что в навигации клавишами LeveledTreeView).
        /// </summary>
        private void SelectAndReveal(TreeViewItem row)
        {
            _tree.SelectRow(row);
            row.BringIntoView();
            row.Focus();
        }

        /// <summary>
        /// Доводит контейнер строки цели до видимой области. Если контейнер ещё не создан
        /// (не прошёл проход компоновки), повторяет отложенно с ограничением числа попыток.
        /// </summary>
        private void RevealFindInListAttempt(object target, int attempt)
        {
            if (_vm is null || _tree is null)
                return;
            try
            {
                if (FindFindInListRow(target) is { } row)
                {
                    SelectAndReveal(row);
                    _revealFindInListPending = false;
                    RevealTrace.Log($"Avalonia Reveal: attempt={attempt}, SELECTED target={DescribeAvaloniaTarget(target)}");
                    return;
                }
            }
            catch
            {
                // Контейнер мог отсоединиться во время пересборки — выходим.
                _revealFindInListPending = false;
                return;
            }

            // Контейнер цели ещё не создан (issue #285): строка далеко вниз внутри длинной
            // раскрытой группы, а контейнеры реализуются только для видимой области. Поэтому
            // двигаемся к цели прокруткой — сначала к домашнему узлу во «Все базы» (его строки
            // материализуются), затем итеративно к самой строке через EnsureDataVisible.
            // Каждый Dispatcher-цикл делает шаг прокрутки; когда контейнер появится, выделяем.
            // Домашний узел считается чистой логикой (RevealPlanner), а EnsureDataVisible
            // ищет строку ТОЛЬКО в его поддереве — дубль «Закреплённые» исключён (issue #31).
            if (target is Infobase ib
                && RevealPlanner.PlanLeaf(_vm.GroupNodes, ib, revealToHome: true) is { } home
                && _tree.EnsureDataVisible(ib, home)
                && FindFindInListRow(target) is { } revealed)
            {
                SelectAndReveal(revealed);
                RevealTrace.Log($"Avalonia Reveal: attempt={attempt}, SELECTED after scroll, " +
                                $"target={DescribeAvaloniaTarget(target)}");
                return;
            }

            if (attempt < MaxRevealAttempts)
            {
                RevealTrace.Log($"Avalonia Reveal: attempt={attempt}, not realized — " +
                                $"scheduling attempt={attempt + 1}, target={DescribeAvaloniaTarget(target)}");
                Avalonia.Threading.Dispatcher.UIThread.Post(
                    () => RevealFindInListAttempt(target, attempt + 1),
                    Avalonia.Threading.DispatcherPriority.Background);
                return;
            }

            // Попытки исчерпаны (issue #31): строка так и не стала видимой — снимаем запрос,
            // чтобы он не перехватывал последующие обычные пересборки.
            _revealFindInListPending = false;
            RevealTrace.Log($"Avalonia Reveal: attempt={attempt} >= MaxRevealAttempts={MaxRevealAttempts}, " +
                            "EXHAUSTED — контейнер домашней строки не найден");
        }

        /// <summary>Описание цели reveal для журнала CM_REVEAL (issue #31).</summary>
        private static string DescribeAvaloniaTarget(object? target) => target switch
        {
            Infobase ib => $"base={ib.Id}",
            GroupNodeViewModel gn => $"group={gn.NodeKey}, marker={gn.Marker ?? "-"}, path={gn.FullPath}",
            _ => target?.ToString() ?? "null"
        };

        /// <summary>Описание домашнего узла для журнала CM_REVEAL (issue #31).</summary>
        private static string DescribeAvaloniaLeaf(GroupNodeViewModel leaf)
            => $"node={leaf.NodeKey}, marker={leaf.Marker ?? "-"}, path={leaf.FullPath}";

        /// <summary>
        /// Восстанавливает прежнюю позицию прокрутки после закрытия окна свойств базы без
        /// сохранения («Нет»). Пересборки дерева не было, поэтому события TreeRebuilding/
        /// TreeRebuilt не сработали и <see cref="RestoreTreeSelection"/> не вызвался, а при
        /// закрытии модального окна Avalonia сама подтягивает выбранную строку в видимую
        /// область — список «уезжает» вверх/вниз (issue #252). Возвращаем точный offset,
        /// запомненный <see cref="RememberTreeScroll"/> перед открытием окна.
        /// </summary>
        private void RestoreTreeScrollAfterCancel()
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_treeScrollOffset is { } offset && TreeScroll is { } scroll)
                    scroll.Offset = offset;
            }, Avalonia.Threading.DispatcherPriority.Background);
        }

        /// <summary>
        /// Восстанавливает последнюю активную строку (базу или группу) после запуска
        /// (issue #182). Цель выбирает общий планировщик <see cref="LastSelectionRestorePlanner"/>,
        /// ветка-предок принудительно раскрывается в модели. Подсветка ставится только
        /// после прокрутки к строке: в 1.0.1.132 искался уже материализованный контейнер,
        /// поэтому восстанавливались лишь строки в пределах вьюпорта (номер позиции
        /// зависел от высоты окна).
        /// </summary>
        private void RestoreLastSelectionOnStartup()
        {
            if (_vm is null || _tree is null)
                return;

            var plan = LastSelectionRestorePlanner.Plan(
                _vm.LastSelectedInfobaseId,
                _vm.LastSelectedGroupPath,
                id => _vm.Infobases.Any(i => string.Equals(i.Id, id, StringComparison.Ordinal)),
                _vm.LastSelectionScope);

            object? target = plan.Kind switch
            {
                LastSelectionTargetKind.Infobase => _vm.Infobases.FirstOrDefault(
                    i => string.Equals(i.Id, plan.Value, StringComparison.Ordinal)),
                LastSelectionTargetKind.Group =>
                    _vm.FindGroupNodeByPathForRestore(plan.Value),
                _ => null
            };
            if (target is null)
                return;

            // issue #187: раскрываем только пути, выбранные планировщиком по текущему
            // дереву. Для закреплённой базы это путь до узла «Закреплённые» (обычно
            // пустой), поэтому её физическая папка больше НЕ раскрывается; для
            // незакреплённой базы и цели-группы поведение прежнее (issue #182).
            var expansion = _vm.PlanLastSelectionExpansion(plan);
            foreach (var path in expansion.PathsToExpand)
                _vm.ExpandGroupPathForRestore(path);

            // Возврат прежней позиции прокрутки при восстановлении отменяется: список
            // должен придти к сохранённой строке, а не к месту прошлой сессии.
            _treeScrollOffset = null;

            // issue #187: восстанавливаем именно то вхождение, где работал пользователь.
            _selectionRestoreScope = plan.Scope;
            _selectionRestoreHome = RevealPlanner.PlanRestoreLeaf(
                _vm.GroupNodes, target, plan.Scope);

            // Программное восстановление не перезаписывает сохранённую секцию.
            _selectionRestoreScopeSuppression?.Dispose();
            _selectionRestoreScopeSuppression = _vm.SuppressSelectionScopeSave();

            // Выбор ставим в модель (правая панель и состояние команд), подсветку —
            // только после материализации строки.
            if (target is Infobase infobase)
                _vm.SelectedInfobase = infobase;
            else if (target is GroupNodeViewModel group)
                _vm.SelectedGroupNode = group;

            _selectionRestoreTarget = target;
            _selectionRestorePending = true;

            // Диагностика (issue #182/#187): по журналу CM_REVEAL видно, что сохранено,
            // какой тип цели выбран, почему и какие пути раскрыты.
            RevealTrace.Log($"Avalonia RestoreLastSelection: savedId='{_vm.LastSelectedInfobaseId}', " +
                            $"savedGroupPath='{_vm.LastSelectedGroupPath}', scope={plan.Scope}, kind={plan.Kind}, " +
                            $"target={DescribeAvaloniaTarget(target)}, home={DescribeAvaloniaLeaf(_selectionRestoreHome)}, " +
                            $"reason={expansion.Reason}, " +
                            $"expanded=[{string.Join("; ", expansion.PathsToExpand)}], " +
                            $"maxAttempts={SelectionRestoreSequence.MaxAttempts}");

            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => RestoreLastSelectionAttempt(target, 0),
                Avalonia.Threading.DispatcherPriority.Background);
        }

        /// <summary>
        /// Одна попытка восстановления последней активной строки (issue #182). Порядок
        /// задаёт <see cref="SelectionRestoreSequence"/>: прокрутка к домашней группе →
        /// прокрутка к строке → установка IsSelected → подтверждение. Повторяется, пока
        /// строка не выделена (материализация контейнера может занять несколько проходов).
        /// </summary>
        private void RestoreLastSelectionAttempt(object target, int attempt)
        {
            if (_vm is null || _tree is null)
            {
                EndAvaloniaSelectionRestoreState();
                return;
            }

            // issue #187: контейнер ищется только в поддереве домашнего узла нужной секции.
            var home = _selectionRestoreHome;
            var scope = _selectionRestoreScope;

            var result = SelectionRestoreSequence.RunAttempt(
                attempt,
                DescribeAvaloniaTarget(target),
                isTargetSelected: () => IsAvaloniaRestoreTargetSelected(target, home, scope),
                scrollToHome: () => ScrollAvaloniaRestoreToHome(target, home),
                scrollToTarget: () => ScrollAvaloniaRestoreToTarget(target, home, scope),
                selectTarget: () => ApplyAvaloniaRestoreSelection(target, home, scope),
                log: RevealTrace.Log);

            if (result.Succeeded)
            {
                EndAvaloniaSelectionRestoreState();
                RevealTrace.Log($"Avalonia RestoreLastSelection: attempt={attempt}, DONE " +
                                $"target={DescribeAvaloniaTarget(target)}");
                return;
            }

            if (SelectionRestoreSequence.ShouldRetry(attempt))
            {
                Avalonia.Threading.Dispatcher.UIThread.Post(
                    () => RestoreLastSelectionAttempt(target, attempt + 1),
                    Avalonia.Threading.DispatcherPriority.Background);
                return;
            }

            // Попытки исчерпаны: подробная диагностика (issue #182).
            var row = FindRestoreRow(target, home, scope);
            RevealTrace.Log($"Avalonia RestoreLastSelection: EXHAUSTED attempt={attempt}, " +
                            $"savedId='{_vm.LastSelectedInfobaseId}', " +
                            $"savedGroupPath='{_vm.LastSelectedGroupPath}', " +
                            $"target={DescribeAvaloniaTarget(target)}, home={DescribeAvaloniaLeaf(home)}, " +
                            $"containerRealized={row is not null}, " +
                            $"containerSelected={row?.IsSelected}, " +
                            $"scrollOffset={TreeScroll?.Offset.Y:0.##}");
            EndAvaloniaSelectionRestoreState();
        }

        /// <summary>
        /// Завершает состояние восстановления строки (issue #182/#187) и закрывает область
        /// подавления записи секции выделения.
        /// </summary>
        private void EndAvaloniaSelectionRestoreState()
        {
            _selectionRestorePending = false;
            _selectionRestoreTarget = null;
            _selectionRestoreHome = null;
            _selectionRestoreScope = LastSelectionScope.Auto;
            _selectionRestoreScopeSuppression?.Dispose();
            _selectionRestoreScopeSuppression = null;
        }

        /// <summary>
        /// Контейнер строки нужного вхождения (issue #187): для Pinned — строка с обёрткой
        /// <see cref="PinnedInfobaseItem"/> в узле «Закреплённые», для Home — строка внутри
        /// физической группы, для группы — её контейнер. Общий поиск по данным вернул бы
        /// первое (верхнее) вхождение и «перепрыгнул» в «Закреплённые».
        /// </summary>
        private TreeViewItem? FindRestoreRow(
            object target, GroupNodeViewModel? home, LastSelectionScope scope)
        {
            if (_vm is null || _tree is null)
                return null;

            if (target is not Infobase ib)
                return _tree.ContainerForItem(target);

            if (scope == LastSelectionScope.Pinned && IsInfobaseInPinnedSection(ib))
            {
                // Строка «Закреплённых» ещё не материализована — вернём null, чтобы
                // повторная попытка дождалась раскладки и не выделила домашнюю копию.
                return _tree.FindRowForData(ib, pinnedSection: true);
            }

            if (home is not null)
            {
                var row = _tree.ContainerForItemWithin(home, ib);
                return row is not null && _tree.IsRowWithinHome(row, home) ? row : null;
            }

            return FindFindInListRow(target);
        }

        /// <summary>true, если база видна в узле «Закреплённые» текущего дерева.</summary>
        private bool IsInfobaseInPinnedSection(Infobase infobase)
        {
            if (_vm is null)
                return false;
            foreach (var root in _vm.GroupNodes)
            {
                if (!root.IsVisible || !GroupNodeViewModel.IsPinnedNode(root))
                    continue;
                foreach (var item in root.Infobases)
                {
                    if (ReferenceEquals(item, infobase))
                        return true;
                }
            }
            return false;
        }

        /// <summary>Строка цели действительно выделена: контейнер реализован и подсвечен (issue #182).</summary>
        private bool IsAvaloniaRestoreTargetSelected(
            object target, GroupNodeViewModel? home, LastSelectionScope scope)
        {
            if (_vm is null || _tree is null)
                return false;

            var row = FindRestoreRow(target, home, scope);
            if (row is null || !row.IsSelected)
                return false;

            return target switch
            {
                Infobase ib => ReferenceEquals(_vm.SelectedInfobase, ib),
                GroupNodeViewModel gn => ReferenceEquals(_vm.SelectedGroupNode, gn),
                _ => false
            };
        }

        /// <summary>
        /// Прокручивает список к домашней группе нужного вхождения, чтобы её строки
        /// материализовались (issue #182/#187). Для Pinned это узел «Закреплённые»,
        /// для Home — физическая группа строки.
        /// </summary>
        private bool ScrollAvaloniaRestoreToHome(object target, GroupNodeViewModel? home)
        {
            if (_vm is null || _tree is null)
                return false;

            home ??= RevealPlanner.PlanLeaf(_vm.GroupNodes, target, revealToHome: false);
            if (home is null || _tree.ContainerForItem(home) is not { } homeRow)
                return false;

            homeRow.BringIntoView();
            RevealTrace.Log($"Avalonia RestoreLastSelection: scrolled to home leaf={DescribeAvaloniaLeaf(home)}");
            return true;
        }

        /// <summary>
        /// Прокручивает список к строке цели нужного вхождения (issue #182/#187). Если
        /// контейнера нет (строка ниже/выше вьюпорта), прокрутка выполняется к домашнему
        /// узлу и к самой строке существующим механизмом <c>EnsureDataVisible</c>.
        /// </summary>
        private bool ScrollAvaloniaRestoreToTarget(
            object target, GroupNodeViewModel? home, LastSelectionScope scope)
        {
            if (_vm is null || _tree is null)
                return false;

            if (FindRestoreRow(target, home, scope) is { } row)
            {
                row.BringIntoView();
                return true;
            }

            var effectiveHome = home
                ?? RevealPlanner.PlanLeaf(_vm.GroupNodes, target, revealToHome: false);
            if (effectiveHome is not null && _tree.EnsureDataVisible(target, effectiveHome))
                return true;
            // Для корневой группы домашнего узла нет — ищем в текущем режиме списка.
            return effectiveHome is not null && _tree.EnsureDataVisible(target, null);
        }

        /// <summary>
        /// Устанавливает выделение на контейнер строки нужного вхождения (issue #182/#187)
        /// и синхронизирует модель. Возвращает true, только если контейнер действительно
        /// получил IsSelected.
        /// </summary>
        private bool ApplyAvaloniaRestoreSelection(
            object target, GroupNodeViewModel? home, LastSelectionScope scope)
        {
            if (_vm is null || _tree is null)
                return false;

            var row = FindRestoreRow(target, home, scope);
            if (row is null)
                return false;

            SelectAndReveal(row);
            return row.IsSelected;
        }

        /// <summary>
        /// Возвращает подсветку строки после раскрытия/сворачивания группы (issue #182,
        /// 1.0.1.135) БЕЗ прокрутки и перевода фокуса: позиция списка и курсор в поле
        /// поиска сохраняются, строка уже в видимой области (её контейнер реализован).
        /// </summary>
        private bool ApplyAvaloniaExpansionSelection(
            object target, GroupNodeViewModel? home, LastSelectionScope scope)
        {
            if (_vm is null || _tree is null)
                return false;

            var row = FindRestoreRow(target, home, scope);
            if (row is null)
                return false;

            _tree.SelectionChanged -= OnTreeSelectionChanged;
            try { _tree.SelectRow(row); }
            finally { _tree.SelectionChanged += OnTreeSelectionChanged; }

            return row.IsSelected;
        }

        /// <summary>
        /// Планирует повторное применение выбора по модели после раскрытия/сворачивания
        /// группы (issue #182): контейнеры строк пересоздаются, подсветка может слететь.
        /// <para>
        /// issue #182 (1.0.1.135): окно сохранения выбора открывается здесь и держится до
        /// восстановления подсветки. Раскрытие группы с большим числом элементов
        /// пересоздаёт/перерабатывает контейнеры несколькими проходами раскладки, поэтому
        /// попытки повторяются, а «грязный» флаг подсветки переживает их и возвращает
        /// подсветку на следующем проходе раскладки.
        /// </para>
        /// </summary>
        private void ScheduleSelectionReapply(string reason)
        {
            if (_vm is null || _tree is null)
                return;

            _groupExpansionGuardActive = true;
            _selectionHighlightDirty = true;
            _groupExpansionReapplyAttempt = 0;

            if (_selectionReapplyQueued)
                return;
            _selectionReapplyQueued = true;
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => ReapplySelectionAfterTreeChange(reason),
                Avalonia.Threading.DispatcherPriority.Background);
        }

        /// <summary>
        /// Возвращает подсветку выбранной строки, если модель всё ещё хранит выбор, а
        /// контейнер после пересоздания потерял IsSelected (issue #182).
        /// <para>
        /// Прокрутка здесь не выполняется: раскрытие группы не должно сдвигать список,
        /// позиция прокрутки и активная строка сохраняются. Если контейнер ещё не
        /// реализован, попытка только фиксирует это, а подсветку вернёт следующий
        /// проход раскладки (<see cref="TryReapplySelectionHighlightWhenRealized"/>).
        /// </para>
        /// </summary>
        private void ReapplySelectionAfterTreeChange(string reason)
        {
            _selectionReapplyQueued = false;
            if (_vm is null || _tree is null)
            {
                EndGroupExpansionSelectionGuard();
                return;
            }

            var target = (object?)_vm.SelectedInfobase ?? _vm.SelectedGroupNode;
            if (target is null)
            {
                _selectionHighlightDirty = false;
                EndGroupExpansionSelectionGuard();
                return;
            }

            // issue #187: подсветка возвращается строке той секции, с которой работал
            // пользователь (Pinned/Home), а не первой найденной копии.
            var home = ResolveAvaloniaSelectionHome(target);
            var scope = _vm.SavedSelectionScope;

            var result = SelectionRestoreSequence.RunExpansionReapply(
                _groupExpansionReapplyAttempt,
                DescribeAvaloniaTarget(target),
                isTargetSelected: () => IsAvaloniaRestoreTargetSelected(target, home, scope),
                isTargetRealized: () => FindRestoreRow(target, home, scope) is not null,
                selectTarget: () => ApplyAvaloniaExpansionSelection(target, home, scope),
                log: RevealTrace.Log);

            if (result.Succeeded)
            {
                _selectionHighlightDirty = false;
                EndGroupExpansionSelectionGuard();
                return;
            }

            // Контейнер вне видимой области — прокрутку не трогаем (позиция списка
            // сохраняется). Модель уже защищена, подсветку вернёт материализация строки.
            if (!result.ContainerRealized)
            {
                RevealTrace.Log($"Avalonia ReapplySelection: reason={reason}, " +
                                $"target={DescribeAvaloniaTarget(target)}, container=null (highlight pending)");
                EndGroupExpansionSelectionGuard();
                return;
            }

            if (SelectionRestoreSequence.ShouldRetryExpansionReapply(_groupExpansionReapplyAttempt))
            {
                _groupExpansionReapplyAttempt++;
                _selectionReapplyQueued = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(
                    () => ReapplySelectionAfterTreeChange(reason),
                    Avalonia.Threading.DispatcherPriority.Loaded);
                return;
            }

            RevealTrace.Log($"Avalonia ReapplySelection: reason={reason}, " +
                            $"target={DescribeAvaloniaTarget(target)}, EXHAUSTED attempts={_groupExpansionReapplyAttempt}");
            EndGroupExpansionSelectionGuard();
        }

        /// <summary>
        /// Закрывает «окно сохранения выбора» при раскрытии/сворачивании группы
        /// (issue #182). «Грязный» флаг подсветки НЕ сбрасывается — подсветка может
        /// вернуться на следующем проходе раскладки.
        /// </summary>
        private void EndGroupExpansionSelectionGuard()
        {
            _groupExpansionGuardActive = false;
            _groupExpansionReapplyAttempt = 0;
        }

        /// <summary>
        /// Домашний узел для повторного применения подсветки по сохранённой секции
        /// выделения (issue #187): Home — физическая группа, Pinned — «Закреплённые».
        /// </summary>
        private GroupNodeViewModel? ResolveAvaloniaSelectionHome(object target) =>
            _vm is null
                ? null
                : RevealPlanner.PlanRestoreLeaf(
                    _vm.GroupNodes, target, _vm.SavedSelectionScope);

        /// <summary>Проход раскладки дерева — точка возврата подсветки выбранной строки (issue #182).</summary>
        private void OnTreeLayoutUpdatedForSelection(object? sender, EventArgs e)
            => TryReapplySelectionHighlightWhenRealized();

        /// <summary>Снимает подписку на проходы раскладки при закрытии окна (issue #182).</summary>
        private void DetachTreeSelectionHighlightHandler()
        {
            if (_tree is not null)
                _tree.LayoutUpdated -= OnTreeLayoutUpdatedForSelection;
        }

        /// <summary>
        /// Проход раскладки дерева (issue #182, 1.0.1.135): если после раскрытия группы
        /// подсветка выбранной строки ещё не восстановлена, а её контейнер уже
        /// материализован, возвращаем <c>IsSelected</c> по модели. Прокрутка не
        /// выполняется — позиция списка сохраняется.
        /// </summary>
        private void TryReapplySelectionHighlightWhenRealized()
        {
            if (!_selectionHighlightDirty || _vm is null || _tree is null)
                return;

            var target = (object?)_vm.SelectedInfobase ?? _vm.SelectedGroupNode;
            if (target is null)
            {
                _selectionHighlightDirty = false;
                return;
            }

            var row = FindRestoreRow(
                target, ResolveAvaloniaSelectionHome(target), _vm.SavedSelectionScope);
            if (row is null)
                return; // строка всё ещё вне видимой области — ждём следующий проход

            if (!row.IsSelected)
            {
                _tree.SelectionChanged -= OnTreeSelectionChanged;
                try { _tree.SelectRow(row); }
                finally { _tree.SelectionChanged += OnTreeSelectionChanged; }
            }

            if (row.IsSelected)
            {
                _selectionHighlightDirty = false;
                RevealTrace.Log($"Avalonia ReapplySelection: reason=layout-updated, " +
                                $"target={DescribeAvaloniaTarget(target)}, isSelected=true");
            }
        }
    }
}
#endif
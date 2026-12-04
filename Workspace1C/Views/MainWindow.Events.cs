#if WINDOWS
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.IO;
using MaterialDesignThemes.Wpf;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;
using Point = System.Windows.Point;

namespace Workspace1C
{
    public partial class MainWindow
    {

        /// <summary>
        /// Запускает бесконечное «подпрыгивание» индикатора выгрузки .dt/.cf (стрелка вверх).
        /// </summary>
        private void StartExportIndicatorAnimation()
        {
            if (_exportAnimating || ExportIndicatorBounce is null)
                return;
            _exportAnimating = true;
            _exportBounceAnimation = new DoubleAnimation
            {
                From = 0,
                To = -4,
                Duration = TimeSpan.FromSeconds(0.5),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever
            };
            ExportIndicatorBounce.BeginAnimation(TranslateTransform.YProperty, _exportBounceAnimation);
        }

        /// <summary>
        /// Останавливает анимацию индикатора выгрузки .dt/.cf (по завершении операции).
        /// </summary>
        private void StopExportIndicatorAnimation()
        {
            if (!_exportAnimating)
                return;
            _exportAnimating = false;
            ExportIndicatorBounce?.BeginAnimation(TranslateTransform.YProperty, null);
            if (ExportIndicatorBounce is not null)
                ExportIndicatorBounce.Y = 0;
        }

        /// <summary>
        /// Issue #171: состояние окна, которое нужно подтвердить после появления HWND
        /// и после показа окна (см. <see cref="EnsureSavedWindowState"/>).
        /// </summary>
        private WindowRestoreState _pendingWindowState = WindowRestoreState.None;

        /// <summary>
        /// Issue #188: снимок restore-bounds (размер/позиция до разворота) на момент
        /// перехода окна в <c>Maximized</c>. <c>RestoreBounds</c> после программного
        /// разворота до первого показа мог «загрязниться» maximized-размерами, а снимок
        /// сохраняет нормальный размер, к которому окно вернётся при восстановлении.
        /// </summary>
        private WindowLayoutBounds? _lastRestoreBounds;

        /// <summary>
        /// Issue #188: нужно ли повторно подтвердить <c>Maximized</c> на
        /// <see cref="System.Windows.Threading.DispatcherPriority.ApplicationIdle"/> после
        /// показа окна. Ограничитель рабочей области или пересчёт размещения могли
        /// сбросить состояние в <c>Normal</c> уже после <c>Loaded</c>.
        /// </summary>
        private bool _maximizedReconfirmPending;

        /// <summary>
        /// Восстанавливает сохранённые размер, позицию и состояние окна приложения.
        /// <para>
        /// Issue #171: решение «применять ли сохранённый <c>WindowState</c> и какие границы
        /// восстанавливать» принимает чистая политика
        /// <see cref="WindowStateRestorePolicy"/> (одинаково для WPF и Avalonia). Состояние
        /// применяется ПОСЛЕ границ и дополнительно подтверждается после создания HWND и
        /// после показа окна: при <c>WindowStartupLocation=Manual</c> WPF пересчитывает
        /// размещение окна при показе и мог сбросить развёрнутое состояние в <c>Normal</c> —
        /// окно открывалось «размером как развёрнутое», но не развёрнутым.
        /// </para>
        /// </summary>
        private void ApplySavedWindowLayout()
        {
            // Если запоминание окна отключено — не восстанавливаем положение, размер и состояние.
            if (!_viewModel.RememberWindowLayout)
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
                return;
            }

            var saved = new WindowLayoutBounds(
                _viewModel.SavedWindowWidth,
                _viewModel.SavedWindowHeight,
                _viewModel.SavedWindowLeft,
                _viewModel.SavedWindowTop);
            var plan = WindowStateRestorePolicy.PlanRestore(_viewModel.SavedWindowState);
            // Issue #188: диагностика (no-op без флага CM_WINDOWSTATE) — что именно
            // решено применить и с какими сохранёнными границами.
            WindowStateTrace.Log(
                "applySaved",
                WindowState.ToString(),
                new WindowLayoutBounds(ActualWidth, ActualHeight, Left, Top),
                null,
                IsLoaded,
                $"saved={WindowStateRestorePolicy.ToStateName(plan.State)} applyBounds={plan.ApplyBounds} " +
                $"savedBounds={saved.Width:0.###}x{saved.Height:0.###}@{saved.Left:0.###},{saved.Top:0.###}");

            if (plan.ApplyBounds && WindowStateRestorePolicy.IsValidBounds(saved))
            {
                var width = saved.Width;
                var height = saved.Height;
                // issue #71 (RizvanShikhammatov: скриншот 455×822; 7OH: «Я даже меньше
                // скажу»): восстановленные из профиля размеры НЕ должны сужать окно ниже
                // минимально допустимых — профиль мог сохранить размер из старой версии
                // или с маленького монитора, и окно открывалось «сжатым». Зажимаем
                // восстановленный размер к MinWidth/MinHeight.
                if (double.IsFinite(MinWidth) && MinWidth > 0)
                    width = Math.Max(width, MinWidth);
                if (double.IsFinite(MinHeight) && MinHeight > 0)
                    height = Math.Max(height, MinHeight);

                var left = saved.Left;
                var top = saved.Top;
                if (left == 0 && top == 0)
                {
                    // Если позиция не сохранена — центрируем окно.
                    WindowStartupLocation = WindowStartupLocation.CenterScreen;
                }
                else
                {
                    // Позиция восстановлена — отключаем авторасположение по центру,
                    // иначе WPF переопределит Left/Top при показе окна (в XAML задан CenterScreen).
                    WindowStartupLocation = WindowStartupLocation.Manual;

                    // Определяем монитор, на котором окно было закрыто, по сохранённой позиции.
                    // Это возвращает окно на тот же экран (в т.ч. при нескольких мониторах).
                    var area = SystemParameters.WorkArea;
                    try
                    {
                        var screen = Forms.Screen.FromPoint(
                            new Drawing.Point((int)Math.Round(left), (int)Math.Round(top)));
                        if (screen != null)
                        {
                            var wa = screen.WorkingArea;
                            area = new System.Windows.Rect(wa.Left, wa.Top, wa.Width, wa.Height);
                        }
                    }
                    catch
                    {
                        // Если экран недоступен — используем рабочую область основного монитора.
                        area = SystemParameters.WorkArea;
                    }

                    // Ограничиваем позицию, чтобы окно оставалось видимым на выбранном мониторе.
                    var safeLeft = Math.Max(area.Left, Math.Min(left, area.Right - Math.Min(width, area.Width)));
                    var safeTop = Math.Max(area.Top, Math.Min(top, area.Bottom - Math.Min(height, area.Height)));
                    Left = safeLeft;
                    Top = safeTop;
                }

                Width = width;
                Height = height;
            }
            else
            {
                // Границы не сохранены или невалидны — окно открывается по центру.
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            // Issue #171: состояние — ПОСЛЕ границ. Для Maximized применённые размер и
            // позиция играют роль restore-bounds (размер, к которому окно вернётся при
            // восстановлении), поэтому они не затирают состояние. Свёрнутое состояние
            // не восстанавливается (PlanRestore возвращает None).
            _pendingWindowState = plan.State;

            // Issue #188: сохранённые границы развёрнутого окна — это restore-bounds.
            // Запоминаем их как снимок: если RestoreBounds в процессе показа
            // «загрязнится» maximized-размерами, при закрытии будет использован он.
            _lastRestoreBounds =
                plan.State == WindowRestoreState.Maximized
                && WindowStateRestorePolicy.IsValidBounds(saved)
                    ? saved
                    : null;

            EnsureSavedWindowState(finalAttempt: false);
        }

        /// <summary>
        /// Issue #188: рабочая область текущего монитора в DIP — для проверки, не
        /// являются ли фактические границы окна maximized-размерами. Позиция и размеры
        /// приводятся к DIP, потому что <c>ActualWidth/Left</c> окна заданы в DIP, а
        /// <c>Screen.WorkingArea</c> — в физических пикселях.
        /// </summary>
        private WindowLayoutBounds GetCurrentWorkAreaBounds()
        {
            try
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                var scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

                Forms.Screen? screen = null;
                try
                {
                    var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                    screen = hwnd != IntPtr.Zero
                        ? Forms.Screen.FromHandle(hwnd)
                        : Forms.Screen.FromPoint(new Drawing.Point(
                            (int)Math.Round(Left), (int)Math.Round(Top)));
                }
                catch
                {
                    screen = null;
                }

                if (screen is not null)
                {
                    var wa = screen.WorkingArea;
                    return new WindowLayoutBounds(
                        wa.Width / scaleX, wa.Height / scaleY,
                        wa.Left / scaleX, wa.Top / scaleY);
                }
            }
            catch
            {
                // Рабочая область — вспомогательная информация для политики сохранения.
            }

            var area = SystemParameters.WorkArea;
            return new WindowLayoutBounds(area.Width, area.Height, area.Left, area.Top);
        }

        /// <summary>
        /// Issue #171: подтверждает сохранённое состояние окна после того, как платформа
        /// завершила размещение окна. Вызывается при создании HWND (SourceInitialized) и
        /// на Loaded: к этому моменту окно уже показано, и сброс состояния ограничителем
        /// рабочей области/пересчётом размещения больше не произойдёт.
        /// </summary>
        /// <param name="finalAttempt">
        /// Истина для последней попытки (после показа окна): снимает ожидание восстановления.
        /// </param>
        private void EnsureSavedWindowState(bool finalAttempt)
        {
            var state = _pendingWindowState;
            // Issue #188: фиксируем состояние до/после подтверждения (no-op без флага).
            WindowStateTrace.Log(
                "ensureState",
                WindowState.ToString(),
                new WindowLayoutBounds(ActualWidth, ActualHeight, Left, Top),
                new WindowLayoutBounds(RestoreBounds.Width, RestoreBounds.Height, RestoreBounds.Left, RestoreBounds.Top),
                IsLoaded,
                $"pending={state} final={finalAttempt}");

            if (state == WindowRestoreState.None)
                return;

            try
            {
                if (WindowState != WindowState.Minimized)
                {
                    var target = state == WindowRestoreState.Maximized
                        ? WindowState.Maximized
                        : WindowState.Normal;
                    if (WindowState != target)
                        WindowState = target;
                }
            }
            catch
            {
                // Геометрия окна — вспомогательная возможность: сбой не должен мешать запуску.
            }

            // Issue #188: состояние применено программно — глиф кнопки приводим к нему
            // сразу, не полагаясь на событие StateChanged (оно могло не прийти до показа
            // окна, из-за чего в заголовке оставался 🗖 при развёрнутом окне).
            SyncWindowControlGlyphs();

            if (finalAttempt)
            {
                // Issue #188: после Loaded ограничитель рабочей области/пересчёт
                // размещения может ещё раз сбросить Maximized в Normal (ApplicationIdle
                // наступает позже). Подтверждаем состояние одноразово, не зацикливаясь.
                if (state == WindowRestoreState.Maximized)
                {
                    _maximizedReconfirmPending = true;
                    Dispatcher.BeginInvoke(
                        new Action(ReconfirmMaximizedState),
                        System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                }

                _pendingWindowState = WindowRestoreState.None;
            }
        }

        /// <summary>
        /// Issue #188: одноразовое подтверждение <c>Maximized</c> на ApplicationIdle после
        /// показа окна. Если состояние сбросилось в <c>Normal</c>, разворачиваем снова —
        /// иначе закрытое развёрнутым окно открывалось бы «размером как развёрнутое»,
        /// но в <c>Normal</c>.
        /// </summary>
        private void ReconfirmMaximizedState()
        {
            if (!_maximizedReconfirmPending)
                return;
            _maximizedReconfirmPending = false;

            try
            {
                // Issue #188: решение принимает чистая политика. Совпадение фактических
                // границ с рабочей областью подтверждает сценарий «окно выглядит
                // развёрнутым, но WindowState == Normal»; потеря сохранённого Maximized
                // возвращается и тогда, когда применены restore-bounds (окно меньше
                // рабочей области). Свёрнутое окно не трогаем.
                var actual = new WindowLayoutBounds(ActualWidth, ActualHeight, Left, Top);
                var boundsMatchWorkArea = WindowStateRestorePolicy.IsMaximizedSizedBounds(
                    actual, GetCurrentWorkAreaBounds(), tolerance: 2);

                if (WindowStateRestorePolicy.ShouldReapplyMaximizedAfterStartup(
                        _viewModel?.SavedWindowState,
                        WindowState.ToString(),
                        boundsMatchWorkArea))
                {
                    WindowStateTrace.Log(
                        "reconfirmMaximized",
                        WindowState.ToString(),
                        actual,
                        new WindowLayoutBounds(
                            RestoreBounds.Width, RestoreBounds.Height,
                            RestoreBounds.Left, RestoreBounds.Top),
                        IsLoaded,
                        $"restoreLostMaximized boundsMatch={boundsMatchWorkArea}");
                    WindowState = WindowState.Maximized;
                }
            }
            catch
            {
                // Геометрия окна — вспомогательная возможность: сбой не должен мешать запуску.
            }

            // Issue #188: после подтверждения Maximized рисуем 🗗 даже если событие
            // StateChanged не пришло (повторная установка того же состояния его не будит).
            SyncWindowControlGlyphs();
        }

        /// <summary>
        /// Сохраняет размер, позицию и состояние окна приложения при закрытии.
        /// При включённой опции «Закрывать в трей» скрывает окно вместо выхода.
        /// </summary>
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Защита от NRE при аварийном закрытии, если окно не было полностью
            // сконструировано (например, сбой в конструкторе): состояние сохранять
            // нечем, просто передаём управление базовой реализации.
            if (_viewModel == null)
            {
                base.OnClosing(e);
                return;
            }

            // Гарантированно сохраняем все настройки (включая компактный режим) при закрытии,
            // даже если переключатель не был задействован через сеттер.
            // issue #182: сначала сбрасываем отложенное (debounce) сохранение — иначе
            // последняя выбранная строка могла ещё не попасть в settings.json.
            _viewModel.FlushPendingSettingsSave();

            if (!_viewModel.RememberWindowLayout)
            {
                // Если запоминание окна отключено — сбрасываем сохранённый макет,
                // чтобы при следующем запуске окно не открывалось в старом месте/размере.
                _viewModel.SaveWindowLayout(0, 0, 0, 0, string.Empty);
            }
            else
            {
                // Issue #188: диагностика перед сохранением (no-op без флага).
                WindowStateTrace.Log(
                    "closing",
                    WindowState.ToString(),
                    new WindowLayoutBounds(ActualWidth, ActualHeight, Left, Top),
                    new WindowLayoutBounds(RestoreBounds.Width, RestoreBounds.Height, RestoreBounds.Left, RestoreBounds.Top),
                    IsLoaded,
                    "beforeSave");

                // Issue #171: что сохранять — решает чистая политика (одинаково с Avalonia).
                // Свёрнутое окно макет не перезаписывает; обычное сохраняется фактическими
                // размерами; развёрнутое — состоянием Maximized с restore-bounds, а если
                // restore-bounds недоступны (окно развёрнуто с самого старта) — ранее
                // сохранёнными границами. Раньше невалидные границы отменяли сохранение
                // целиком, и на диск оставалось прежнее состояние Normal — из-за этого
                // окно открывалось «размером как развёрнутое, но в состоянии Normal».
                // Width/Height равны NaN, пока размер окна не задан явно (например, на
                // первом запуске нового профиля), а NaN/бесконечность не сериализуются
                // в JSON и роняли сохранение настроек — политика такие значения отбрасывает.
                var savePlan = WindowStateRestorePolicy.PlanSave(
                    WindowState.ToString(),
                    new WindowLayoutBounds(ActualWidth, ActualHeight, Left, Top),
                    new WindowLayoutBounds(
                        RestoreBounds.Width, RestoreBounds.Height,
                        RestoreBounds.Left, RestoreBounds.Top),
                    new WindowLayoutBounds(
                        _viewModel.SavedWindowWidth, _viewModel.SavedWindowHeight,
                        _viewModel.SavedWindowLeft, _viewModel.SavedWindowTop),
                    // Issue #188: снимок restore-bounds, рабочая область и минимальные
                    // размеры — чтобы при Normal с maximized-размерами сохранить
                    // нормальный размер, а не «развёрнутый».
                    _lastRestoreBounds,
                    GetCurrentWorkAreaBounds(),
                    tolerance: 2,
                    minWidth: MinWidth,
                    minHeight: MinHeight);

                // Issue #188: результат решения политики сохранения (no-op без флага).
                WindowStateTrace.Log(
                    "closingPlan",
                    WindowState.ToString(),
                    null,
                    null,
                    IsLoaded,
                    $"save={savePlan.Save} state={WindowStateRestorePolicy.ToStateName(savePlan.State)} " +
                    $"boundsValid={savePlan.BoundsValid}");

                if (savePlan.Save)
                {
                    // Нет валидных границ — пишем нули («размер не сохранён»), но состояние
                    // фиксируем всегда: именно его потеря и была причиной дефекта.
                    var bounds = savePlan.BoundsValid ? savePlan.Bounds : default;
                    _viewModel.SaveWindowLayout(
                        bounds.Width, bounds.Height, bounds.Left, bounds.Top,
                        WindowStateRestorePolicy.ToStateName(savePlan.State));
                }
            }

            if (!_forceClose && _viewModel.CloseToTray)
            {
                e.Cancel = true;
                Hide();
                if (_trayIcon != null)
                    _trayIcon.Visible = true;
                return;
            }

            // Останавливаем автоматическую синхронизацию при закрытии окна.
            _viewModel.StopAutoSync();
            DisposeTrayIcon();

            // Отписываемся от события смены языка, чтобы не держать ссылку на окно
            // (избегаем утечки памяти после полного закрытия приложения).
            LocalizationManager.Instance.LanguageChanged -= OnLanguageChanged;
            // Отписываем ViewModel от события смены языка, чтобы не осталось дублирующей
            // подписки (VM живёт весь срок приложения, но отписка защищает от утечек).
            _viewModel.UnsubscribeLanguageChanged();

            base.OnClosing(e);
        }

        /// <summary>
        /// Обработчик кнопки «Выход» в правой панели.
        /// Всегда полностью завершает работу приложения, игнорируя настройку
        /// «Закрывать в трей» (в отличие от обычного закрытия окна).
        /// </summary>
        private void OnExitApplicationClick(object sender, RoutedEventArgs e)
        {
            _forceClose = true;
            Close();
        }

        private void OnToggleTheme_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.ToggleTheme();
            UpdateThemeButton();
        }

        /// <summary>Переключатель компактного режима на верхней панели: применяет сразу и сохраняет.</summary>
        private void OnCompactMode_Toggled(object sender, RoutedEventArgs e)
        {
            // Навигация 1.0.1.99: переключатель компактного режима перенесён
            // в «Ещё» → «Блокировка» → «Компактный режим».
            if (_viewModel is null)
                return;
            _viewModel.ApplyCompactMode(!_viewModel.CompactMode);
        }

        /// <summary>
        /// Счёт событий коллекций дерева (FlatItems/GroupNodes) для диагностики переключения
        /// вкладок (issue #21, CM_TREESWITCH): ReplaceItemWise порождает поштучные Add/Remove,
        /// полная замена — Reset. По collAdd/collRemove видно масштаб «шквала» событий
        /// при переходе «Все»(600)↔«Недавние»(10), а по collReset — уход в полный Reset.
        /// </summary>
        private void OnTreeCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add: _treeCollAddCount++; break;
                case NotifyCollectionChangedAction.Remove: _treeCollRemoveCount++; break;
                case NotifyCollectionChangedAction.Reset: _treeCollResetCount++; break;
            }
        }

        /// <summary>
        /// Реакция на изменение компактного режима в модели: пересчитывает выравнивание
        /// колонок заголовка списка баз (см. <see cref="AlignHeaderToData"/>), т.к. компактный
        /// режим масштабирует отступы/шрифты и меняет положение данных относительно заголовков.
        /// Вызов откладывается, чтобы выполняться после применения раскладки компактного режима.
        /// </summary>
        private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.CompactMode))
            {
                QueueHeaderAlign();
                // Issue #130: в компактном режиме линии сетки чуть контрастнее.
                RefreshGridLines();
                // Issue #194 (1.0.1.147): ThemeManager.ApplyCompact (и, значит,
                // ThemeManager.IsCompactMode) выполняется ПОСЛЕ установки свойства
                // CompactMode, поэтому пересчёт геометрии кнопок шапки из политики
                // откладываем до Loaded-приоритета — к этому моменту IsCompactMode уже
                // актуален.
                Dispatcher.BeginInvoke(new Action(ApplyTitleBarButtonMetrics),
                    System.Windows.Threading.DispatcherPriority.Loaded);
            }
            else if (e.PropertyName == nameof(MainViewModel.SearchText))
            {
                // Изменение текста поиска/очистка через крестик приводит к пересборке дерева
                // (плоский список <-> группы), при которой меняется глубина первой видимой
                // базы. Чтобы компенсатор заголовка не оставался в значении от предыдущего
                // состояния, ставим выравнивание в очередь; окончательную коррекцию выполняет
                // пересчёт по мере материализации новых строк (issue #214).
                QueueHeaderAlign();
            }
            else if (e.PropertyName == nameof(MainViewModel.ColumnOrderKeys))
            {
                // Пользователь поменял порядок колонок в настройках: пересобираем
                // заголовок и все уже созданные строки баз.
                Dispatcher.BeginInvoke(new Action(ApplyColumnOrder), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            else if (e.PropertyName == nameof(MainViewModel.SavedTheme))
            {
                // Issue #130: смена темы заменяет ресурс BorderBrushColor. Линии сетки
                // перерисовываем ПОСЛЕ применения ресурсов темы — иначе они остаются
                // с кистью, захваченной до переключения (после тёмной темы — чёрные,
                // лечилось только повторным переключением тёмной темы и компактности).
                RefreshGridLinesAfterThemeChange();
            }
            else if (e.PropertyName == nameof(MainViewModel.ShowTags))
            {
                Dispatcher.BeginInvoke(new Action(RefreshTagRowVisibility), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        // Признак того, что перерисовка линий сетки после смены темы уже стоит
        // в очереди диспетчера (issue #130): тема может уведомить несколькими
        // событиями подряд (вариант темы, полноценная тема, предпросмотр).
        private bool _gridLinesThemeRefreshQueued;

        /// <summary>
        /// Перерисовка линий сетки после смены темы (issue #130). Ресурс
        /// <c>BorderBrushColor</c> заменяется при применении темы, поэтому линии
        /// пересоздаются уже с новой кистью. Выполняется отложенно на
        /// <see cref="System.Windows.Threading.DispatcherPriority.Loaded"/>, когда
        /// ресурсы темы гарантированно применены, — по образцу
        /// <see cref="QueueHeaderAlign"/> и <see cref="ApplyColumnOrder"/>.
        /// Без этого после переключения тёмной темы линии оставались чёрными до
        /// повторного переключения тумблеров темы и компактности.
        /// </summary>
        private void RefreshGridLinesAfterThemeChange()
        {
            if (_gridLinesThemeRefreshQueued)
                return;
            _gridLinesThemeRefreshQueued = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _gridLinesThemeRefreshQueued = false;
                RefreshGridLines();
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>
        /// Выравнивает колонки заголовка по фактическому положению колонки «Название»
        /// первой видимой базы в списке. Это необходимо, потому что при группировке
        /// базы смещаются вправо отступами вложенности дерева, и фиксированный сдвиг
        /// заголовка (рассчитанный для баз верхнего уровня) перестаёт совпадать с данными.
        /// </summary>
        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            // Issue #188: окно показано — фиксируем фактическую геометрию (no-op без флага).
            WindowStateTrace.Log(
                "loaded",
                WindowState.ToString(),
                new WindowLayoutBounds(ActualWidth, ActualHeight, Left, Top),
                new WindowLayoutBounds(RestoreBounds.Width, RestoreBounds.Height, RestoreBounds.Left, RestoreBounds.Top),
                IsLoaded);

            // Единый горизонтальный промежуток между кнопками шапки (issue #179,
            // уточнение 7OH 1.0.1.136): та же метрика, что у дочерних окон.
            // WPF StackPanel не имеет Spacing, поэтому зазор задаётся Margin'ом.
            if (FindName("TitleBarButtonsPanel") is System.Windows.Controls.Panel titleButtons)
                WindowChromeHelper.ApplyWindowButtonSpacing(
                    titleButtons, Themes.ThemeManager.IsCompactMode);

            // Issue #171: окно уже показано — окончательно подтверждаем сохранённое
            // состояние (Maximized/Normal), чтобы ограничитель рабочей области или
            // пересчёт размещения не оставили окно «размером как развёрнутое» в Normal.
            EnsureSavedWindowState(finalAttempt: true);
            // Issue #188: Loaded — последняя гарантированная точка, когда разметка
            // заголовка уже готова: синхронизируем нарисованный глиф с состоянием.
            SyncWindowControlGlyphs();

            AttachTreeScrollHandler();
            // Внешний общий ScrollViewer и вынесенная вертикальная полоса (issue #309):
            // подписки на изменение вьюпорта/значения и отступ полосы под заголовком.
            AttachListScrollHandler();

            // Issue #130: единый слой вертикальных линий зависит от высоты области
            // списка и масштаба DPI. Пересчитываем его после изменения размеров и
            // при смене DPI: толщина линии — один физический пиксель (1 / dpiScale),
            // иначе на 125/150 % линия занимает две колонки пикселей.
            if (ListContentGrid is not null)
                ListContentGrid.SizeChanged += (_, _) => RefreshGridLinesOverlay();
            DpiChanged += (_, _) => RefreshGridLines();

            if (MainTree is not null)
            {
                MainTree.Loaded += (_, __) => AttachTreeScrollHandler();
                // Изменение области списка (например, появление/исчезновение полосы прокрутки
                // или смещение после клика в поле поиска) сдвигает колонки строк относительно
                // заголовка — пересчитываем выравнивание (issue #214).
                // Изменение области списка (появление/исчезновение полосы прокрутки, сдвиг
                // после клика в поле поиска) сдвигает колонки строк относительно заголовка —
                // пересчитываем выравнивание за ОДИН проход (issue #214). Стабилизирующий
                // цикл QueueHeaderAlign здесь не запускаем: при пересборке дерева SizeChanged
                // срабатывает и от пересоздания контейнеров, и вторая стабилизация на каждое
                // переключение вкладки давала лишний пересчёт колонок (CM_COLUMNS, issue #21).
                // Счётчик событий — диагностика переключения вкладок (issue #21, Этап E;
                // CM_TREESWITCH): сколько раз дерево меняло размер за смену вкладки.
                MainTree.SizeChanged += (_, _) =>
                {
                    _treeSizeChangedCount++;
                    AlignHeaderToData();
                };
            }

            AlignHeaderToData();
            // Пересчёт минимальной ширины списка выполняется отдельно от выравнивания:
            // AlignHeaderToData выходит раньше, если первая строка дерева ещё не
            // материализована, а полоса обязана соответствовать сохранённым колонкам
            // уже с первой раскладки (issue #309).
            UpdateTreeMinWidth();
            // Повторное выравнивание после завершения первичной компоновки: стабилизирующий
            // цикл на ApplicationIdle добирает строки, которые виртуализация создаёт уже после
            // этого события (см. QueueHeaderAlign).
            QueueHeaderAlign();

            // Применяем сохранённый пользователем порядок колонок списка баз.
            Dispatcher.BeginInvoke(new Action(ApplyColumnOrder), System.Windows.Threading.DispatcherPriority.Loaded);

            // Применяем сохранённый компактный режим при старте. Делаем это здесь, на
            // событии Loaded, когда визуальное дерево окна уже построено (ApplyCompact
            // обходит его через VisualTreeHelper; до показа дерево пустое и масштабирование
            // не срабатывает). После применения пересчитываем выравнивание колонок заголовка.
            if (_viewModel.CompactMode)
            {
                ThemeManager.ApplyCompact(true);
                QueueHeaderAlign();
            }

            // Issue #194 (1.0.1.147): после применения компактного режима пересчитываем
            // геометрию кнопок шапки из общей политики — она не зависит от того, заменён
            // ли Style кнопок (UpdateTitleBarAppearance), поэтому компактные метрики
            // больше не теряются.
            ApplyTitleBarButtonMetrics();

            // Финальная стабилизация после полной материализации строк дерева: ApplicationIdle
            // (и повторные проходы стабилизирующего цикла) гарантируют, что строки уже
            // реализованы и замер выравнивания корректен (тот же приём, что в
            // RevealAndSelectAfterRebuild), а не зафиксирован в промежуточном значении (issue #214).
            QueueHeaderAlign();

            // Запускаем автоматическую синхронизацию с файлом ibases.v8i.
            _viewModel.StartAutoSync();

            // Монитор запущенных баз (индикатор «зелёная точка»): первый опрос
            // сразу, далее раз в 10 секунд, пока окно открыто.
            _viewModel.StartRunningBasesMonitor();

            // Общие списки баз отдела (1.0.0.69): синхронизация при запуске и по интервалу.
            _viewModel.StartSharedListsAutoSync();
        }

        /// <summary>
        /// Пересчитывает выравнивание заголовка при переключении режима группировки,
        /// когда дерево перестраивается и меняется глубина вложенности баз.
        /// </summary>
        private void OnGroupByToggle_Click(object sender, RoutedEventArgs e)
        {
            QueueHeaderAlign();
        }

        /// <summary>
        /// Верхняя кнопка «теги»: помимо переключения панели быстрого отбора тегов
        /// (привязка ShowTagFilterPanel) синхронно управляет и тегами в списке баз.
        /// При выключении запоминает текущее состояние нижней кнопки тегов, а при
        /// повторном включении восстанавливает его (не включает нижнюю кнопку принудительно).
        /// </summary>
        private void OnTopTagsToggle_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton toggle || DataContext is not MainViewModel vm)
                return;

            if (toggle.IsChecked == true)
            {
                // Включение: возвращаем нижней кнопке состояние, которое было до выключения
                // верхней кнопкой (либо оставляем текущее, если ранее не выключали).
                if (_savedTagsStateBeforeTopOff is bool saved)
                    vm.ShowTags = saved;
                _savedTagsStateBeforeTopOff = null;
            }
            else
            {
                // Выключение: запоминаем состояние нижней кнопки и выключаем теги в списке.
                _savedTagsStateBeforeTopOff = vm.ShowTags;
                vm.ShowTags = false;
            }
        }

        /// <summary>
        /// Открывает выпадающее меню выбора типа клиента при нажатии на стрелку
        /// кнопки запуска 1С:Предприятие.
        /// </summary>
        private void OnLaunchSplitButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.ContextMenu is null)
                return;

            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;

            // Открываем меню отложенно, чтобы клик по кнопке не закрыл его сразу.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                button.ContextMenu.IsOpen = true;
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void OnInfobaseTree_PreviewMouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Двойной клик по группе сворачивает/разворачивает её в зависимости от текущего состояния.
            // Двойной клик по ячейке «Версия платформы» — выбор версии без полного окна свойств.
            // Двойной клик по базе по-прежнему запускает 1С.
            var source = e.OriginalSource as DependencyObject;

            if (source is FrameworkElement fe
                && string.Equals(fe.Tag as string, "PlatformVersion", StringComparison.Ordinal)
                && fe.DataContext is Infobase versionIb)
            {
                OpenPlatformVersionPicker(versionIb);
                e.Handled = true;
                return;
            }

            // Клик по дочернему Run/тексту внутри TextBlock с Tag
            var tagged = source is null ? null : FindAncestorWithTag(source, "PlatformVersion");
            if (tagged?.DataContext is Infobase versionIb2)
            {
                OpenPlatformVersionPicker(versionIb2);
                e.Handled = true;
                return;
            }

            // Двойной клик по пустой области колонки «Версия платформы» (issue #250):
            // выбор версии должен срабатывать по всей ширине колонки, а не только по надписи.
            if (source is not null)
            {
                var rowGrid = FindAncestorByName(source, "InfobaseRowGrid");
                if (rowGrid is System.Windows.Controls.Grid ibGrid && ibGrid.DataContext is Infobase rowIb)
                {
                    // Колонку платформы определяем динамически по элементу с Tag="PlatformVersion":
                    // ReorderGridColumns переупорядочивает колонки по настройкам и смещает детей
                    // через Grid.SetColumn, поэтому фиксированный индекс (старый баг) не совпадал
                    // с фактическим положением колонки на экране и двойной клик не срабатывал.
                    var platformCol = FindDescendantWithTag(ibGrid, "PlatformVersion")?
                        .GetValue(System.Windows.Controls.Grid.ColumnProperty);
                    if (platformCol is int pc)
                    {
                        var pos = e.GetPosition(ibGrid);
                        if (GetColumnIndexAt(ibGrid, pos.X) == pc)
                        {
                            OpenPlatformVersionPicker(rowIb);
                            e.Handled = true;
                            return;
                        }
                    }
                }
            }

            // Issue #355: двойной клик по колонкам «Конфигурация»/«№ релиза» открывает
            // свойства базы сразу на вкладке «Платформа» (без запуска 1С).
            if (TryOpenPropertiesFromConfigurationColumn(source, e))
            {
                e.Handled = true;
                return;
            }

            var treeViewItem = source is null ? null : FindAncestor<TreeViewItem>(source);
            if (treeViewItem?.DataContext is GroupNodeViewModel groupNode && groupNode.Group is not null)
            {
                _viewModel.ToggleGroupExpandedCommand.Execute(groupNode);
                return;
            }

            // Двойной клик по базе выполняет настроенное действие (функция №28 StartManager):
            // «1С:Предприятие», «Конфигуратор» или «Ничего». Индивидуальное значение ИБ
            // переопределяет глобальную настройку (см. MainViewModel.ResolveDoubleClickAction).
            // Та же логика используется клавишей Enter (issue #328).
            ActivateInfobaseByDoubleClickAction(_viewModel.SelectedInfobase);
        }

        /// <summary>
        /// Issue #120: выбор окна при нескольких запущенных экземплярах
        /// 1С:Предприятия — контекстное меню у строки (двойной щелчок при
        /// запущенном Предприятии); переход к выбранному окну.
        /// <para>
        /// Issue #120 (v1.0.1.55, 7OH): меню открывается У МЕСТА двойного щелчка
        /// (<see cref="PlacementMode.MousePoint"/> — раньше Placement=Bottom уводило
        /// меню «фиг знает куда» за пределы окна) и в стиле текущей темы
        /// (ModernContextMenu, как у всех контекстных меню программы).
        /// </para>
        /// </summary>
        private void OpenRunningWindowPicker(FrameworkElement placementTarget,
            System.Collections.Generic.IReadOnlyList<RunningWindowInfo> windows)
        {
            try
            {
                var menu = new ContextMenu
                {
                    Style = FindResource("ModernContextMenu") as Style
                };
                foreach (var window in windows)
                {
                    var captured = window;
                    var item = new MenuItem
                    {
                        Header = RunningWindowPlanner.FormatWindowTitle(captured)
                    };
                    item.Click += (_, _) => _viewModel.ActivateWindowByHandle(captured.Handle);
                    menu.Items.Add(item);
                }

                menu.PlacementTarget = placementTarget;
                menu.Placement = PlacementMode.MousePoint;
                menu.IsOpen = true;
            }
            catch
            {
                // Показ меню выбора не должен ломать интерфейс.
            }
        }

        /// <summary>
        /// Выполняет «двойной клик» по базе (issue #328): действие по настройке
        /// (функция №28 StartManager) — «1С:Предприятие», «Конфигуратор» или
        /// «Ничего». Общая точка для двойного клика мышью и клавиши Enter.
        /// </summary>
        private void ActivateInfobaseByDoubleClickAction(Infobase? infobase)
        {
            if (infobase is null)
                return;

            // Отбор «Только запущенные» / вкладка «Запущенные» (issue #339): двойной
            // клик/Enter активируют окно уже запущенной базы. Issue #120 (v1.0.1.55,
            // 7OH): при нескольких запущенных приложениях базы (Предприятие и/или
            // Конфигуратор) — предлагается выбор окна, а не активация «по очереди».
            // Issue #153: флаг принадлежит КОНКРЕТНОЙ записи — у второй записи с тем же
            // подключением, но другой учётной записью, он не выставлен, поэтому клик
            // уходит в обычный запуск под её учётными данными.
            if (_viewModel.IsListModeRunning && infobase.IsRunning)
            {
                ActivateAllWindowsOrNothing(infobase, nothingAction: false);
                return;
            }

            var dblAction = _viewModel.ResolveDoubleClickAction(infobase);

            // Issue #120 (v1.0.1.55, 7OH): при действии «Ничего», если база сейчас
            // запущена (Предприятие и/или Конфигуратор), двойной щелчок предлагает
            // выбор окна. Issue #120 (v1.0.1.58, RafaIS): меню выбора — только при
            // отключённой колонке «Действия»; при включённой колонке двойной клик
            // с «Ничего» ничего не делает (не путает — запуск кнопками).
            if (dblAction == Workspace1C.Models.DoubleClickAction.None)
            {
                if (infobase.IsRunning)
                    ActivateAllWindowsOrNothing(infobase, nothingAction: true);
                return;
            }

            // Issue #120 (v1.0.1.55): действие «Активировать окно» — переход к
            // открытому окну Предприятия/Конфигуратора (одно — напрямую, несколько —
            // выбор окна; окон нет — ничего). Меню выбора — только при отключённой
            // колонке «Действия» (issue #120 v1.0.1.58, RafaIS).
            if (dblAction == Workspace1C.Models.DoubleClickAction.ActivateWindow)
            {
                ActivateAllWindowsOrNothing(infobase, nothingAction: false);
                return;
            }

            if (dblAction == Workspace1C.Models.DoubleClickAction.Configurator
                && _viewModel.LaunchConfiguratorCommand.CanExecute(null))
            {
                // Issue #120: запуск Конфигуратора сам активирует открытое окно
                // (MainViewModel.LaunchCoreAsync → TryActivateConfiguratorWindow) —
                // при запущенном Конфигураторе новая сессия не открывается.
                _viewModel.LaunchConfiguratorCommand.Execute(null);
            }
            else if (_viewModel.LaunchEnterpriseCommand.CanExecute(null))
            {
                // Issue #120 (v1.0.1.54): при запущенном Предприятии двойной щелчок
                // сначала активирует уже открытое окно; новый экземпляр запускается
                // только если запущенного нет (окна не найдены).
                if (infobase.IsEnterpriseRunning)
                {
                    ActivateRunningEnterpriseOrLaunch(infobase);
                    return;
                }
                _viewModel.LaunchEnterpriseCommand.Execute(null);
            }
        }

        /// <summary>
        /// Issue #120 (v1.0.1.55): двойной щелчок при действии «Ничего»/«Активировать
        /// окно» (и двойной клик на вкладке «Запущенные», 7OH): перечисляются ВСЕ
        /// открытые окна базы — и Предприятие, и Конфигуратор. Одно окно активируется
        /// напрямую, несколько — меню выбора у курсора («Предприятие/Конфигуратор +
        /// время запуска»), окон нет — ничего не происходит (действие «Ничего»).
        /// Перечисление окон идёт вне UI-потока.
        /// </summary>
        private void ActivateAllWindowsOrNothing(Infobase infobase, bool nothingAction)
        {
            // Issue #153: активация окна допустима только для запущенной записи.
            // Иначе у второй записи с тем же подключением (другая учётная запись)
            // действие «Активировать окно» поднимало бы чужое окно вместо запуска.
            if (!infobase.IsRunning)
                return;

            // Issue #120 (v1.0.1.58, RafaIS): правило показа меню выбора окна —
            // только при отключённой колонке «Действия» (см. PlanAllWindowsDoubleClick);
            // «Ничего» при включённой колонке — ничего, «Активировать окно»/вкладка
            // «Запущенные» — первое окно.
            var showActionsColumn = _viewModel.ShowActionsColumn;
            System.Threading.Tasks.Task.Run(() => _viewModel.GetRunningWindowsSafeAll(infobase))
                .ContinueWith(t =>
                {
                    var windows = t.Result;
                    switch (RunningWindowPlanner.PlanAllWindowsDoubleClick(
                                windows.Count, showActionsColumn, nothingAction))
                    {
                        case RunningWindowAction.ActivateSingle:
                            _viewModel.ActivateWindowByHandle(windows[0].Handle);
                            break;
                        case RunningWindowAction.ShowPicker:
                            OpenRunningWindowPicker(this, windows);
                            break;
                    }
                }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>
        /// Issue #120 (v1.0.1.54): двойной щелчок при запущенном Предприятии —
        /// активация открытого окна вместо запуска нового экземпляра. Одно окно —
        /// активируется напрямую; несколько — меню выбора; окон нет (флаг монитора
        /// устарел, matcher процессов не распознал клиент, WMI недоступен) —
        /// fallback на обычный запуск + запись в журнал (диагностика «клик не
        /// работает»). Перечисление окон идёт через обход процессов — вне UI-потока.
        /// </summary>
        private void ActivateRunningEnterpriseOrLaunch(Infobase infobase)
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                var windows = _viewModel.GetRunningWindowsSafe(infobase, RunningKind.Enterprise);
                if (windows.Count == 0)
                    _viewModel.LogRunningWindowMiss(infobase, RunningKind.Enterprise);
                return windows;
            })
            .ContinueWith(t =>
            {
                var windows = t.Result;
                // Issue #120 (v1.0.1.58, RafaIS): меню выбора окна при двойном щелчке —
                // только при отключённой колонке «Действия»; при включённой — первое окно.
                switch (RunningWindowPlanner.PlanEnterpriseDoubleClick(
                            windows.Count, _viewModel.ShowActionsColumn))
                {
                    case RunningWindowAction.ActivateSingle:
                        _viewModel.ActivateWindowByHandle(windows[0].Handle);
                        break;
                    case RunningWindowAction.ShowPicker:
                        OpenRunningWindowPicker(this, windows);
                        break;
                    default:
                        _viewModel.LaunchEnterpriseCommand.Execute(null);
                        break;
                }
            }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>
        /// Issue #355: распознаёт двойной клик по колонкам «Конфигурация»/«№ релиза»
        /// строки базы и открывает окно свойств сразу на вкладке «Платформа».
        /// Возвращает <c>true</c>, если клик попал в одну из конфигурационных колонок.
        /// </summary>
        private bool TryOpenPropertiesFromConfigurationColumn(DependencyObject? source, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (source is null)
                return false;

            // 1) Клик по ячейке с Tag="Configuration"/"ConfigurationVersion" (или по её потомку).
            foreach (var tag in new[] { "Configuration", "ConfigurationVersion" })
            {
                if (FindAncestorWithTag(source, tag)?.DataContext is Infobase tagged)
                {
                    OpenPropertiesOnPlatformTab(tagged);
                    return true;
                }
            }

            // 2) Клик по пустой области колонки (issue #250-подход): колонку определяем
            //    по позиции курсора и сравниваем с колонкой элемента-эталона с Tag.
            //    ReorderGridColumns смещает детей через Grid.SetColumn, поэтому
            //    фиксированные индексы не совпадают с фактическим положением на экране.
            var rowGrid = FindAncestorByName(source, "InfobaseRowGrid");
            if (rowGrid is System.Windows.Controls.Grid ibGrid && ibGrid.DataContext is Infobase rowIb)
            {
                var pos = e.GetPosition(ibGrid);
                var col = GetColumnIndexAt(ibGrid, pos.X);
                foreach (var tag in new[] { "Configuration", "ConfigurationVersion" })
                {
                    var reference = FindDescendantWithTag(ibGrid, tag);
                    if (reference?.GetValue(System.Windows.Controls.Grid.ColumnProperty) is int c && c == col)
                    {
                        OpenPropertiesOnPlatformTab(rowIb);
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Issue #355: открывает окно свойств базы сразу на вкладке «Платформа».
        /// Общая точка для двойного клика по колонкам «Конфигурация»/«№ релиза».
        /// </summary>
        private void OpenPropertiesOnPlatformTab(Infobase infobase)
        {
            _viewModel.SelectedInfobase = infobase;
            _viewModel.OpenPropertiesOnPlatformTab(infobase);
        }

        private static FrameworkElement? FindAncestorWithTag(DependencyObject? current, string tag)
        {
            while (current is not null)
            {
                if (current is FrameworkElement fe && string.Equals(fe.Tag as string, tag, StringComparison.Ordinal))
                    return fe;
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        /// <summary>Индекс колонки «Версия платформы» в сетке строки базы <c>InfobaseRowGrid</c>.</summary>
        private const int PlatformVersionColumnIndex = 5;

        /// <summary>Поднимается по визуальному дереву и возвращает элемент с заданным именем.</summary>
        private static FrameworkElement? FindAncestorByName(DependencyObject? current, string name)
        {
            while (current is not null)
            {
                if (current is FrameworkElement fe && string.Equals(fe.Name, name, StringComparison.Ordinal))
                    return fe;
                current = System.Windows.Media.VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        /// <summary>Ищет первого потомка с заданным тегом в визуальном поддереве (в глубину).</summary>
        private static FrameworkElement? FindDescendantWithTag(DependencyObject root, string tag)
        {
            var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
                if (child is FrameworkElement fe && string.Equals(fe.Tag as string, tag, StringComparison.Ordinal))
                    return fe;
                var found = FindDescendantWithTag(child, tag);
                if (found is not null)
                    return found;
            }
            return null;
        }

        /// <summary>Возвращает индекс колонки сетки, в которую попадает координата <paramref name="x"/>.</summary>
        private static int GetColumnIndexAt(System.Windows.Controls.Grid grid, double x)
        {
            double offset = 0;
            for (var i = 0; i < grid.ColumnDefinitions.Count; i++)
            {
                var w = grid.ColumnDefinitions[i].ActualWidth;
                if (x < offset + w)
                    return i;
                offset += w;
            }
            return grid.ColumnDefinitions.Count - 1;
        }

        private void OpenPlatformVersionPicker(Infobase ib)
        {
            _viewModel.SelectedInfobase = ib;
            var dialog = new PlatformVersionPickerWindow(_viewModel.InstalledPlatformVersions, ib.PlatformVersion)
            {
                Owner = this
            };
            if (dialog.ShowDialog() != true)
                return;

            var selected = dialog.Result?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(selected))
                return;

            // Разбираем выбранный вариант: суффикс разрядности «(32)/(64)» выносим
            // в отдельное поле Architecture, а в PlatformVersion сохраняем чистую версию.
            PlatformVersionService.ParseVariant(selected, out var cleanVersion, out var arch);
            var newVersion = string.IsNullOrWhiteSpace(cleanVersion) ? selected : cleanVersion;
            var versionChanged = !string.Equals(ib.PlatformVersion, newVersion, StringComparison.Ordinal);
            // Раньше здесь был ранний return при совпадении версии — из-за этого
            // нельзя было сменить разрядность (х86 → х64) одной и той же версии (issue #146).
            if (versionChanged)
                ib.PlatformVersion = newVersion;
            // Разрядность записываем, только если она задана в выбранном варианте ЯВНО суффиксом
            // «(32)/(64)». ParseVariant по умолчанию возвращает «32» даже без суффикса, поэтому
            // выбор папки/частичной версии («8.3», «8.3.27») не должен подставлять x86 — разрешение
            // разрядности остаётся за лаунчером (issue #251).
            if ((arch == "32" || arch == "64") && PlatformVersionService.HasExplicitArchitecture(selected))
                ib.Architecture = arch;
            if (versionChanged || arch == "32" || arch == "64")
                _viewModel.PersistInfobasesAfterInlineEdit();
        }

        /// <summary>
        /// Выделяет базу или группу под курсором при правом клике в дереве,
        /// чтобы команды контекстного меню применялись именно к этому элементу.
        /// Мультивыделение (0.3.9.90) правый клик НЕ меняет: набор «для выделенных»
        /// должен дожить до открытия меню нетронутым, иначе пакетный блок «Для
        /// выделенных (N)…» теряет базы (issue #313).
        /// <para>
        /// Явно различаются два состояния (issue #313): «текущая строка» (курсор
        /// без Ctrl) и «строка из мультивыделения». Строка входит в набор ТОЛЬКО
        /// после Ctrl/Shift-клика по ней; правый клик строит набор по фактически
        /// выделенным строкам и не добавляет «бывшую текущую», которая в набор
        /// не входила. Поэтому здесь нет ни ToggleBatchSelection, ни
        /// SelectRange, ни ClearBatchSelection — только основное выделение
        /// под курсором (IsSelected/SelectedInfobase).
        /// </para>
        /// </summary>
        private void OnInfobaseTree_PreviewMouseRightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var treeView = sender as TreeView;
            if (treeView is null)
            {
                return;
            }

            // Issue #112: ПКМ по дереву отменяет «призрак» перетаскивания — payload,
            // запомненный в ЛКМ-MouseDown, не должен переживать контекстное меню
            // и срабатывать drop-ом после закрытия меню/снятия фильтра.
            _draggedData = null;
            _dragStartPoint = default;

            // Если клик попал по строке базы или группы, выделяем её. Модификаторы
            // Ctrl/Shift намеренно игнорируются: они меняют мультивыделение только
            // при ЛЕВОМ клике (OnInfobaseTree_PreviewMouseLeftButtonDown), а правый
            // клик всегда лишь ставит основное выделение под курсором.
            var source = e.OriginalSource as DependencyObject;
            var treeViewItem = source is null ? null : FindAncestor<TreeViewItem>(source);
            switch (treeViewItem?.DataContext)
            {
                // Закреплённая база в узле «Закреплённые» приходит обёрткой
                // PinnedInfobaseItem (уникальные данные строки, issue #314) —
                // разворачиваем до реальной базы для команд правой панели и меню.
                case Infobase:
                case PinnedInfobaseItem:
                    treeViewItem.IsSelected = true;
                    _viewModel.SelectedInfobase = UnwrapInfobase(treeViewItem.DataContext);
                    break;
                case GroupNodeViewModel groupNode when groupNode.Group is not null:
                    treeViewItem.IsSelected = true;
                    _viewModel.SelectedInfobase = null;
                    _viewModel.SelectedGroupNode = groupNode;
                    break;
                // Issue #113: служебный узел «Без группы» (Group == null, маркер NoGroup)
                // тоже выделяется по ПКМ — иначе меню строится по предыдущему контексту
                // (группе или базе), а команды применяются не к тому элементу.
                case GroupNodeViewModel noGroupNode
                        when noGroupNode.Group is null &&
                             string.Equals(noGroupNode.Marker, GroupNodeViewModel.NoGroupMarker, StringComparison.Ordinal):
                    treeViewItem.IsSelected = true;
                    _viewModel.SelectedInfobase = null;
                    _viewModel.SelectedGroupNode = noGroupNode;
                    break;
            }
        }

        /// <summary>
        /// Выделяет базу или группу под курсором при левом клике в дереве.
        /// Сами устанавливаем выбор и помечаем событие обработанным, чтобы
        /// собственная логика TreeView не сбросила выделение. Клики по
        /// интерактивным элементам строки (кнопки, поле ввода) не
        /// перехватываются, чтобы они продолжали работать.
        /// </summary>
        private void OnInfobaseTree_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // issue #96: защитная обёртка клик-конвейера. При исключении — полный стек,
            // версия, ОС, имя обработчика и Id базы в журнал + содержательный диалог
            // (вместо голого «Ошибка интерфейса»); приложение продолжает работу.
            // Поведение без исключения не меняется (регресс #340/#326/#97 обязателен).
            UiExceptionGuard.Guard(
                nameof(OnInfobaseTree_PreviewMouseLeftButtonDown),
                () => OnInfobaseTree_PreviewMouseLeftButtonDownCore(sender, e),
                () => $"ClickCount={e.ClickCount}, " +
                      $"selected={_viewModel?.SelectedInfobase?.Id ?? "null"}, " +
                      $"modifiers={Keyboard.Modifiers}");
        }

        private void OnInfobaseTree_PreviewMouseLeftButtonDownCore(object sender, MouseButtonEventArgs e)
        {
            // issue #340 (новая стратегия): клик, которым закрыли контекстное меню, после
            // освобождения захвата попапа WPF повторно доставляет в дерево «хвост» того же
            // MouseDown. Это ШТАТНЫЙ путь выбора строки (клик по ЖИВОМУ контейнеру под
            // Recycling) — гасить его НЕЛЬЗЯ: в пяти прежних попытках (0.3.9.277/291/299/
            // 300/302) гашение оставляло только нестабильное «применение в Closed», и
            // выделение пропадало «через мгновение». Здесь повторная доставка распознаётся
            // снимком и обрабатывается ШТАТНО ниже (обычный клик — ClearBatchSelection +
            // ApplySelection; Ctrl/Shift — ToggleBatchSelection/SelectRange), а флаг
            // _menuClosePendingApply снимается — fallback больше не нужен. Снимок живёт до
            // первого события мыши (MouseUp/следующий клик вне окна), поэтому двойной клик
            // для запуска базы не блокируется.
            var clickPos = e.GetPosition(MainTree);
            // Снимок присутствовал в момент клика (F1): стабилизация выполняется не только
            // при совпавшей повторной доставке (путь A), но и когда снимок был сброшен до
            // доставки (путь C — MouseUp пришёл раньше) — это тот же клик, закрывший меню.
            var menuCloseSnapshotPresent = _menuCloseClickSnapshot is not null;
            var isMenuCloseRedelivery = false;
            if (_menuCloseClickSnapshot is { } menuCloseClick)
            {
                // Время — едиными часами Environment.TickCount (той же шкалой записан
                // снимок в TryApplyTreeClickAfterMenuClosed, issue #340).
                isMenuCloseRedelivery = BatchSelectionHelper.IsSameClick(
                    menuCloseClick, "Left", Environment.TickCount, clickPos.X, clickPos.Y);
                _menuCloseClickSnapshot = null;
                if (isMenuCloseRedelivery)
                {
                    // Повторная доставка того же клика: выбор применит штатная ветка ниже,
                    // fallback отменяется.
                    _menuClosePendingApply = false;
                    _menuCloseTarget = null;
                    _menuCloseTargetIsPinnedSection = false;
                }
            }

            // B-1 (0.3.9.311): БЕЗУСЛОВНАЯ запись MouseDown по дереву — координаты, цель,
            // модификаторы и состояние снимка фиксируются при ЛЮБОМ клике. Прежняя запись
            // писалась только при наличии снимка (путь A/C) и не оставляла следов в
            // «путях без снимка» (обычный клик вне окна стабилизации, Ctrl/Shift-клик) —
            // из-за этого присланный trace.json не содержал ни одного события клика.
            var clickSource = e.OriginalSource as DependencyObject;
            var clickRow = clickSource is null ? null : FindAncestor<TreeViewItem>(clickSource);
            var clickMods = Keyboard.Modifiers;
            MenuCloseTrace.Log(BatchSelectionHelper.BuildClickTraceLine(
                "MouseDown",
                clickPos.X, clickPos.Y,
                BatchSelectionHelper.FormatModifiers(
                    (clickMods & ModifierKeys.Control) == ModifierKeys.Control,
                    (clickMods & ModifierKeys.Shift) == ModifierKeys.Shift,
                    (clickMods & ModifierKeys.Alt) == ModifierKeys.Alt),
                BatchSelectionHelper.Unwrap(clickRow?.DataContext)?.Id,
                menuCloseSnapshotPresent,
                isMenuCloseRedelivery,
                BatchSelectionHelper.IsPinnedSection(clickRow?.DataContext)));

            // Payload DnD фиксируем здесь (не в MouseMove): иначе при сдвиге курсора
            // на дочернюю базу TreeViewItem под курсором меняется и «уезжает» не группа, а базы.
            CaptureDragStart(e);

            var treeView = sender as TreeView;
            if (treeView is null)
            {
                return;
            }

            var source = e.OriginalSource as DependencyObject;
            if (source is null)
            {
                return;
            }

            // Ctrl+щелчок по кнопке разворота («плюсику») строки ГРУППЫ — то же,
            // что и Ctrl+щелчок по названию: сворачивается/разворачивается ВСЯ
            // ветка, текущая строка и выделение не меняются (issue #341). Кнопка
            // разворота в шаблоне строки — Button с именем «Expander»
            // (MainWindow.xaml): без перехвата ранняя проверка интерактивных
            // элементов ниже вышла бы раньше, а штатная команда
            // ToggleGroupExpandedCommand переключила бы только сам узел.
            // e.Handled гасит и Click кнопки, и остальные ветки обработчика —
            // команда ветки применяется ровно один раз. Обычный (без Ctrl) клик
            // по плюсику работает как раньше.
            if (FindAncestor<Button>(source) is { Name: "Expander" } &&
                (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control &&
                (Keyboard.Modifiers & ModifierKeys.Shift) != ModifierKeys.Shift &&
                FindAncestor<TreeViewItem>(source)?.DataContext is GroupNodeViewModel expanderGroup &&
                expanderGroup.Group is not null)
            {
                _draggedData = null;
                _viewModel.ToggleGroupBranchCommand.Execute(expanderGroup);
                e.Handled = true;
                return;
            }

            // Если клик пришёлся по интерактивному элементу (кнопка, поле ввода,
            // редактируемый список), не вмешиваемся и не начинаем drag. Стрелка
            // списка — ToggleButton из шаблона ComboBox (не Button), поэтому
            // отдельная проверка на сам ComboBox: иначе клик по списку сбрасывал
            // бы фокус на строку дерева и закрывал поле ввода тега (issue #283).
            if (FindAncestor<Button>(source) is not null ||
                FindAncestor<TextBox>(source) is not null ||
                FindAncestor<ComboBox>(source) is not null)
            {
                _draggedData = null;
                return;
            }

            var treeViewItem = FindAncestor<TreeViewItem>(source);
            if (treeViewItem is null)
            {
                return;
            }

            switch (treeViewItem.DataContext)
            {
                // Закреплённая база в узле «Закреплённые» приходит обёрткой
                // PinnedInfobaseItem (уникальные данные строки, issue #314) —
                // разворачиваем до реальной базы, дальше логика не меняется.
                case Infobase:
                case PinnedInfobaseItem:
                {
                    var infobase = UnwrapInfobase(treeViewItem.DataContext);
                    if (infobase is null)
                        return;

                    // Ctrl+щелчок — точечное переключение мультивыделения (0.3.9.90):
                    // строка помечается вторичным фоном «для выделенных» и попадает
                    // в набор пакетных операций. Закладка (номер Alt+N) ставится
                    // горячей клавишей Ctrl+Shift+P или звёздочкой в строке.
                    // Секция строки (закреплённая vs обычная) передаётся явно: клик
                    // в другой секции не смешивает наборы (issue #326).
                    var isPinnedSection = Services.BatchSelectionHelper.IsPinnedSection(treeViewItem.DataContext);
                    if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control
                        && (Keyboard.Modifiers & ModifierKeys.Shift) != ModifierKeys.Shift)
                    {
                        _draggedData = null;
                        // Правило issue #313: первый Ctrl-клик по строке, отличной от
                        // «текущей», добавляет в набор и «текущую» — но только если она
                        // лежит в той же секции (#326). Секция текущей строки берётся из
                        // данных её контейнера (SelectedItem дерева): закреплённая база
                        // приходит обёрткой PinnedInfobaseItem.
                        _viewModel.ToggleBatchSelection(infobase, "Ctrl", isPinnedSection: isPinnedSection,
                            currentRowSectionIsPinned:
                                Services.BatchSelectionHelper.IsPinnedSection(treeView.SelectedItem));
                        e.Handled = true;
                        return;
                    }
                    // Shift+щелчок — диапазон от «якоря» (последний клик без Ctrl)
                    // до текущей строки по видимому порядку ТОЛЬКО в пределах той же
                    // секции (0.3.9.90, #326): закреплённые строки в диапазон обычного
                    // списка не попадают и наоборот.
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
                    {
                        _draggedData = null;
                        _viewModel.SelectRange(
                            _viewModel.SelectedInfobase,
                            infobase,
                            VisibleInfobasesInOrder(isPinnedSection),
                            isPinnedSection);
                        e.Handled = true;
                        return;
                    }
                    // Обычный клик — единственный выбор: снимаем мультивыделение,
                    // чтобы пакетный блок меню не «висел» после перехода к одной базе.
                    _draggedData = infobase;
                    _viewModel.ClearBatchSelection();
                    ApplySelection(treeViewItem, infobase);

                    // issue #340 (0.3.9.314): запоминаем «последний обычный клик по строке
                    // дерева» — единые часы Environment.TickCount, целевая база и секция.
                    // Второй реальный trace.json показал: клик по строке может прийти в
                    // дерево ДО закрытия контекстного меню (MouseDown → MenuClosed,
                    // snapshot=False, redelivery=False) — снимок по guard-цепочке
                    // TryApplyTreeClickAfterMenuClosed не записывается (кнопка отпущена
                    // к моменту OnContextMenuClosed), повторной доставки нет, и ни один
                    // штатный путь стабилизацию не запускает. Цель этого клика используется
                    // в OnContextMenuClosed (ShouldStabilizeForClickPrecedingMenuClose):
                    // если клик был ≤500 мс до закрытия меню — стабилизация по нему.
                    _lastPlainTreeClick = (Environment.TickCount, infobase, isPinnedSection);
                    MenuCloseTrace.Log($"LastPlainClick: target={infobase.Id}, " +
                                       $"tick={_lastPlainTreeClick.Value.Tick}, pinned={isPinnedSection}");

                    // issue #340 (F1): клик, которым закрыли контекстное меню, после штатного
                    // применения выбора дополнительно «стабилизируется» — подписка на
                    // LayoutUpdated чинит последствия переработки контейнеров
                    // (VirtualizingStackPanel Recycling), из-за которых IsSelected «уезжал»
                    // и выделение пропадало «через мгновение». Стабилизация вызывается ВО ВСЕХ
                    // путях: и при совпавшей повторной доставке (путь A), и когда снимок был
                    // сброшен до доставки (путь C) — признак один: снимок присутствовал
                    // в момент начала этого клика.
                    //
                    // 0.3.9.308: признак РАСШИРЕН предикатом ShouldStabilizeAfterMenuClose —
                    // стабилизация запускается также для ЛЮБОГО обычного клика без модификаторов
                    // в окне ~1,5 с после закрытия контекстного меню дерева (прежний признак
                    // «снимок присутствовал» зависел от успешной записи снимка в длинной
                    // guard-цепочке TryApplyTreeClickAfterMenuClosed и не срабатывал, когда
                    // меню закрылось по ESC или кликом мимо строки). Здесь мы находимся в
                    // ветке обычного клика (без Ctrl/Shift) — предикату передаётся true.
                    if (BatchSelectionHelper.ShouldStabilizeAfterMenuClose(
                            snapshotPresent: menuCloseSnapshotPresent,
                            isPlainLeftClickWithoutModifiers: true,
                            lastMenuCloseTick: _lastMenuCloseTick,
                            nowTick: Environment.TickCount,
                            windowMs: BatchSelectionHelper.MenuCloseStabilizeWindowMs))
                    {
                        // B-5 (0.3.9.311): причина стабилизации фиксируется в стартовой
                        // записи — снимок клика присутствовал (путь A/C) или меню закрылось
                        // недавно без снимка (ESC/клик мимо строки).
                        EnsureSelectionStable(infobase, isPinnedSection,
                            reason: menuCloseSnapshotPresent ? "snapshot" : "recentMenuClose");
                    }
                    break;
                }
                case GroupNodeViewModel groupNode when groupNode.Group is not null:
                    // Ctrl+щелчок по группе — развернуть/свернуть ветку (группа + все
                    // подгруппы), НЕ меняя текущую строку и выделение (issue #341).
                    if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control &&
                        (Keyboard.Modifiers & ModifierKeys.Shift) != ModifierKeys.Shift)
                    {
                        _draggedData = null;
                        _viewModel.ToggleGroupBranchCommand.Execute(groupNode);
                        e.Handled = true;
                        return;
                    }
                    _draggedData = groupNode;
                    ApplyGroupSelection(treeViewItem, groupNode);
                    break;
                default:
                    _draggedData = null;
                    // Служебные узлы («Закреплённые», «Без группы») не имеют модели Group,
                    // поэтому в ветку выше (Group != null) не попадают. Если двойной клик
                    // по ним оставить штатному TreeViewItem, он запишет локальное значение
                    // IsExpanded в контейнер, и узел после этого не будет сворачиваться
                    // (тот же дефект, что и для обычных групп в issue #180). Переключаем
                    // развёрнутость на МОДЕЛИ и помечаем клик обработанным. Переключаем через
                    // ToggleGroupExpandedCommand, чтобы состояние сохранялось через
                    // SetGroupCollapsed по внутреннему маркеру узла (NodeKey), а не только
                    // в контейнере TreeViewItem (issue #180).
                    if (treeViewItem.DataContext is GroupNodeViewModel serviceNode && e.ClickCount >= 2)
                    {
                        _viewModel.ToggleGroupExpandedCommand.Execute(serviceNode);
                        e.Handled = true;
                    }
                    return;
            }

            // Переводим клавиатурный фокус на строку дерева (отложенно, после завершения
            // обработки клика), чтобы последующие нажатия стрелок управляли выделением
            // в дереве, а не «прыгали» по кнопкам внутри строки.
            var focusTarget = treeViewItem;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (focusTarget is not null)
                {
                    focusTarget.Focus();
                    Keyboard.Focus(focusTarget);
                }
            }), System.Windows.Threading.DispatcherPriority.Input);

            // Помечаем клик обработанным, чтобы TreeView не сбросил выбранный элемент.
            e.Handled = true;
        }

        /// <summary>
        /// Первое отпускание левой кнопки завершает обработку клика, которым закрыли
        /// контекстное меню дерева (issue #340). Снимок клика сбрасывается: следующий
        /// MouseDown — уже новое действие пользователя и должен обрабатываться штатно
        /// (в т.ч. двойной клик для запуска базы). Метод остаётся подписанным в XAML.
        /// </summary>
        private void OnInfobaseTree_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            // issue #96: та же защитная обёртка, что и для MouseDown (см. выше).
            UiExceptionGuard.Guard(
                nameof(OnInfobaseTree_PreviewMouseLeftButtonUp),
                () => OnInfobaseTree_PreviewMouseLeftButtonUpCore(sender, e),
                () => $"selected={_viewModel?.SelectedInfobase?.Id ?? "null"}, " +
                      $"modifiers={Keyboard.Modifiers}");
        }

        private void OnInfobaseTree_PreviewMouseLeftButtonUpCore(object sender, MouseButtonEventArgs e)
        {
            // B-1 (0.3.9.311): БЕЗУСЛОВНАЯ запись MouseUp по дереву — те же поля, что
            // у MouseDown (координаты, цель, модификаторы, состояние снимка). Прежняя
            // запись писалась только при сбросе снимка и не оставляла следа для
            // обычных кликов вне окна стабилизации.
            var upPos = e.GetPosition(MainTree);
            var upSource = e.OriginalSource as DependencyObject;
            var upRow = upSource is null ? null : FindAncestor<TreeViewItem>(upSource);
            var upMods = Keyboard.Modifiers;
            MenuCloseTrace.Log(BatchSelectionHelper.BuildClickTraceLine(
                "MouseUp",
                upPos.X, upPos.Y,
                BatchSelectionHelper.FormatModifiers(
                    (upMods & ModifierKeys.Control) == ModifierKeys.Control,
                    (upMods & ModifierKeys.Shift) == ModifierKeys.Shift,
                    (upMods & ModifierKeys.Alt) == ModifierKeys.Alt),
                BatchSelectionHelper.Unwrap(upRow?.DataContext)?.Id,
                _menuCloseClickSnapshot is not null,
                false,
                BatchSelectionHelper.IsPinnedSection(upRow?.DataContext)));

            // issue #340 (0.3.9.316): «последний обычный клик» фиксируется и на отпускании
            // левой кнопки над строкой базы — отпускание даёт СВЕЖУЮ метку активности мыши
            // для восстановления выделения после закрытия контекстного меню
            // (MenuClosedOverRow), даже если MouseDown этого клика дерево не получил
            // (проглочен попапом/частичная доставка «хвоста»). Только обычный клик без
            // Ctrl/Shift — мультивыделение evidence-предиката не касается.
            if (upRow?.DataContext is Infobase or PinnedInfobaseItem &&
                (upMods & (ModifierKeys.Control | ModifierKeys.Shift)) == 0 &&
                BatchSelectionHelper.Unwrap(upRow.DataContext) is { } upBase)
            {
                var upPinned = BatchSelectionHelper.IsPinnedSection(upRow.DataContext);
                _lastPlainTreeClick = (Environment.TickCount, upBase, upPinned);
                MenuCloseTrace.Log($"LastPlainClick (MouseUp): target={upBase.Id}, " +
                                   $"tick={_lastPlainTreeClick.Value.Tick}, pinned={upPinned}");
            }

            // Снимок сбрасывается: следующий MouseDown — уже новое действие пользователя.
            // Флаг _menuClosePendingApply намеренно НЕ трогаем: если повторная доставка
            // MouseDown не пришла, выбор должен применить fallback (ApplyMenuCloseFallback,
            // запланированный на приоритете Input); отпускание кнопки — не признак того,
            // что выбор применён (issue #340, новая стратегия).
            if (_menuCloseClickSnapshot is not null)
            {
                _menuCloseClickSnapshot = null;
                MenuCloseTrace.Log("MouseUp: snapshotCleared=true");
            }
        }

        private void OnEnterpriseMenuClick(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button btn || btn.ContextMenu is null)
                return;
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            btn.ContextMenu.DataContext = DataContext;
            btn.ContextMenu.IsOpen = true;
        }

        private void OnConfiguratorMenuClick(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button btn || btn.ContextMenu is null)
                return;
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            btn.ContextMenu.DataContext = DataContext;
            btn.ContextMenu.IsOpen = true;
        }

        private void OnClearCacheMenuClick(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button btn || btn.ContextMenu is null)
                return;
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            btn.ContextMenu.DataContext = DataContext;
            btn.ContextMenu.IsOpen = true;
        }

        // ======================= Пакетные операции (0.3.9.90) =======================

        /// <summary>
        /// Назначить теги всем целевым базам — мультивыделению либо выбранной группе
        /// (issue #315; группа — issue #137: guard раньше считал только мультивыделение).
        /// </summary>
        private void OnBatchAssignTag_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            var dlg = new TagPickWindow(_viewModel.AvailableTags)
            {
                Owner = this
            };
            // Пустой выбор (ничего не отмечено и новый тег не добавлен)
            // трактуется как отмена: назначение не выполняется.
            if (dlg.ShowDialog() != true || dlg.Result.Count == 0)
                return;
            _viewModel.AssignTagsToBatch(dlg.Result);
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Переместить целевые базы (мультивыделение либо выбранную группу) в другую
        /// группу (issue #137: для группы пункт молча ничего не делал).
        /// </summary>
        private void OnBatchMoveToGroup_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            var picker = new GroupPickerWindow(
                _viewModel.Groups,
                allowNone: true)
            {
                Owner = this
            };
            if (picker.ShowDialog() != true)
                return;
            _viewModel.MoveBatchToGroup(picker.ResultFullPath);
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Добавить целевые базы (мультивыделение либо группу) в избранное
        /// (issue #137: для группы пункт молча ничего не делал).
        /// </summary>
        private void OnBatchAddFavorites_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.AddBatchToFavorites();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Групповой запуск «Предприятие» по выделенным базам/группе
        /// (issue #85, v1.0.1.43): подтверждение, последовательный запуск, сводка.
        /// </summary>
        private void OnBatchRunEnterprise_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.ExecuteBatchLaunchEnterpriseForSelected();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Групповой запуск «Конфигуратор» по выделенным базам/группе
        /// (issue #85, v1.0.1.43): подтверждение, последовательный запуск, сводка.
        /// </summary>
        private void OnBatchRunConfigurator_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.ExecuteBatchLaunchConfiguratorForSelected();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>Выполнить сценарий резервирования для всех баз мультивыделения.</summary>
        private async void OnBatchRunBackup_Click(object sender, RoutedEventArgs e)
        {
            // v100120: async void — исключение не должно уходить в глобальный обработчик
            // без контекста операции (аудит async void, шаблон RelayCommand.Execute).
            try
            {
                if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                    return;
                await _viewModel.RunBatchBackupAsync();
                _viewModel.ClearBatchSelection();
            }
            catch (Exception ex)
            {
                try { AppServices.TryGetService<Services.IAppLogger>()?.Error("Ошибка массового резервирования", ex); } catch { /* лог не роняет обработчик */ }
            }
        }

        /// <summary>Массовая выгрузка выделенных баз/группы в DT/CF с шаблоном имени (issue #92; группа — issue #85).</summary>
        private void OnBatchDumpDtCf_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.ExecuteBatchDumpForSelected();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>Массовая загрузка конфигурации из .cf по выделенным базам/группе (issue #92; группа — issue #85).</summary>
        private void OnBatchLoadCf_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.ExecuteBatchLoadCfForSelected();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>Пакетная блокировка сеансов выделенных баз/группы (issue #85, v1.0.1.32).</summary>
        private void OnBatchLockSessions_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.ExecuteBatchLockSessionsForSelected();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>Пакетная разблокировка сеансов выделенных баз/группы (issue #85, v1.0.1.32).</summary>
        private void OnBatchUnlockSessions_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.ExecuteBatchUnlockSessionsForSelected();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Массовая загрузка cf через Конфигуратор по выделенным базам/группе
        /// (issue #106, автор aepkugesi): опции перед загрузкой (выгрузка .dt,
        /// завершение сеансов, блокировка начала сеансов, блокировка регламентных
        /// заданий), загрузка — /LoadCfg + /UpdateDBCfg.
        /// </summary>
        private void OnBatchMassLoadCf_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.ExecuteMassLoadCfForSelected();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>Проверить доступность целевых баз — мультивыделения либо группы.</summary>
        private void OnBatchCheckAvailability_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.CheckBatchAvailability();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Удалить целевые базы — мультивыделение либо группу (по каждой базе отдельное
        /// окно подтверждения с её именем).
        /// </summary>
        private void OnBatchDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            _viewModel.DeleteBatch();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Массовая замена в строках подключения выделенных баз (0.3.9.191, функция 6):
        /// окно получает кандидатов области BatchSelected и колбэки моста MainViewModel;
        /// после закрытия окна выделение снимается (как у остальных пакетных операций).
        /// </summary>
        private void OnBatchConnectionReplace_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            var candidates = _viewModel.GetConnectionReplaceCandidates(ConnectionReplaceScope.BatchSelected);
            if (candidates.Count == 0)
                return;
            var vm = new ConnectionReplaceViewModel(
                candidates,
                ConnectionReplaceScope.BatchSelected,
                onApplied: _viewModel.ApplyConnectionReplace,
                onUndone: _viewModel.UndoLastConnectionReplace);
            var win = new ConnectionReplaceWindow(vm) { Owner = this };
            win.ShowDialog();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Массовая замена в строках подключения всех видимых баз («Утилиты»): кандидаты
        /// области AllBases строит MainViewModel (скрытые приватные исключены), в окне
        /// пользователь может сменить область на «Выделенные»/«Текущую группу».
        /// </summary>
        private void OnUtilitiesConnectionReplace_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null)
                return;
            var candidates = _viewModel.GetConnectionReplaceCandidates(ConnectionReplaceScope.AllBases);
            if (candidates.Count == 0)
                return;
            var vm = new ConnectionReplaceViewModel(
                candidates,
                ConnectionReplaceScope.AllBases,
                onApplied: _viewModel.ApplyConnectionReplace,
                onUndone: _viewModel.UndoLastConnectionReplace);
            var win = new ConnectionReplaceWindow(vm) { Owner = this };
            win.ShowDialog();
        }

        /// <summary>
        /// «Сменить платформу» («Для выделенных (N)…», issue #54, переработка): открывает
        /// отдельное окно выбора версии платформы из установленных; по «ОК» заменяет её
        /// выделенным базам через <see cref="ConnectionReplacementPlanner.ApplyPlatform"/> и
        /// мост MainViewModel (та же undo-история и персистентность, что у замены строк).
        /// После закрытия окна выделение снимается (как у остальных пакетных операций).
        /// </summary>
        private void OnBatchChangePlatform_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is null || _viewModel.BatchOperationTargetCountIncludingGroup == 0)
                return;
            var candidates = _viewModel.GetConnectionReplaceCandidates(ConnectionReplaceScope.BatchSelected);
            if (candidates.Count == 0)
                return;
            var vm = new PlatformChangeViewModel(
                candidates,
                installedPlatformVersions: _viewModel.InstalledPlatformVersions,
                installedPlatformInfos: PlatformVersionService.FindInstalledVersionInfos(_viewModel.AdditionalPlatformSearchPaths),
                onApplied: _viewModel.ApplyConnectionReplace);
            var win = new PlatformChangeWindow(vm) { Owner = this };
            win.ShowDialog();
            _viewModel.ClearBatchSelection();
        }

        /// <summary>
        /// Отменить последнюю замену строк подключения («Утилиты»): восстанавливает прежние
        /// настройки через мост MainViewModel (CanUndoConnectionReplace обновляется VM-событием).
        /// </summary>
        private void OnUtilitiesUndoConnectionReplace_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.UndoLastConnectionReplace();
        }


    }
}
#endif

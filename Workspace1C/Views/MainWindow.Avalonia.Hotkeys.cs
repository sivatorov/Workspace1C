#if LINUX
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Workspace1C.Controls;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;
using Workspace1C.ViewModels;

namespace Workspace1C
{
    /// <summary>
    /// Горячие клавиши главного окна (Avalonia/Linux): регистрация привязок,
    /// обработка нажатий на клавиатуре и вспомогательные проверки открытых диалогов.
    /// </summary>
    public partial class MainWindow : Window
    {
        /// <summary>
        /// Настроенные хоткеи действий (источник — свойства Hotkey* вьюмодели) для
        /// надёжного матчинга по имени физической клавиши (issue #32): «Shift+клавиша»
        /// не полагается на нюансы платформенного KeyGesture. Список заполняется в
        /// <see cref="RegisterHotkeys"/> через <see cref="AddHotkey"/> — вместе с
        /// регистрацией KeyBindings, поэтому строка жеста и команда со списками
        /// биндингов никогда не расходятся; перерегистрация по HotkeysChanged
        /// обновляет его целиком.
        /// </summary>
        private readonly List<(string Gesture, System.Windows.Input.ICommand Command)> _hotkeyCommands = new();

        /// <summary>
        /// Горячие клавиши действий. Сочетания берутся из вьюмодели, оттуда же
        /// их показывают подсказки и контекстное меню, поэтому список и подписи
        /// не расходятся.
        /// Важно про порядок: в Avalonia привязки окна проверяются раньше, чем
        /// клавишу получит элемент с фокусом, в отличие от WPF. Ни одно из этих
        /// сочетаний не совпадает с правкой текста, поэтому ввод в поле поиска
        /// они не задевают, но добавлять сюда Ctrl+C, Ctrl+V и подобное нельзя:
        /// они отберут клавишу у поля ввода. Delete по этой же причине живёт
        /// в отдельном обработчике с проверкой фокуса, а не здесь.
        /// </summary>
        private void RegisterHotkeys()
        {
            if (_vm is null)
                return;

            KeyBindings.Clear();
            // Список для матчинга по физической клавише пересобирается вместе с биндингами.
            _hotkeyCommands.Clear();

            // Alt+1…Alt+9 запускают избранные базы по порядку слотов и ставятся
            // ПЕРЕД пользовательскими: Avalonia перебирает привязки по порядку
            // списка и останавливается на первой подошедшей, поэтому иначе
            // назначенный пользователем Alt+1 перебивал бы избранное. Версия
            // для Windows добивается того же с другого конца: там
            // RegisterFavoriteHotkeys сперва удаляет из InputBindings все
            // Alt+1…9, включая пользовательские (MainWindow.Hotkeys.cs:118).
            // Незанятый слот привязку всё равно имеет и клавишу поглощает,
            // но действия не выполняет: так же ведёт себя и версия для Windows.
            for (var number = 1; number <= 9; number++)
            {
                var slot = number;
                KeyBindings.Add(new KeyBinding
                {
                    Gesture = new KeyGesture((Key)((int)Key.D0 + slot), KeyModifiers.Alt),
                    Command = new ViewModels.RelayCommand(_ => _vm.LaunchFavoriteByHotkey(slot))
                });
            }

            // Системные сочетания закладок ставятся ПЕРЕД пользовательскими, чтобы
            // те их не перебивали (Avalonia останавливается на первой подошедшей привязке).

            // Ctrl+Shift+P — поставить/снять закладку выбранной базы.
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.P, KeyModifiers.Control | KeyModifiers.Shift),
                Command = new ViewModels.RelayCommand(_ => _vm.ToggleBookmarkForCurrent())
            });

            // Ctrl+Shift+D1..D9 — назначить явный номер закладки.
            for (var number = 1; number <= 9; number++)
            {
                var slot = number;
                KeyBindings.Add(new KeyBinding
                {
                    Gesture = new KeyGesture((Key)((int)Key.D0 + slot), KeyModifiers.Control | KeyModifiers.Shift),
                    Command = new ViewModels.RelayCommand(_ => _vm.AssignBookmarkSlot(_vm.SelectedInfobase, slot))
                });
            }

            // Ctrl+D1..D9 — перейти к закладке (раскрыть свёрнутую группу).
            for (var number = 1; number <= 9; number++)
            {
                var slot = number;
                KeyBindings.Add(new KeyBinding
                {
                    Gesture = new KeyGesture((Key)((int)Key.D0 + slot), KeyModifiers.Control),
                    Command = new ViewModels.RelayCommand(_ => _vm.NavigateToBookmark(slot))
                });
            }

            // Ctrl+Alt+X — очистить все закладки.
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.X, KeyModifiers.Control | KeyModifiers.Alt),
                Command = new ViewModels.RelayCommand(_ => _vm.ClearAllBookmarks())
            });

            // Ctrl+Alt+D1..D9 — запустить Конфигуратор по закладке.
            for (var number = 1; number <= 9; number++)
            {
                var slot = number;
                KeyBindings.Add(new KeyBinding
                {
                    Gesture = new KeyGesture((Key)((int)Key.D0 + slot), KeyModifiers.Control | KeyModifiers.Alt),
                    Command = new ViewModels.RelayCommand(_ => _vm.LaunchBookmark(slot, true))
                });
            }

            // Alt+E — запустить все закладки.
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.E, KeyModifiers.Alt),
                Command = new ViewModels.RelayCommand(_ => _vm.LaunchAllBookmarks())
            });

            // Меню закладок (issue #356): настраиваемый хоткей, по умолчанию Ctrl+B.
            // Ранее сочетание было зашито, и назначение Ctrl+B другому действию
            // (например, «Показать избранное») молча не работало.
            if (Controls.HotkeyBox.TryParse(_vm.HotkeyBookmarksMenu, out var bookmarksGesture)
                && bookmarksGesture is not null)
            {
                KeyBindings.Add(new KeyBinding
                {
                    Gesture = bookmarksGesture,
                    Command = new ViewModels.RelayCommand(_ => ShowBookmarksMenu())
                });
            }

            // Delete в привязки не идёт: он правит текст, и в поле ввода
            // не должен удалять базу. Ему отдельный обработчик ниже.
            AddHotkey(_vm.HotkeyEnterprise, _vm.LaunchEnterpriseCommand);
            AddHotkey(_vm.HotkeyConfigurator, _vm.LaunchConfiguratorCommand);
            // Производные хоткеи запуска (issue #48): Ctrl+хоткей — «с выбором параметров»,
            // Shift+хоткей — «с аутентификацией». Пусты, если основной назначен
            // с Shift/Ctrl или вообще не задан — тогда ничего не регистрируется.
            AddHotkey(_vm.HotkeyEnterpriseWithParams, _vm.LaunchEnterpriseWithParamsCommand);
            AddHotkey(_vm.HotkeyEnterpriseWithAuth, _vm.LaunchEnterpriseWithAuthCommand);
            AddHotkey(_vm.HotkeyConfiguratorWithParams, _vm.LaunchConfiguratorWithParamsCommand);
            AddHotkey(_vm.HotkeyConfiguratorWithAuth, _vm.LaunchConfiguratorWithAuthCommand);
            AddHotkey(_vm.HotkeyEdit, _vm.EditInfobaseCommand);
            AddHotkey(_vm.HotkeyAdd, _vm.AddInfobaseCommand);
            AddHotkey(_vm.HotkeyFavorite, _vm.ToggleFavoriteCommand);
            AddHotkey(_vm.HotkeyPin, _vm.TogglePinCommand);
            AddHotkey(_vm.HotkeyClearCache, _vm.ClearCacheCommand);
            // Переключение режимов списка баз: Все, Избранное, Недавние, Запущенные.
            AddHotkey(_vm.HotkeyShowAll, _vm.ShowAllCommand);
            AddHotkey(_vm.HotkeyShowFavorites, _vm.ShowFavoritesCommand);
            AddHotkey(_vm.HotkeyShowRecent, _vm.ShowRecentCommand);
            // Отбор «Только запущенные» (issue #339): настраиваемый хоткей.
            AddHotkey(_vm.HotkeyShowRunning, _vm.ShowRunningCommand);

            // Очистка строки поиска и сброс фильтра тегов — настраиваемые хоткеи (issue #160),
            // значения по умолчанию Ctrl+Shift+C / Ctrl+Shift+T задаются в настройках.
            // Добавляются ПОСЛЕ пользовательских, чтобы назначенные пользователем
            // сочетания имели приоритет.
            AddHotkey(_vm.HotkeyClearSearch, _vm.ClearSearchCommand);
            AddHotkey(_vm.HotkeyClearTags, _vm.ClearTagFiltersCommand);
            // Переключение подробностей правой панели информации — настраиваемый хоткей (issue #172);
            // значение по умолчанию Ctrl+D задаётся в настройках.
            AddHotkey(_vm.HotkeyRightPanelDetails, _vm.ToggleRightPanelDetailsCommand);
            // «Найти в списке» — переход к базе в общем списке (issue #285);
            // значение по умолчанию Ctrl+T задаётся в настройках.
            AddHotkey(_vm.HotkeyFindInList, _vm.FindInListCommand);
            // Командная палитра (Ctrl+K): быстрый поиск баз и команд интерфейса.
            AddHotkey(_vm.HotkeyCommandPalette, _vm.CommandPaletteCommand);
            // Смена пользователя — настраиваемый хоткей (issue #200).
            AddHotkey(_vm.HotkeySwitchUser, _vm.SwitchUserCommand);
            // Проверка обновлений конфигураций 1С (функции №21/№22): F9 — для выбранной
            // ИБ, ALT+F9 — окно «Актуальные релизы». Сочетания настраиваются в настройках.
            AddHotkey(_vm.HotkeyCheckUpdate, _vm.CheckUpdateCommand);
            AddHotkey(_vm.HotkeyActualReleases, _vm.ShowActualReleasesCommand);
            // Автообновление платформы 1С (функция 9, этап 0.3.9.214): Ctrl+F9.
            AddHotkey(_vm.HotkeyPlatformUpdate, _vm.ShowPlatformUpdateCommand);
            // Сценарии резервирования и «Список выгрузок» (функции №16/№18):
            // Ctrl+Shift+F5 — выполнить сценарий, Ctrl+Shift+F7 — список выгрузок.
            AddHotkey(_vm.HotkeyRunBackup, _vm.RunBackupScenarioCommand);
            AddHotkey(_vm.HotkeyExportsList, _vm.ShowExportsListCommand);
            // «Выполнить скрипт» для выбранной базы (issue #308): F5.
            AddHotkey(_vm.HotkeyRunScript, _vm.RunScriptForSelectedCommand);
            // Блокировка сеансов ИБ (функция №20, Ctrl+Alt+L) и временная блокировка
            // приложения паролем (функция №19). Сочетания настраиваются в настройках.
            AddHotkey(_vm.HotkeySessionLock, _vm.ShowSessionLockCommand);
            AddHotkey(_vm.HotkeyLockApp, _vm.LockAppCommand);
            // Масштаб строк списка (issue #303): Ctrl++ / Ctrl+- / Ctrl+0, как в редакторах.
            AddHotkey(_vm.HotkeyZoomIn, _vm.ZoomInCommand);
            AddHotkey(_vm.HotkeyZoomOut, _vm.ZoomOutCommand);
            AddHotkey(_vm.HotkeyZoomReset, _vm.ZoomResetCommand);
            // Администрирование ИБ (Этап 6, функция №29 + консоль серверов):
            // проверка целостности файловой ИБ (chdbfl) и консоль администрирования серверов 1С.
            AddHotkey(_vm.HotkeyCheckIntegrity, _vm.CheckIntegrityCommand);
            AddHotkey(_vm.HotkeyServerConsole, _vm.OpenServerConsoleCommand);
            // Инспектор процессов 1С (issue #134, доработка ArtyoZ): Ctrl+Alt+I.
            AddHotkey(_vm.HotkeyProcessInspector, _vm.ProcessInspectorCommand);
            // Меню служб (issue #11/#241): регистрируем ДО HotkeyServices (Ctrl+Shift+S),
            // чтобы более специфичное сочетание Ctrl+Shift+Alt+S имело приоритет в KeyBindings.
            if (Controls.HotkeyBox.TryParse(_vm.HotkeyServicesMenu, out var servicesMenuGesture)
                && servicesMenuGesture is not null)
            {
                KeyBindings.Add(new KeyBinding
                {
                    Gesture = servicesMenuGesture,
                    Command = new ViewModels.RelayCommand(_ => ShowServicesMenu())
                });
            }
            // Управление службами (issue #11): Ctrl+Shift+S по умолчанию.
            AddHotkey(_vm.HotkeyServices, _vm.ShowServicesCommand);
            // «Собрать диагностику» (issue #99, v1.0.1.23): настраиваемый хоткей, по
            // умолчанию пусто — тот же сбор ZIP, что пункт «Утилиты» → «Информация».
            if (Controls.HotkeyBox.TryParse(_vm.HotkeyCollectDiagnostics, out var collectDiagnosticsGesture)
                && collectDiagnosticsGesture is not null)
            {
                KeyBindings.Add(new KeyBinding
                {
                    Gesture = collectDiagnosticsGesture,
                    Command = new ViewModels.RelayCommand(_ => _ = OnCollectDiagnosticsMenuClickAsync())
                });
            }
            // Сохранение копии экрана (функция №30 StartManager): сочетание настраивается в настройках.
            AddHotkey(_vm.ScreenshotHotkey, _vm.TakeScreenshotCommand);
            // Ctrl+Shift+Plus / Ctrl+Shift+Minus — развернуть/свернуть все узлы дерева.
            // Регистрируются обе раскладки (основная клавиатура Oem* и цифровой блок Add/Subtract).
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.OemPlus, KeyModifiers.Control | KeyModifiers.Shift),
                Command = _vm.ExpandAllGroupsCommand
            });
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.Add, KeyModifiers.Control | KeyModifiers.Shift),
                Command = _vm.ExpandAllGroupsCommand
            });
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.OemMinus, KeyModifiers.Control | KeyModifiers.Shift),
                Command = _vm.CollapseAllGroupsCommand
            });
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.Subtract, KeyModifiers.Control | KeyModifiers.Shift),
                Command = _vm.CollapseAllGroupsCommand
            });

            // Ctrl+Alt+Plus / Ctrl+Alt+Minus — развернуть/свернуть ТОЛЬКО ветку под курсором
            // (issue #341): Ctrl+Plus/Minus заняты масштабом строк (#303), Ctrl+Shift+Plus/Minus —
            // «развернуть/свернуть всё» (#160). Обе раскладки: основная и цифровой блок.
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.OemPlus, KeyModifiers.Control | KeyModifiers.Alt),
                Command = _vm.ExpandBranchCommand
            });
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.Add, KeyModifiers.Control | KeyModifiers.Alt),
                Command = _vm.ExpandBranchCommand
            });
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.OemMinus, KeyModifiers.Control | KeyModifiers.Alt),
                Command = _vm.CollapseBranchCommand
            });
            KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.Subtract, KeyModifiers.Control | KeyModifiers.Alt),
                Command = _vm.CollapseBranchCommand
            });
        }

        /// <summary>
        /// Удаление базы по назначенному сочетанию. В общие привязки оно
        /// не идёт, потому что по умолчанию это Delete: клавиша текстовая,
        /// и в поле ввода она должна править текст, а не удалять базу.
        /// </summary>
        /// <summary>
        /// Туннельный (Preview) обработчик ESC для закрытия открытой подсказки (issue #261).
        /// Срабатывает раньше всплывающего <see cref="OnWindowKeyDown"/>, пока на элементе
        /// ещё стоит ToolTip.GetIsOpen == true. Если подсказка закрыта — событие помечается
        /// обработанным, и окно на этом же ESC в трей не уходит (второй ESC уже сворачивает).
        /// Основной путь — общий механизм <see cref="ToolTipCloserAvalonia.CloseAll"/> (issue
        /// #270, единый реестр и трейс для всех окон); собственные
        /// <see cref="CloseOpenToolTips"/>/<see cref="CloseOpenPopups"/> оставлены резервом.
        /// </summary>
        private void OnPreviewKeyDownCloseToolTips(object? sender, KeyEventArgs e)
        {
            if (e.Handled || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None)
                return;

            if (ToolTipCloserAvalonia.CloseAll(suppressReopen: true) || CloseOpenToolTips(suppressReopen: true) || CloseOpenPopups())
            {
                ToolTipCloserAvalonia.TraceLog("MainWindow.OnPreviewKeyDownCloseToolTips: первый ESC закрыл подсказки");
                e.Handled = true;
            }
        }

        private void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Handled || _vm is null)
                return;

            // Блокировка приложения (issue #294): клавиатура главного окна гасится,
            // любое нажатие лишь открывает окно ввода пароля. Окно ввода — отдельное
            // окно, его клавиатура сюда не попадает.
            if (_vm.IsAppLocked)
            {
                _vm.ShowAppUnlockDialog();
                e.Handled = true;
                return;
            }

            // issue #350: движение курсором стрелками ↑/↓ снимает мультивыделение, как
            // обычный клик мышью. Условия: без модификаторов (Ctrl/Shift-стрелки не
            // задеваем), фокус внутри дерева (в полях ввода стрелки правят текст),
            // набор активен. Событие НЕ помечаем обработанным — навигацию продолжает
            // штатный TreeView.
            if ((e.Key is Key.Up or Key.Down)
                && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt)) == 0
                && FocusIsInsideTree(FocusManager?.GetFocusedElement())
                && _vm.HasBatchSelection)
            {
                _vm.ClearBatchSelection();
            }

            // Ctrl+Alt++ / Ctrl+Alt+- — развернуть/свернуть ветку под курсором (issue #341):
            // явный разбор как и для «всех групп» ниже (KeyBinding на части раскладок
            // срабатывает не всегда, а прямой вызов команды детерминирован). Проверяем
            // РАНЬШЕ ветки Ctrl+Shift: физическое нажатие «+» на основной клавиатуре
            // требует Shift (реальные модификаторы Control|Alt|Shift+OemPlus), и такая
            // комбинация должна трактоваться как Ctrl+Alt+«+» (ветка), а не как
            // Ctrl+Shift+«+» («развернуть всё», issue #341).
            if ((e.KeyModifiers & KeyModifiers.Control) != 0 &&
                (e.KeyModifiers & KeyModifiers.Alt) != 0)
            {
                if (e.Key is Key.OemPlus or Key.Add)
                {
                    _vm.ExpandBranchCommand.Execute(null);
                    e.Handled = true;
                    return;
                }

                if (e.Key is Key.OemMinus or Key.Subtract)
                {
                    _vm.CollapseBranchCommand.Execute(null);
                    e.Handled = true;
                    return;
                }
            }

            // Ctrl+Shift++ / Ctrl+Shift+- — «развернуть все» / «свернуть все» (issue #160).
            // Дублируем назначенные в RegisterHotkeys KeyBindings надёжным явным разбором:
            // KeyBinding/KeyGesture на части раскладок и при разном состоянии фокуса
            // срабатывают только со второго нажатия. Прямой вызов тех же команд, что и у
            // кнопок верхней панели, делает хоткей детерминированным с первого нажатия.
            // Если привязка уже обработала жест (e.Handled == true), сюда не доходим —
            // повторного срабатывания нет. Alt исключается: Control|Alt|Shift+OemPlus
            // («Ctrl+Alt+плюс» физически) уже обработан выше как ветка (issue #341).
            if ((e.KeyModifiers & KeyModifiers.Control) != 0 &&
                (e.KeyModifiers & KeyModifiers.Shift) != 0 &&
                (e.KeyModifiers & KeyModifiers.Alt) == 0)
            {
                if (e.Key is Key.OemPlus or Key.Add)
                {
                    _vm.ExpandAllGroupsCommand.Execute(null);
                    e.Handled = true;
                    return;
                }

                if (e.Key is Key.OemMinus or Key.Subtract)
                {
                    _vm.CollapseAllGroupsCommand.Execute(null);
                    e.Handled = true;
                    return;
                }
            }

            // Закладки: установка, навигация, очистка и запуск Конфигуратора.
            // Надёжный fallback для наборов цифр с Ctrl/Ctrl+Alt, которые могут
            // перехватываться фокусом или системой.
            var km = e.KeyModifiers;
            if ((km & KeyModifiers.Control) != 0)
            {
                var shiftKm = (km & KeyModifiers.Shift) != 0;
                var altKm = (km & KeyModifiers.Alt) != 0;

                // Ctrl+Shift+P — поставить/снять закладку выбранной базы.
                if (e.Key == Key.P && shiftKm && !altKm)
                {
                    _vm.ToggleBookmarkForCurrent();
                    e.Handled = true;
                    return;
                }

                // Меню закладок (issue #356): настраиваемый хоткей, по умолчанию Ctrl+B.
                if (Controls.HotkeyBox.TryParse(_vm.HotkeyBookmarksMenu, out var bookmarksGesture)
                    && bookmarksGesture is not null
                    && e.Key == bookmarksGesture.Key
                    && km == bookmarksGesture.KeyModifiers)
                {
                    ShowBookmarksMenu();
                    e.Handled = true;
                    return;
                }

                // Меню служб (issue #11, пункт 6): настраиваемый хоткей, по умолчанию
                // Ctrl+Shift+Alt+S. Показываем подменю служб у курсора, как меню закладок.
                if (Controls.HotkeyBox.TryParse(_vm.HotkeyServicesMenu, out var servicesMenuGesture)
                    && servicesMenuGesture is not null
                    && e.Key == servicesMenuGesture.Key
                    && km == servicesMenuGesture.KeyModifiers)
                {
                    ShowServicesMenu();
                    e.Handled = true;
                    return;
                }

                // Ctrl+Alt+X — очистить все закладки.
                if (e.Key == Key.X && altKm && !shiftKm)
                {
                    _vm.ClearAllBookmarks();
                    e.Handled = true;
                    return;
                }

                bool isDigit = (e.Key >= Key.D1 && e.Key <= Key.D9)
                    || (e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9);
                if (isDigit)
                {
                    int num = e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9
                        ? e.Key - Key.NumPad0
                        : e.Key - Key.D0;
                    if (shiftKm && !altKm)
                    {
                        _vm.AssignBookmarkSlot(_vm.SelectedInfobase, num);
                        e.Handled = true;
                        return;
                    }
                    if (altKm && !shiftKm)
                    {
                        _vm.LaunchBookmark(num, true);
                        e.Handled = true;
                        return;
                    }
                    if (!shiftKm && !altKm)
                    {
                        _vm.NavigateToBookmark(num);
                        e.Handled = true;
                        return;
                    }
                }
            }

            // Alt+E — запустить все закладки.
            if (e.Key == Key.E && km == KeyModifiers.Alt)
            {
                _vm.LaunchAllBookmarks();
                e.Handled = true;
                return;
            }

            // Хоткеи действий с Shift (issue #32): надёжный матчинг по имени физической
            // клавиши (Key.ToString()) наряду с KeyBindings, у которых сочетание
            // Shift+печатная клавиша на части раскладок/систем не срабатывает.
            // Системные сочетания закладок и ручной разбор «±» обработаны выше —
            // приоритет сохранён. Если KeyBinding уже сработал (e.Handled), сюда не
            // доходим: повторного выполнения нет.
            if (TryHandleUserHotkey(e))
                return;

            // Пользовательские действия по горячей клавише (0.3.9.198): в самом конце
            // цепочки — системные хоткеи (KeyBindings) и закладки имеют приоритет.
            // Обработка во всплывающем KeyDown, а не в KeyBindings: сочетания, совпадающие
            // с правкой текста, не отберут клавишу у поля ввода (как Delete выше).
            if (HandleCustomActionHotkey(e))
                return;

            // Esc при открытом диалоге закрывает сам диалог. Пока пользователь не
            // кликнул внутри диалога, событие приходит именно сюда: сфокусированной
            // остаётся кнопка главного окна, которой диалог и открыли, а клавиатурное
            // событие Avalonia ведёт вверх по дереву от сфокусированного элемента и
            // маршрута диалога не задевает вовсе (issue #226). После клика внутри
            // маршрут идёт через диалог, и Esc обрабатывает его собственный OnKeyDown.
            // Фокус в диалог не переносим: первым элементом обхода в безрамочном окне
            // оказывается кнопка «Свернуть» собственной полосы заголовка, и рамка
            // фокуса вставала бы на неё.
            // Issue #160: закрываем ровно один — самый верхний — диалог. Если верхнее
            // окно само содержит открытый дочерний диалог (настройки → редактор),
            // CloseOnEscape закроет именно дочерний, а не весь стек окон.
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None
                && TopmostModalDialog() is { } dialog)
            {
                dialog.CloseOnEscape();
                e.Handled = true;
                return;
            }

            // issue #207: Esc в поле поиска с непустым текстом очищает запрос, окно в трей
            // не уводим. Проверка «фокус в поле + непустой текст» — иначе Esc работает как
            // раньше (закрытие подсказок/попапов, уход в трей).
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None
                && _searchBox.IsFocused
                && !string.IsNullOrEmpty(_searchBox.Text))
            {
                _vm.ClearSearchCommand.Execute(null);
                e.Handled = true;
                return;
            }

            // Сначала закрываем открытую подсказку и пользовательские Popup/оверлеи главного окна
            // (issue #261): первый ESC прячет элемент, а не уводит окно в трей. Иначе окно
            // сворачивается, а всплывающий элемент остаётся «висеть». После закрытия модального
            // диалога (ветка выше) не трогаем. Основной путь — общий механизм
            // ToolTipCloserAvalonia.CloseAll (issue #270); собственные CloseOpenToolTips/
            // CloseOpenPopups оставлены резервом для совместимости с текущим поведением.
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None
                && (ToolTipCloserAvalonia.CloseAll(suppressReopen: true) || CloseOpenToolTips(suppressReopen: true) || CloseOpenPopups()))
            {
                e.Handled = true;
                return;
            }

            // Esc уводит окно в трей, если так задано настройкой. В поле ввода
            // клавиша остаётся своей: там ей отменяют правку.
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None
                && _vm.EscapeToTray && _vm.ShowTrayIcon && CanRestoreHiddenWindow
                && FocusManager?.GetFocusedElement() is not TextBox
                // При открытом модальном диалоге (свойства базы, настройки) Esc
                // должен закрывать только сам диалог, а не уводить главное окно
                // в трей (issue #226).
                && !HasOpenModalDialog())
            {
                SaveWindowLayout();
                _vm.PersistSettings();
                ApplyTrayVisibility();
                Hide();
                e.Handled = true;
                return;
            }
            if (!Controls.HotkeyBox.TryParse(_vm.HotkeyDelete, out var gesture) || gesture is null)
                return;
            if (e.Key != gesture.Key || e.KeyModifiers != gesture.KeyModifiers)
                return;

            // Только для текстовых клавиш без модификаторов: назначенное F8
            // должно работать и в поле ввода, как любая другая горячая клавиша.
            var isTextEditingKey = gesture.KeyModifiers == KeyModifiers.None
                && gesture.Key is Key.Delete or Key.Back or Key.Insert;
            if (isTextEditingKey && FocusManager?.GetFocusedElement() is TextBox)
                return;

            if (_vm.DeleteInfobaseCommand.CanExecute(null))
                _vm.DeleteInfobaseCommand.Execute(null);
            e.Handled = true;
        }

        /// <summary>
        /// Показывает контекстное меню закладок (Ctrl+B). Для каждой закладки —
        /// запуск Предприятия/Конфигуратора, переход и снятие; внизу — «Очистить все».
        /// </summary>
        private void ShowBookmarksMenu()
        {
            if (_vm is not { } vm)
                return;
            // issue #16: меню закладок собирается в коде и должно подчиняться скинингу —
            // стиль ModernContextMenu (карточный фон, контур, MinWidth 280), как у остальных
            // контекстных меню главного окна.
            var menu = new ContextMenu().Styled(Themes.ControlThemes.ModernContextMenu);
            var bookmarks = vm.GetBookmarks();

            if (bookmarks.Count == 0)
            {
                menu.Items.Add(new MenuItem { Header = LocalizationManager.T("Main.BookmarksNone"), IsEnabled = false }
                    .Styled(Themes.ControlThemes.ModernMenuItem));
            }
            else
            {
                foreach (var (number, ib) in bookmarks)
                {
                    var sub = new MenuItem { Header = string.Format(LocalizationManager.T("Main.BookmarksItem"), number, ib.Name) }
                        .Styled(Themes.ControlThemes.ModernMenuItem);
                    sub.Items.Add(new MenuItem
                    {
                        Header = string.Format(LocalizationManager.T("Main.BookmarksEnterprise"), number),
                        Command = new ViewModels.RelayCommand(_ => _vm.LaunchBookmark(number, false))
                    }.Styled(Themes.ControlThemes.ModernMenuItem));
                    sub.Items.Add(new MenuItem
                    {
                        Header = string.Format(LocalizationManager.T("Main.BookmarksConfigurator"), number),
                        Command = new ViewModels.RelayCommand(_ => _vm.LaunchBookmark(number, true))
                    }.Styled(Themes.ControlThemes.ModernMenuItem));
                    sub.Items.Add(new MenuItem
                    {
                        Header = string.Format(LocalizationManager.T("Main.BookmarksNavigate"), number),
                        Command = new ViewModels.RelayCommand(_ => _vm.NavigateToBookmark(number))
                    }.Styled(Themes.ControlThemes.ModernMenuItem));
                    sub.Items.Add(new Separator());
                    sub.Items.Add(new MenuItem
                    {
                        Header = LocalizationManager.T("Main.BookmarksRemove"),
                        Command = new ViewModels.RelayCommand(_ => _vm.RemoveBookmark(ib))
                    }.Styled(Themes.ControlThemes.ModernMenuItem));
                    menu.Items.Add(sub);
                }
                menu.Items.Add(new Separator());
            }

            menu.Items.Add(new MenuItem
            {
                Header = LocalizationManager.T("Main.BookmarksClearAll"),
                Command = new ViewModels.RelayCommand(_ => _vm.ClearAllBookmarks())
            }.Styled(Themes.ControlThemes.ModernMenuItem));

            // issue #356 (комментарий 2): меню закладок участвует в стабилизации
            // выделения после закрытия (механизм issue #340) наравне с контекстным
            // меню дерева — клик по строке, закрывший меню, должен выбирать строку.
            // Обработчик OnTreeContextMenuIsOpenChanged подписан на все ContextMenu.
            menu.Tag = BatchSelectionHelper.BookmarksMenuTag;

            menu.Open(this);
        }

        /// <summary>
        /// Показывает контекстное меню служб (issue #11, пункт 6) у курсора — как меню
        /// закладок (Ctrl+B). Строится на основе <see cref="ServiceTrayMenuBuilder"/>
        /// (та же модель, что у меню трея): «Настроить…», службы/группы списка и
        /// «Все сервисы» с командами и доступностью.
        /// </summary>
        private void ShowServicesMenu()
        {
            if (_vm is not { } vm)
                return;
            var menu = new ContextMenu().Styled(Themes.ControlThemes.ModernContextMenu);
            foreach (var item in BuildServicesMenuItems())
                menu.Items.Add(ToServiceMenuItem(item));
            menu.Open(this);
        }

        /// <summary>
        /// Адаптер пункта модели меню служб к Avalonia (<see cref="MenuItem"/>) со
        /// стилями скина (ControlThemes.ModernMenuItem), как у остальных контекстных
        /// меню главного окна.
        /// </summary>
        private object ToServiceMenuItem(ServiceMenuItem item)
        {
            switch (item.Kind)
            {
                case ServiceMenuItemKind.Separator:
                    return new Separator();

                case ServiceMenuItemKind.Settings:
                    return new MenuItem
                    {
                        Header = item.Text,
                        Command = new ViewModels.RelayCommand(_ => _vm?.ShowServicesCommand.Execute(null)),
                        // Аудит UI P0-5: цвет из темы, не жёсткий #6B7280.
                        // P1a: шестерёнка — векторная иконка активного набора, не текстовый глиф.
                        Icon = MenuIcon("IconSettings", "@TextSecondaryBrush")
                    }.Styled(Themes.ControlThemes.ModernMenuItem);

                case ServiceMenuItemKind.ServiceSubmenu:
                case ServiceMenuItemKind.GroupSubmenu:
                case ServiceMenuItemKind.AllServicesSubmenu:
                {
                    // Статус группы — в подписи (как в нативном меню трея):
                    // «Имя группы (Частично)»; у службы статус — подсказкой.
                    var text = item.Kind == ServiceMenuItemKind.GroupSubmenu
                              && !string.IsNullOrEmpty(item.StatusText)
                        ? $"{item.Text} ({item.StatusText})"
                        : item.Text;
                    var node = new MenuItem
                    {
                        Header = text,
                        IsEnabled = item.IsEnabled
                    }.Styled(Themes.ControlThemes.ModernMenuItem);
                    // Иконки (замечание 7OH 19.10): служба — кружок статуса; группа —
                    // папка с кружком статуса справа-снизу (как в трее); «Все сервисы» — меню.
                    node.Icon = item.Kind switch
                    {
                        ServiceMenuItemKind.ServiceSubmenu => StatusCircle(item.StatusColorHex),
                        ServiceMenuItemKind.GroupSubmenu => MenuGroupIcon(item.StatusColorHex),
                        _ => MenuIconGlyph("IconMenu", "@PurpleAccentBrush")
                    };
                    if (item.Kind == ServiceMenuItemKind.ServiceSubmenu
                        && !string.IsNullOrEmpty(item.StatusText))
                        ToolTip.SetTip(node, item.StatusText);
                    foreach (var child in item.Children)
                        node.Items.Add(ToServiceMenuItem(child));
                    return node;
                }

                case ServiceMenuItemKind.ServiceCommand:
                case ServiceMenuItemKind.GroupCommand:
                case ServiceMenuItemKind.AllServicesCommand:
                {
                    var action = item.Action ?? ServiceAction.Start;
                    var target = item.Target;
                    var targetName = item.TargetName;
                    var names = item.ServiceNames.ToList();
                    return new MenuItem
                    {
                        Header = item.Text,
                        IsEnabled = item.IsEnabled,
                        Command = new ViewModels.RelayCommand(_ =>
                            ExecuteTrayServiceAction(action, target, targetName, names)),
                        Icon = MenuGlyph(
                            ViewModels.ServiceCommandGlyphs.Glyph(action),
                            ViewModels.ServiceCommandGlyphs.ColorHex(action))
                    }.Styled(Themes.ControlThemes.ModernMenuItem);
                }

                default:
                    return new MenuItem
                    {
                        Header = item.Text,
                        IsEnabled = item.IsEnabled
                    }.Styled(Themes.ControlThemes.ModernMenuItem);
            }
        }

        /// <summary>Цветной глиф-иконка пункта меню (Avalonia).</summary>
        private static Control MenuGlyph(string text, string colorHex) => new TextBlock
        {
            Text = text,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            FontSize = UiMetrics.IconControl,
            Foreground = Themes.ThemeBrushes.FromSpec(colorHex)
        };

        /// <summary>Векторная иконка пункта меню по ключу <c>Icon*</c> (P1b).</summary>
        private static Control MenuIconGlyph(string iconKey, string colorHex)
            => IconHelper.MakeIcon(iconKey, UiMetrics.IconControl, Themes.ThemeBrushes.FromSpec(colorHex));

        /// <summary>Кружок статуса службы в пункте меню (цвет StatusColorHex).</summary>
        private static Control StatusCircle(string colorHex)
        {
            var circle = new Border
            {
                Width = 11,
                Height = 11,
                CornerRadius = new CornerRadius(5.5),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            if (!string.IsNullOrWhiteSpace(colorHex))
            {
                try { circle.Background = new SolidColorBrush(Color.Parse(colorHex)); }
                catch { circle.Background = Themes.ThemeBrushes.Get("TextSecondaryBrush", "#64748B"); }
            }
            else
            {
                // Без статуса — тематизированная нейтральная кисть (аудит UI) вместо Brushes.Gray.
                circle.Background = Themes.ThemeBrushes.Get("TextSecondaryBrush", "#64748B");
            }
            return circle;
        }

        /// <summary>
        /// Иконка группы служб в пункте меню — «микс» (замечание 7OH 19.10): папка +
        /// кружок статуса группы справа-снизу (цвет StatusColorHex), как в трее.
        /// </summary>
        private static Control MenuGroupIcon(string statusColorHex)
        {
            var grid = new Grid { Width = 20, Height = 20 };
            grid.Children.Add(IconHelper.MakeIcon("IconPackage", UiMetrics.IconControl,
                Themes.ThemeBrushes.Get("PurpleAccentBrush", "#7C3AED")));
            if (!string.IsNullOrWhiteSpace(statusColorHex))
            {
                grid.Children.Add(new Border
                {
                    Width = 7,
                    Height = 7,
                    CornerRadius = new CornerRadius(3.5),
                    Background = new SolidColorBrush(Color.Parse(statusColorHex)),
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 1, 1),
                    BorderBrush = Themes.ThemeBrushes.Get("CardBackgroundBrush", "#FFFFFF"),
                    BorderThickness = new Thickness(1)
                });
            }
            return grid;
        }

        /// <summary>
        /// Верхнее по Z-порядку открытое окно, если это диалог, унаследованный от
        /// <see cref="ModalWindowBase"/>, иначе <c>null</c>. Порядок берём у платформы
        /// (<see cref="Window.SortWindowsByZOrder"/>), а не порядок открытия: у окон
        /// без отношения владения он последнему открытому не равен. Если сверху лежит
        /// окно другого рода (сообщение, ход обновления), метод возвращает <c>null</c>:
        /// закрывать вместо него диалог под ним нельзя.
        /// </summary>
        private ModalWindowBase? TopmostModalDialog()
        {
            if (Avalonia.Application.Current?.ApplicationLifetime
                    is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
                return null;

            var visible = new List<Window>();
            foreach (var window in desktop.Windows)
            {
                if (!ReferenceEquals(window, this) && window.IsVisible)
                    visible.Add(window);
            }

            if (visible.Count == 0)
                return null;

            var ordered = visible.ToArray();
            Window.SortWindowsByZOrder(ordered);
            return ordered[ordered.Length - 1] as ModalWindowBase;
        }

        /// <summary>
        /// Есть ли открытый модальный дочерний диалог (свойства базы, настройки и т.п.).
        /// Все дополнительные окна в приложении показываются модально (ShowDialog/
        /// ShowDialogSync). Проверяем флаг IsVisible, а не IsActive: на Linux/X11 окно
        /// после открытия не всегда сразу получает активацию (issue #226), и по одному
        /// лишь IsActive мы бы не распознали открытый диалог — тогда Esc уводил бы главное
        /// окно в трей, не закрыв диалог. Если видимо любое окно, кроме главного, Esc
        /// должен обработать сам диалог (см. ModalWindowBase.OnKeyDown), а не главное окно.
        /// Закрытые окна в списке имеют IsVisible == false и на результат не влияют.
        /// </summary>
        private bool HasOpenModalDialog()
        {
            if (Avalonia.Application.Current?.ApplicationLifetime
                    is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
                return false;

            foreach (var window in desktop.Windows)
            {
                if (!ReferenceEquals(window, this) && window.IsVisible)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Закрывает открытую всплывающую подсказку (ToolTip) главного окна.
        /// Используется при нажатии ESC (issue #261): первый ESC должен скрыть подсказку,
        /// а не сворачивать/закрывать окно. Возвращает true, если была закрыта хотя бы одна.
        /// <paramref name="suppressReopen"/> включает подавление повторного открытия только
        /// в ESC-путях (issue #131).
        /// </summary>
        private bool CloseOpenToolTips(bool suppressReopen = false)
        {
            var closed = false;

            // Основной путь: закрываем ВСЕ открытые подсказки через их владельцев, записанных
            // класс-обработчиком изменения ToolTip.IsOpenProperty (см. MainWindow.Avalonia.cs).
            // Это надёжнее обхода визуального дерева, потому что открытый ToolTip рендерится
            // попапом в оверлейном слое TopLevel, который не всегда входит в GetVisualChildren()
            // окна, а ToolTip.GetIsOpen на владельце может не отражать фактически показанный попап.
            foreach (var owner in _openToolTipOwners.ToArray())
            {
                if (ToolTip.GetIsOpen(owner))
                {
                    ToolTip.SetIsOpen(owner, false);
                    closed = true;
                    // Подавляем повторное автоматическое открытие подсказки только для ESC
                    // (issues #261, #131): при обычной потере фокуса подсказка открывается снова.
                    SuppressToolTipOwner(owner, suppressReopen);
                }
            }
            if (closed)
            {
                _openToolTipOwners.Clear();
                return true;
            }

            // Страховка по оверлейному слою TopLevel (там живут открытые попапы ToolTip) не
            // нужна: владелец любого открытого тултипа гарантированно записан в
            // _openToolTipOwners класс-обработчиком ToolTip.IsOpenProperty выше, поэтому основной
            // путь уже покрывает и попапы оверлея. Отдельный обход OverlayLayer.Children через
            // PopupHost опущен: в Avalonia 11.3 этот тип internal, а логику закрытия дублировал
            // бы без выгоды.

            // Резервный путь: старый обход визуального дерева окна и цепочки визуальных
            // родителей сфокусированного элемента (владелец мог оказаться вне оверлея).
            if (!closed)
            {
                CloseIn(this);
                if (FocusManager?.GetFocusedElement() is Visual focused)
                {
                    for (var node = focused; node is not null; node = node.GetVisualParent())
                    {
                        if (node is Control control && ToolTip.GetIsOpen(control))
                        {
                            ToolTip.SetIsOpen(control, false);
                            closed = true;
                            SuppressToolTipOwner(control, suppressReopen);
                        }
                    }
                }
            }

            return closed;

            void CloseIn(Visual node)
            {
                if (node is Control control && ToolTip.GetIsOpen(control))
                {
                    ToolTip.SetIsOpen(control, false);
                    closed = true;
                    SuppressToolTipOwner(control, suppressReopen);
                }

                foreach (var child in node.GetVisualChildren())
                    CloseIn(child);
            }
        }

        /// <summary>
        /// Закрывает пользовательские всплывающие элементы (Popup) главного окна, которые не
        /// являются ни стандартным <see cref="Avalonia.Controls.ToolTip"/>, ни
        /// <see cref="Avalonia.Controls.ContextMenu"/> (issue #261). На скриншотах 7OH таких
        /// элементов два; после фикса контекстных меню в 0.3.9.17 они оставались открытыми по ESC,
        /// из-за чего окно уходило в трей, а попап «висел». Обходим визуальное дерево окна и гасим
        /// открытые пользовательские Popup. ToolTip и ContextMenu рендерятся в оверлейном слое
        /// (вне визуального дерева окна), поэтому этот путь их не задевает (тултипы закрываются в
        /// <see cref="CloseOpenToolTips"/>). Возвращает true, если был закрыт хотя бы один Popup.
        /// </summary>
        private bool CloseOpenPopups()
        {
            var closed = false;
            foreach (var node in this.GetVisualDescendants())
            {
                if (node is Avalonia.Controls.Primitives.Popup { IsOpen: true } popup)
                {
                    popup.IsOpen = false;
                    closed = true;
                }
            }
            return closed;
        }

        private void AddHotkey(string? gesture, System.Windows.Input.ICommand? command)
        {
            if (command is null)
                return;
            if (!string.IsNullOrWhiteSpace(gesture))
                _hotkeyCommands.Add((gesture, command));
            if (!Controls.HotkeyBox.TryParse(gesture, out var parsed) || parsed is null)
                return;
            KeyBindings.Add(new KeyBinding { Gesture = parsed, Command = command });
        }

        /// <summary>
        /// Переводит модификаторы Avalonia в платформонезависимые флаги
        /// <see cref="Workspace1C.Services.HotkeyModifiers"/> (для чистого матчинга).
        /// </summary>
        private static Services.HotkeyModifiers ToHotkeyModifiers(KeyModifiers m)
        {
            var result = Services.HotkeyModifiers.None;
            if ((m & KeyModifiers.Control) != 0) result |= Services.HotkeyModifiers.Control;
            if ((m & KeyModifiers.Shift) != 0) result |= Services.HotkeyModifiers.Shift;
            if ((m & KeyModifiers.Alt) != 0) result |= Services.HotkeyModifiers.Alt;
            if ((m & KeyModifiers.Meta) != 0) result |= Services.HotkeyModifiers.Windows;
            return result;
        }

        /// <summary>
        /// Надёжный матчинг настраиваемых хоткеев действий (issue #32): сравнивает
        /// сохранённое сочетание с фактическим нажатием по имени физической клавиши
        /// (e.Key.ToString()) и наборам модификаторов. Работает ТОЛЬКО для сочетаний,
        /// содержащих Shift (без Shift хоткеи продолжают работать через KeyBindings,
        /// как и раньше). Печатные клавиши при фокусе в текстовом вводе не
        /// перехватываются — как в <see cref="HandleCustomActionHotkey(KeyEventArgs)"/>.
        /// </summary>
        private bool TryHandleUserHotkey(KeyEventArgs e)
        {
            if (_vm is null || _vm.IsCustomActionRunning)
                return false;

            var keyName = e.Key.ToString();
            var mods = ToHotkeyModifiers(e.KeyModifiers);
            if ((mods & Services.HotkeyModifiers.Shift) == 0)
                return false;

            // Не отбираем печатные клавиши у полей ввода: там Shift+буква/цифра печатает
            // символ, и правка уже обработана полем. Непечатающие (F-клавиши и т.п.)
            // работают и при фокусе в тексте, как и через KeyBindings.
            if (FocusManager?.GetFocusedElement() is TextBox)
            {
                if (Services.HotkeyMatcher.IsTextProducingKey(keyName))
                    return false;
            }

            foreach (var (gesture, command) in _hotkeyCommands)
            {
                if (!Services.HotkeyMatcher.Matches(gesture, keyName, mods))
                    continue;
                command.Execute(null);
                e.Handled = true;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Выполняет пользовательское действие по совпавшей горячей клавише (0.3.9.198):
        /// ключ <see cref="MainViewModel.HotkeyCustomActions"/> разбирается
        /// <see cref="Controls.HotkeyBox.TryParse"/> и сравнивается с текущим нажатием;
        /// контекст — как в подменю (мультивыделение → база → группа,
        /// <see cref="CustomActionExecutionPlan.DetermineMenuContext"/>). Не срабатывает
        /// во время выполнения другого действия и при вводе текста. Возвращает true,
        /// если сочетание распознано как хоткей действия.
        /// </summary>
        private bool HandleCustomActionHotkey(KeyEventArgs e)
        {
            if (_vm is null || _vm.IsCustomActionRunning || _vm.HotkeyCustomActions.Count == 0)
                return false;
            // Не срабатываем, пока вводится текст (поле поиска и т.п.): событие —
            // всплывающее, поэтому клавиша уже передана полю и текстовая правка не страдает.
            if (FocusManager?.GetFocusedElement() is TextBox)
                return false;

            var keyName = e.Key.ToString();
            var mods = ToHotkeyModifiers(e.KeyModifiers);
            foreach (var pair in _vm.HotkeyCustomActions)
            {
                if (!Services.HotkeyMatcher.Matches(pair.Key, keyName, mods))
                    continue;

                var context = CustomActionExecutionPlan.DetermineMenuContext(
                    _vm.BatchSelectedCount,
                    _vm.SelectedInfobase is not null,
                    _vm.SelectedGroupNode is not null);
                if (context is null)
                    return false;
                e.Handled = true;
                _ = ExecuteCustomActionHotkeyAsync(pair.Value, context.Value);
                return true;
            }
            return false;
        }

        /// <summary>Выполняет действие по горячей клавише через общий мост (с тем же подтверждением и индикацией).</summary>
        private async Task ExecuteCustomActionHotkeyAsync(CustomAction action, CustomActionContext context)
        {
            if (_vm is null || _vm.IsCustomActionRunning)
                return;
            // v100114: вызов идёт как fire-and-forget (`_ = …`) по хоткею — ошибка
            // кастомного действия не должна ронять приложение.
            try
            {
                await _vm.ExecuteCustomActionAsync(action, context);
            }
            catch (Exception ex)
            {
                AppServices.GetRequiredService<Services.IAppLogger>().Error(
                    "Ошибка кастомного действия по горячей клавише: " + ex.Message);
            }
        }

        /// <summary>
        /// Находится ли клавиатурный фокус внутри дерева баз (issue #350). Используется
        /// для стрелок: снимать мультивыделение нужно только когда пользователь навигирует
        /// по дереву, а не правит текст или работает с другим контролом окна.
        /// </summary>
        private bool FocusIsInsideTree(Avalonia.Input.IInputElement? focused)
        {
            if (focused is not Avalonia.Visual visual || _tree is null)
                return false;
            for (var current = visual; current is not null; current = current.GetVisualParent())
            {
                if (ReferenceEquals(current, _tree))
                    return true;
            }
            return false;
        }
    }
}
#endif
#if WINDOWS
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;

namespace Workspace1C
{
    public partial class App : Application
    {
        private static Mutex? _instanceMutex;
        private static bool _ownsInstanceMutex;
        private static EventWaitHandle? _activateEvent;
        private static CancellationTokenSource? _activateCts;
        // Issue #362: пространство имен Local\ (а не Global\) — на сервере терминалов (RDS)
        // именованные объекты Global\ видны во всех сессиях: второй пользователь получал
        // UnauthorizedAccessException при создании мьютекса (фатальный диалог) либо тихо
        // завершался, «активируя» окно первого пользователя. Local\ ограничивает область
        // одной сессией: на обычном десктопе поведение не меняется, на RDS каждый
        // пользователь получает свой single-instance scope.
        private const string MutexName = "Local\\Workspace1C_SingleInstance";
        private const string ActivateEventName = "Local\\Workspace1C_Activate";

        protected override void OnStartup(StartupEventArgs e)
        {
            // Единое «стеклянное» оформление всех диалоговых окон: общий хелпер применяет
            // WindowChrome, собственные кнопки окна и полупрозрачную подложку к каждому
            // окну приложения (главное, оформленное самостоятельно, пропускается).
            WindowChromeHelper.RegisterGlobalWindowStyling();

            // Issue #119 (1.0.1.119): единое ограничение размеров окон рабочей областью
            // монитора. Глобальный обработчик покрывает и XAML-окна, и окна, собранные
            // кодом через WpfUi.SetupWindow.
            WindowWorkAreaLimiter.RegisterGlobal();

            // Режим COM-агента перехватывается раньше, в Program.Main: агенту не нужны
            // ни WPF, ни ресурсные словари тем. См. ComReadHost.

            // Показываем любые необработанные ошибки — иначе окно просто не появляется.
            DispatcherUnhandledException += (_, args) =>
            {
                var title = TOr("App.Fatal.Interface", "Ошибка интерфейса");
                LogFatal(title, args.Exception);
                ShowFatalError(title, args.Exception);
                // Убираем «окна-зомби» после сбоя конструктора (issue #270): окно, упавшее во
                // время создания, уже успело попасть в Application.Windows, но никогда не было
                // показано; при ShutdownMode.OnLastWindowClose такое окно держит процесс живым
                // после «Выход» — приложение не завершается.
                RemoveBrokenWindows();
                args.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                {
                    var title = TOr("App.Fatal.Critical", "Критическая ошибка");
                    LogFatal(title, ex);
                    ShowFatalError(title, ex);
                }
            };
            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                // issue #96: фоновая задача раньше не писалась в журнал (только диалог) —
                // полнота централизованного логирования фатальных ошибок.
                var bgTitle = TOr("App.Fatal.BackgroundTask", "Ошибка фоновой задачи");
                LogFatal(bgTitle, args.Exception);
                ShowFatalError(bgTitle, args.Exception);
                args.SetObserved();
            };

            try
            {
                // Загружаем настройки до показа окна, чтобы проверить запрет второго экземпляра.
                AppServices.Configure();
                // Окно «Лицензия» для шлюза ПРО-функций (docs/pro/PRO-EDITION.md).
                Workspace1C.LicenseWindow.RegisterGate();

                // Конфиг отладочных флагов trace.json (issue #347 «Сказ о trace.json»):
                // создаётся при каждом старте рядом с настройками (при первом старте новой
                // версии старый JSONL-журнал мигрирует в trace_menuclose_legacy.json).
                // Ошибки игнорируются — диагностика не должна блокировать запуск.
                try { Services.TraceFlags.EnsureExists(); }
                catch { /* диагностика — вспомогательная возможность */ }

                // Исторический файл кэша форматов rac (issue #39): с 1.0.0.40 кэш рабочих
                // форматов — только в памяти, файл rac_joblist_formats.json больше не
                // создаётся; созданный прежними версиями удаляем при первом старте.
                // Ошибки глушатся — «идиот-файл» не должен мешать запуску.
                try { Services.RacJobListFormatCleaner.Clean(); }
                catch { /* чистка — вспомогательная возможность */ }

                // Портативный режим (функция №1 StartManager, Этап 10): если приложение
                // запущено со сменного носителя (portable.dat рядом с exe или env-флаг),
                // при первом запуске переносим данные из системного каталога в каталог
                // рядом с приложением, чтобы настройки хранились и переносились вместе.
                // Выполняется ДО инициализации профилей, чтобы репозиторий сразу писал
                // в портативный каталог (PlatformPaths.AppDataDirectory учитывает режим).
                try { Services.PortablePaths.EnsurePortableData(); }
                catch { /* портативный режим — вспомогательная возможность */ }

                // Инициализируем учётные записи (профили): загружаем реестр, при первом
                // запуске мигрируем легаси-данные в профиль по умолчанию. Репозиторий
                // читает/пишет файлы данных в каталог активного профиля.
                var profileService = AppServices.GetRequiredService<IProfileService>();
                profileService.EnsureInitialized();

                // Issue #164: настройки активного профиля читаем ДО окна входа — по ним
                // решается, нужно ли активировать уже работающий экземпляр. Раньше проверка
                // одиночного экземпляра стояла после LoginWindow.ShowLogin: повторный запуск
                // ярлыком (в т.ч. из трея) сначала спрашивал пароль профиля, и только потом
                // обнаруживал работающее приложение и завершался.
                var startupRepository = AppServices.GetRequiredService<IInfobaseRepository>();
                AppSettings startupSettings;
                try
                {
                    startupSettings = startupRepository.LoadSettings();
                }
                catch
                {
                    startupSettings = new AppSettings();
                }

                // Issue #183: режим оформления дочерних окон (системная рамка или
                // собственная «стеклянная» шапка) нужен уже окну входа и прочим
                // диалогам до создания главного окна. Правило единое с главным окном:
                // на Windows по умолчанию — системная рамка.
                WindowChromeHelper.ConfigureSystemTitleBar(
                    SystemTitleBarPolicy.ResolveEffective(startupSettings, isWindows: true));

                // Команды контекстного меню проводника (функция №12): --register / --launch / --designer.
                // Выполняются после инициализации активного профиля (репозиторий уже указывает на его
                // каталог данных) и до проверки одиночного экземпляра: даже если приложение уже запущено,
                // эта команда обрабатывается здесь, а затем запускается ещё один полноценный процесс.
                ExplorerCommandLine.TryHandle(e.Args);

                // Issue #164: гейт одиночного экземпляра выполняется ДО показа окна входа.
                // Второй процесс просит работающий экземпляр показать окно (в т.ч. из трея)
                // и завершается, не спрашивая пароль. Если приложение заблокировано, пароль
                // по-прежнему запросит уже работающий экземпляр (RestoreFromTray →
                // ShowAppUnlockDialog). Слушатель активации запускает только первичный экземпляр.
                if (StartupInstancePolicy.ShouldUseSingleInstanceGate(startupSettings.AllowMultipleInstances))
                {
                    // Issue #362: new Mutex может бросить UnauthorizedAccessException на сервере
                    // терминалов (например, при конфликтующих правах доступа к именованным
                    // объектам). Раньше исключение падало в общий catch старта и показывало
                    // фатальный диалог «Не удалось запустить приложение». Теперь при отказе
                    // доступа запускаемся без гейта второго экземпляра — приложение работает,
                    // просто не подавляет второй запуск.
                    try
                    {
                        _instanceMutex = new Mutex(true, MutexName, out var createdNew);
                        // Владение мутексом получает только экземпляр, создавший его (createdNew == true).
                        // Повторный запуск владение не получает, поэтому ReleaseMutex() в OnExit допустим
                        // только при нашем владении: иначе он бросает ApplicationException
                        // «Object synchronization method was called from an unsynchronized block of code»,
                        // и под отладчиком с остановкой на исключениях это выглядит как падение.
                        _ownsInstanceMutex = createdNew;
                        if (StartupInstancePolicy.ShouldActivateExistingInstance(
                                startupSettings.AllowMultipleInstances, createdNew))
                        {
                            // Уже запущен другой экземпляр — просим его показать окно (в т.ч. из трея) и выходим.
                            SignalExistingInstance();
                            Shutdown();
                            return;
                        }

                        // Слушаем сигнал от повторных запусков, чтобы поднять окно (в том числе из трея).
                        StartActivationListener();
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Доступ к именованному объекту запрещён (возможен на RDS при
                        // специфичных политиках безопасности) — запускаемся без гейта.
                        _ownsInstanceMutex = false;
                    }
                }

                // Окно входа создаётся первым и становится главным окном приложения
                // (Application.MainWindow). При ShutdownMode=OnLastWindowClose его закрытие
                // после успешного входа молча гасило бы приложение раньше, чем появится
                // главное окно (issue #193). Поэтому на время старта завершение только
                // явное, а прежний режим возвращается после показа главного окна.
                var shutdownModeBeforeStartup = ShutdownMode;
                ShutdownMode = ShutdownMode.OnExplicitShutdown;

                // Окно авторизации показываем, если учётных записей несколько (выбор профиля
                // по аналогии со списком пользователей 1С), а также если единственная запись
                // защищена паролем (issue #164): без пароля вход невозможен. CurrentProfile
                // может быть null при повреждённом profiles.json — условие безопасно к null.
                if (profileService.Profiles.Count > 1 || profileService.CurrentProfile?.HasPassword == true)
                {
                    // Локализацию поднимаем до показа окна: настройки профиля прочитаны
                    // выше, а без словаря окно входа показывает ключи (Auth.Title,
                    // Auth.SelectAccountHint, Auth.Login, Common.Cancel) вместо подписей
                    // (issue #189). Язык берётся из профиля, активного с прошлого запуска,
                    // и уточняется после выбора.
                    try
                    {
                        LocalizationManager.Instance.Initialize(startupSettings.Language);
                    }
                    catch
                    {
                        LocalizationManager.Instance.Initialize(null);
                    }

                    var (selectedId, passwordEntered) = LoginWindow.ShowLogin(profileService);
                    if (selectedId == null)
                    {
                        // Вход отменён — завершаем приложение.
                        Shutdown();
                        return;
                    }
                    profileService.SetCurrentProfile(selectedId);
                    // Вход с паролем автоматически разблокирует приватные базы (0.3.9.85).
                    if (passwordEntered)
                        profileService.MarkPrivateBasesUnlocked();
                }

                ProfileBackupService.DataDirectoryResolver = () => profileService.CurrentProfileDataDirectory;

                // Конфиг отладочных флагов trace.json живёт в каталоге АКТИВНОГО ПРОФИЛЯ
                // (рядом с settings.json, issue #347): до выбора профиля EnsureExists выше
                // создавал его в корне каталога данных — переносим при загрузке настроек
                // профиля (если в профильном каталоге файла ещё нет).
                try { Services.TraceFlags.SetProfileDataDirectory(profileService.CurrentProfileDataDirectory); }
                catch { /* диагностика — вспомогательная возможность */ }

                var repository = AppServices.GetRequiredService<IInfobaseRepository>();
                AppSettings settings;
                try
                {
                    settings = repository.LoadSettings();
                }
                catch
                {
                    settings = new AppSettings();
                }

                // Восстановление профиля из указанного каталога резервной копии
                // (например, после переустановки системы): настройки, список баз
                // (с пользователями и паролями запуска), группы и ibases.v8i.
                // Файлы копируются до загрузки данных главным окном, поэтому приложение
                // сразу открывается с привычным состоянием. Настройки перечитываются,
                // чтобы последующие этапы запуска использовали восстановленные значения.
                if (settings.ProfileRestoreOnStartup
                    && !string.IsNullOrWhiteSpace(settings.ProfileBackupDirectory)
                    && ProfileBackupService.HasBackup(settings.ProfileBackupDirectory))
                {
                    try
                    {
                        ProfileBackupService.Restore(settings.ProfileBackupDirectory, settings.IbasesSyncFilePath);
                        try { settings = repository.LoadSettings(); }
                        catch { /* оставляем уже прочитанные настройки */ }
                    }
                    catch (Exception ex)
                    {
                        // Сбой восстановления не должен блокировать запуск.
                        System.Diagnostics.Debug.WriteLine("[profile] Ошибка восстановления профиля: " + ex.Message);
                    }
                }

                // Инициализируем локализацию: выбираем сохранённый язык, иначе язык
                // системы. Внешние языки (.json) подгружаются из папки Languages.
                try
                {
                    LocalizationManager.Instance.Initialize(settings.Language);
                    // Если словарь уже поднят ради окна входа, Initialize выходит сразу,
                    // поэтому язык выбранного профиля применяется отдельно и по тем же
                    // правилам: пустое значение означает язык системы.
                    LocalizationManager.Instance.ApplyPreferredLanguage(settings.Language);
                }
                catch
                {
                    // Локализация не должна блокировать запуск приложения.
                }

                base.OnStartup(e);

                // Применяем сохранённую полноценную тему (FullTheme с миграцией из
                // устаревшего Theme) и накладываем поверх пользовательскую цветовую схему
                // (две палитры). Старые раздельные схемы (активная + слоты светлой/тёмной)
                // мигрируются в единую схему. Порядок важен: сначала встроенная схема темы,
                // затем пользовательская — чтобы выбор пользователя не затирался.
                var mergedScheme = Workspace1C.Models.ColorScheme.FromLegacy(
                    settings.ActiveColorScheme, settings.LightColorScheme, settings.DarkColorScheme);
                var fullTheme = settings.NormalizeThemeSelection();
                ThemeManager.SetOverrides(settings.IconSetOverride, settings.WindowButtonStyleOverride);
                ThemeManager.ApplyFullTheme(fullTheme);
                // Сохранённый базовый вариант (Theme="Dark") применяем поверх полноценной
                // темы: тумблер «Светлая/Тёмная» не меняет FullTheme, и без этого выбора
                // вариант терялся при перезапуске (в т.ч. после автообновления). Вариант
                // задаётся до ApplyScheme — тот выбирает палитру по CurrentTheme.
                // Issue #184: при включённом следовании за режимом ОС стартовый вариант
                // берётся из текущего режима ОС, а сохранённый выбор — только фолбэк
                // (режим ОС неизвестен/детектор недоступен). Так тема, изменённая в
                // системе при закрытом приложении, подхватывается сразу на старте.
                if (StartupThemeResolver.ResolveStartupDarkVariant(settings) is bool darkVariant)
                    ThemeManager.ApplyTheme(darkVariant);
                ThemeManager.ApplyScheme(mergedScheme);
#if DEBUG
                try
                {
                    System.IO.File.AppendAllText(
                        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cm_theme_debug.log"),
                        $"[startup] fullTheme='{fullTheme}' dark={ThemeManager.CurrentTheme == ThemeManager.DarkThemeName} applied='{ThemeManager.CurrentScheme.Name}' " +
                        $"darkSlot='{settings.DarkColorScheme?.Name}' lightSlot='{settings.LightColorScheme?.Name}' " +
                        $"active='{settings.ActiveColorScheme?.Name}'{System.Environment.NewLine}");
                }
                catch { /* не критично */ }
#endif

                var mainWindow = AppServices.GetRequiredService<MainWindow>();
                MainWindow = mainWindow;

                // «Дополнение заголовка» (issue #28): заголовок собирает само окно из
                // актуальных настроек профиля — RefreshWindowTitle пересчитывает и системный
                // Title, и видимую шапку (AppTitleBlock) с суффиксом из шаблона. Это тот же
                // путь, что и после «ОК» настроек. Раньше здесь ставился только Title
                // напрямую, и шапка оставалась без дополнения до открытия настроек (issue #34).
                mainWindow.RefreshWindowTitle();

                // Значок в заголовке главного окна — тот же app.ico (основной значок приложения).
                mainWindow.Icon = LoadAppIconImageSource() ?? mainWindow.Icon;

                // Применяем сохранённые настройки шрифта интерфейса.
                ThemeManager.ApplyFont(mainWindow,
                    settings.FontFamily, settings.FontSize, settings.FontWeight, settings.FontStyle);

                // Диалоги открываются с пользовательским шрифтом (аудит UI 1.0.1.10, п. 1.9):
                // литералы FontFamily="Segoe UI" убраны из разметки окон, значение приходит
                // из настроек при каждой загрузке окна.
                WindowChromeHelper.GlobalFontApplier = w => ThemeManager.ApplyFont(
                    w, settings.FontFamily, settings.FontSize, settings.FontWeight, settings.FontStyle);

                // Применяем индивидуальные настройки шрифта отдельных областей.
                ThemeManager.ApplyElementFonts(mainWindow, settings.ElementFonts);

                // Компактный режим применяется в MainWindow.OnWindowLoaded, когда
                // визуальное дерево уже построено. Здесь его вызывать нельзя:
                // ApplyCompact обходит дерево через VisualTreeHelper, а до показа
                // окна оно ещё пустое, поэтому масштабирование не сработало бы.

                mainWindow.Show();

                // Прежний режим завершения возвращается: на время старта он переключался
                // на явный, иначе закрытие окна входа гасило приложение до появления главного.
                ShutdownMode = shutdownModeBeforeStartup;

                // Уведомление об успешном обновлении приложения (issue #10): маркер
                // «pending_update.json» пишется перед перезапуском для применения новой
                // версии, а сообщение в Telegram/email отправляется ТОЛЬКО отсюда — из
                // новой версии, когда интерфейс готов и каналы уведомлений настроены.
                NotifyPendingUpdate();

                // Диалог «Что нового» после обновления (v100112, F3): при смене версии
                // с прошлого запуска показываем краткую сводку изменений релиза.
                ShowWhatsNewDialog(settings, mainWindow);

                // Фоновая проверка обновлений (Windows/WPF): запускаем после показа
                // главного окна, чтобы не задерживать старт. Работа выполняется
                // асинхронно, UI при этом не блокируется. Режим обновления задаётся
                // единым настройкой (issue #116) вместо пары флагов
                // CheckForUpdatesOnStartup/AutoUpdateEnabled: при режимах
                // InstallOnStartup/DownloadAskInstall/NotifyOnly проверка запускается,
                // при Manual — проверка только вручную.
                var updateService = AppServices.GetRequiredService<UpdateService>();
                var updateMode = settings.GetUpdateMode();
                updateService.ApplyUpdateMode(updateMode);
                // issue #116 п.2 (v1.0.1.49): периодичность фоновой проверки обновлений.
                updateService.ApplyInterval(settings.UpdateCheckIntervalMinutes);
                if (updateMode != AppUpdateMode.Manual)
                    CheckForUpdatesInBackground(updateService);

                // Задания по расписанию (issue #286): запускаем планировщик после входа
                // в профиль и показа главного окна. Он работает, пока приложение запущено.
                try
                {
                    var scheduler = AppServices.GetRequiredService<SchedulerService>();
                    scheduler.Start();
                    // Фоновые функции 1.0.0.69 (мониторинг, Telegram-бот, общий список баз).
                    BackgroundFeatures.Start();
                    // Догоняющее выполнение пропущенных заданий (функция №7): задания,
                    // чьё плановое время наступило, пока приложение было выключено,
                    // выполняются сразу — один раз (если включено в настройках).
                    _ = scheduler.RunCatchUpAsync(settings.CatchUpMissedTasks);
                }
                catch (Exception ex)
                {
                    // Сбой планировщика не должен блокировать запуск приложения.
                    System.Diagnostics.Debug.WriteLine("[schedule] Ошибка запуска планировщика: " + ex.Message);
                }
            }
            catch (Exception ex)
            {
                // issue #213: при раннем сбое локализация может быть ещё не загружена,
                // тогда T вернёт сам ключ — подставляем встроенный читаемый текст.
                var fatalTitle = TOr("App.Fatal.StartupFailed", "Не удалось запустить приложение");
                LogFatal(fatalTitle, ex);
                ShowFatalError(fatalTitle, ex);
                Shutdown(1);
            }
        }

        /// <summary>
        /// Возвращает перевод ключа, а если ключ не найден (словари ещё пусты из-за
        /// сбоя до инициализации локализации), — встроенный запасной текст. Так
        /// фатальное сообщение остаётся читаемым при любом состоянии приложения (issue #213).
        /// </summary>
        private static string TOr(string key, string fallback)
        {
            var text = LocalizationManager.T(key);
            return string.Equals(text, key, StringComparison.Ordinal) ? fallback : text;
        }

        /// <summary>
        /// Отправляет уведомление «Приложение обновлено до версии X» (issue #10),
        /// если при предыдущем запуске было выполнено обновление и новая версия
        /// реально запустилась. Маркер пишется перед перезапуском (в
        /// <see cref="UpdateService.DownloadAndInstallAutoAsync"/>), читается и
        /// удаляется здесь. Уведомление уходит по включённым каналам
        /// (Telegram/email/system) при событии <see cref="NotificationEvent.Update"/>,
        /// поэтому уважает фильтр «Уведомлять о новых версиях». Ошибки не роняют старт.
        /// </summary>
        private static async void NotifyPendingUpdate()
        {
            try
            {
                var store = AppServices.GetRequiredService<PendingUpdateStore>();
                var marker = store.ReadMarkerAndClear();
                // Issue #116: ручное обновление («Обновить»/«Установить») не требует
                // уведомления после перезапуска — пользователь сам его запустил.
                if (marker is null || !PendingUpdateStore.ShouldNotifyForMarker(marker, VersionInfo.Display()))
                    return;

                // Описание изменений (issue #44): из маркера, а если его записала прежняя
                // версия приложения без описания — из GitHub Releases по тегу (с таймаутом,
                // при недоступности сети уведомление уходит без описания).
                var notes = marker.ReleaseNotes;
                var url = marker.ReleaseUrl;
                if (string.IsNullOrWhiteSpace(notes))
                {
                    try
                    {
                        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                        var fetched = await AppServices.GetRequiredService<GitHubReleaseService>()
                            .GetReleaseNotesByTagAsync(marker.Version, cts.Token).ConfigureAwait(true);
                        if (fetched is { } f)
                        {
                            notes = f.Body;
                            if (string.IsNullOrWhiteSpace(url))
                                url = f.HtmlUrl;
                        }
                    }
                    catch
                    {
                        // Без описания — как раньше.
                    }
                }

                var notifications = AppServices.GetRequiredService<INotificationService>();
                notifications.Show(
                    LocalizationManager.T("App.Title"),
                    UpdateNotificationText.BuildInstalledMessage(marker.Version, notes, url),
                    NotificationKind.Success,
                    NotificationEvent.Update);
            }
            catch
            {
                // Уведомление не должно блокировать запуск приложения.
            }
        }

        /// <summary>
        /// Диалог «Что нового» после обновления (v100112, F3): если версия изменилась
        /// с прошлого запуска (<see cref="WhatsNewService.ShouldShow"/>) — компактный
        /// диалог со сводкой изменений релиза. Версия помечается показанной ДО открытия
        /// диалога (сбой не должен показывать его повторно); галка «Показывать при
        /// запуске» применяется к настройкам после закрытия. Ошибки не роняют старт.
        /// </summary>
        private void ShowWhatsNewDialog(Models.AppSettings settings, Window owner)
        {
            try
            {
                if (!Services.WhatsNewService.ShouldShow(settings))
                    return;
                Services.WhatsNewService.MarkShown(settings);
                try
                {
                    AppServices.GetRequiredService<IInfobaseRepository>().SaveSettings(settings);
                }
                catch
                {
                    // Сохранение настройки — вспомогательное: диалог важнее.
                }

                var dialog = new WhatsNewWindow(settings) { Owner = owner };
                dialog.ShowDialog();
                dialog.ApplyShowOnStart();
                try
                {
                    AppServices.GetRequiredService<IInfobaseRepository>().SaveSettings(settings);
                }
                catch
                {
                    // Сбой сохранения не должен ронять старт приложения.
                }
            }
            catch
            {
                // Диалог не должен блокировать запуск приложения.
            }
        }

        /// <summary>
        /// Запускает фоновую проверку обновлений и не ждёт её завершения.
        /// Внутренние ошибки ловятся в <see cref="UpdateService"/>, здесь лишь
        /// дополнительно страхуемся, чтобы исключение не уронило поток.
        /// </summary>
        private static async void CheckForUpdatesInBackground(UpdateService updateService)
        {
            try
            {
                await updateService.CheckForUpdatesAsync().ConfigureAwait(false);
            }
            catch
            {
                // Фоновая проверка не должна влиять на запуск и работу приложения.
            }
        }

        /// <summary>
        /// Загружает значок приложения (app.ico) для заголовка главного окна.
        /// Использует IconBitmapDecoder — WPF-декодер именно для .ico-файлов.
        /// </summary>
        private static System.Windows.Media.ImageSource? LoadAppIconImageSource()
        {
            try
            {
                var uri = new Uri("pack://application:,,,/app.ico", UriKind.Absolute);
                var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(
                    uri,
                    System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                return decoder.Frames[0];
            }
            catch { return null; }
        }

        /// <summary>
        /// Записывает полный стек-трейс фатальной ошибки в лог-файл (для диагностики).
        /// Сам по себе не бросает исключений, даже если логирование недоступно.
        /// </summary>
        private static void LogFatal(string title, Exception ex)
        {
            try
            {
                var logger = AppServices.GetRequiredService<IAppLogger>();
                var sb = new StringBuilder();
                sb.AppendLine(title);
                // issue #96: контекст в каждой фатальной записи — версия, ОС, разрядность,
                // время; чтобы репорт пользователя можно было сопоставить с релизом без
                // дополнительных вопросов.
                sb.AppendLine("Версия: " + VersionInfo.Display());
                try
                {
                    sb.AppendLine("ОС: " + System.Runtime.InteropServices.RuntimeInformation.OSDescription
                                  + " (" + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture + ")");
                }
                catch
                {
                    sb.AppendLine("ОС: " + Environment.OSVersion.VersionString);
                }
                sb.AppendLine("Время: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("Исключение: " + ex.GetType().FullName);
                sb.AppendLine("Сообщение: " + ex.Message);
                // Полный стек БЕЗ обрезки: обрезка оставлена только для диалога
                // (ShowFatalError), журнал должен содержать весь отчёт (issue #96).
                sb.AppendLine("StackTrace:");
                sb.AppendLine(ex.ToString());
                logger.Error(sb.ToString());
            }
            catch
            {
                // Логирование не должно маскировать исходную ошибку.
            }
        }

        private static void ShowFatalError(string title, Exception ex)
        {
            // Тестовый прогон (UiDialogs.SuppressModalDialogs): фатальная ошибка уже
            // записана в журнал вызывающим кодом, реальное окно не показываем.
            if (UiDialogs.SuppressModalDialogs)
            {
                UiDialogs.TraceSuppressed("App.Fatal", title);
                return;
            }

            try
            {
                var sb = new StringBuilder();
                sb.AppendLine(title);
                sb.AppendLine();
                sb.AppendLine(ex.Message);
                if (ex.InnerException != null)
                {
                    sb.AppendLine();
                    sb.AppendLine(TOr("App.Fatal.InternalError", "Внутренняя ошибка:"));
                    sb.AppendLine(ex.InnerException.Message);
                }
                sb.AppendLine();
                sb.AppendLine(ex.GetType().FullName);
                // Не перегружаем пользователя огромным стеком, но даём начало.
                var stack = ex.StackTrace ?? "";
                if (stack.Length > 1200)
                    stack = stack[..1200] + "…";
                sb.AppendLine(stack);
                // issue #96: путь к журналу в тексте диалога — чтобы пользователь сам мог
                // приложить полный отчёт (запись LogFatal выше содержит весь стек).
                try
                {
                    sb.AppendLine();
                    sb.AppendLine(string.Format(
                        TOr("App.Fatal.LogPath", "Полный отчёт (журнал приложения): {0}"),
                        Services.PlatformPaths.LogDirectory));
                }
                catch
                {
                    // Каталог данных не определён — диалог важнее строки с путём.
                }

                AppServices.GetRequiredService<IDialogService>()
                    .ShowError(sb.ToString(), TOr("App.Fatal.Title", "Workspace 1C — ошибка"));
            }
            catch
            {
                // ignore
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Выход очищает сеансовый ключ шифрования паролей (issue #163): пароль
            // учётной записи не должен переживать завершение процесса даже в памяти.
            Services.Secrets.PasswordSession.Clear();

            // Процесс-агент COM закрывается сам, когда закроется его stdin, но при
            // нештатном завершении лучше не полагаться на это и убрать его явно.
            try
            {
                ComReadHost.Shutdown();
            }
            catch
            {
                // ignore
            }

            // Страховка от «зависшего» процесса при выходе (issue #270): закрываем окна,
            // оставшиеся открытыми к моменту завершения (например, «зомби» после сбоя
            // конструктора диалога). В штатном сценарии ShutdownMode.OnLastWindowClose
            // запускает завершение по закрытию последнего окна, и к OnExit все окна уже
            // закрыты; здесь это дополнительная гарантия для нештатных путей.
            CloseRemainingWindows();

            try
            {
                // issue #80 «Настройка логирования»: завершение приложения — направление
                // CM_MAIN_WINDOW; INFO-запись пишется только при включённых категории
                // и общем выключателе CM_ON (по умолчанию выключено).
                Services.Log.Info(Services.LogCategory.MainWindow, "Приложение завершает работу");
            }
            catch
            {
                // ignore
            }

            // Останавливаем планировщик заданий по расписанию (issue #286).
            try
            {
                AppServices.GetRequiredService<SchedulerService>().Stop();
                BackgroundFeatures.Stop();
            }
            catch
            {
                // ignore
            }

            try
            {
                _activateCts?.Cancel();
                _activateCts?.Dispose();
                _activateEvent?.Dispose();
            }
            catch
            {
                // ignore
            }

            try
            {
                // ReleaseMutex корректен только для экземпляра, владеющего мутексом:
                // повторный запуск (createdNew == false) владение не получает, и вызов
                // на чужом мутексе бросает ApplicationException. При закрытии процесса
                // ОС освобождает мутекс автоматически, поэтому пропуск здесь безопасен.
                if (_ownsInstanceMutex)
                    _instanceMutex?.ReleaseMutex();
                _instanceMutex?.Dispose();
            }
            catch
            {
                // ignore
            }

            base.OnExit(e);
        }

        /// <summary>
        /// Закрывает окна, созданные, но так и не показанные (сбой конструктора, issue #270).
        /// Такое окно числится в <see cref="Application.Windows"/>, и при
        /// <see cref="ShutdownMode.OnLastWindowClose"/> приложение после «Выход» не завершается:
        /// режим считает последнее окно открытым. Показанные окна (в т.ч. скрытые в трей) имеют
        /// <c>IsLoaded == true</c> и не затрагиваются, поэтому сценарий «закрытие в трей» не
        /// ломается.
        /// </summary>
        private static void RemoveBrokenWindows()
        {
            try
            {
                var app = Current;
                if (app is null || app.Windows.Count == 0)
                    return;

                for (var i = app.Windows.Count - 1; i >= 0; i--)
                {
                    var window = app.Windows[i];
                    if (window is null || window.IsLoaded)
                        continue;

                    try
                    {
                        window.Close();
                    }
                    catch
                    {
                        // Окно в полуразобранном состоянии: Close может отказать, но попытка
                        // снять его из списка окон не должна маскировать исходную ошибку.
                    }
                }
            }
            catch
            {
                // Очистка не должна маскировать исходную ошибку.
            }
        }

        /// <summary>
        /// Закрывает все оставшиеся окна приложения (issue #270). Используется в
        /// <see cref="OnExit"/> как страховка от «зависшего» процесса: закрытое окно удаляется
        /// из <see cref="Application.Windows"/>, и ничего не держит процесс после завершения.
        /// </summary>
        private static void CloseRemainingWindows()
        {
            try
            {
                var app = Current;
                if (app is null || app.Windows.Count == 0)
                    return;

                for (var i = app.Windows.Count - 1; i >= 0; i--)
                {
                    var window = app.Windows[i];
                    if (window is null)
                        continue;

                    try
                    {
                        window.Close();
                    }
                    catch
                    {
                        // ignore — окно могло быть уже закрыто или находиться в неопределённом
                        // состоянии; это страховочный путь.
                    }
                }
            }
            catch
            {
                // ignore
            }
        }

        /// <summary>
        /// Сообщает уже запущенному экземпляру, что нужно показать главное окно.
        /// Работает и когда окно свёрнуто в трей (MainWindowHandle == 0).
        /// </summary>
        private static void SignalExistingInstance()
        {
            try
            {
                using var evt = EventWaitHandle.OpenExisting(ActivateEventName);
                evt.Set();
            }
            catch
            {
                // Запасной вариант: попытка через handle главного окна.
                try
                {
                    var current = System.Diagnostics.Process.GetCurrentProcess();
                    // Issue #362: фильтруем по SessionId — на сервере терминалов не трогаем
                    // процессы из чужих сессий (иначе SetForegroundWindow достаёт окно
                    // другого пользователя RDS).
                    var currentSessionId = current.SessionId;
                    foreach (var process in System.Diagnostics.Process.GetProcessesByName(current.ProcessName))
                    {
                        if (process.Id == current.Id)
                            continue;

                        try
                        {
                            if (process.SessionId != currentSessionId)
                                continue;
                        }
                        catch
                        {
                            continue; // процесс мог завершиться между перечислениями
                        }

                        var handle = process.MainWindowHandle;
                        if (handle == IntPtr.Zero)
                            continue;

                        ShowWindow(handle, 9); // SW_RESTORE
                        SetForegroundWindow(handle);
                        break;
                    }
                }
                catch
                {
                    // ignore
                }
            }
        }

        /// <summary>
        /// В основном процессе ждёт сигнал от повторных запусков и активирует окно.
        /// </summary>
        private static void StartActivationListener()
        {
            try
            {
                _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
                _activateCts = new CancellationTokenSource();
                var token = _activateCts.Token;

                Task.Run(() =>
                {
                    while (!token.IsCancellationRequested)
                    {
                        try
                        {
                            if (_activateEvent.WaitOne(500))
                            {
                                Current?.Dispatcher?.BeginInvoke(new Action(ActivateMainWindow));
                            }
                        }
                        catch (ObjectDisposedException)
                        {
                            break;
                        }
                        catch
                        {
                            // ignore transient errors
                        }
                    }
                }, token);
            }
            catch
            {
                // ignore — повторный запуск всё равно попытается через handle
            }
        }

        /// <summary>
        /// Показывает и активирует главное окно (в том числе если оно было скрыто в трей).
        /// </summary>
        private static void ActivateMainWindow()
        {
            try
            {
                if (Current?.MainWindow is MainWindow mw)
                {
                    mw.RestoreFromTrayPublic();
                    return;
                }

                var win = Current?.MainWindow;
                if (win is null)
                    return;

                if (!win.IsVisible)
                    win.Show();
                if (win.WindowState == WindowState.Minimized)
                    win.WindowState = WindowState.Normal;
                win.Activate();
                win.Topmost = true;
                win.Topmost = false;
                win.Focus();
            }
            catch
            {
                // ignore
            }
        }

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    }
}
#endif

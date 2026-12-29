#if LINUX
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows.Input;
using Avalonia.Threading;
using Workspace1C.Collections;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;
using Workspace1C.Themes;

namespace Workspace1C.ViewModels;

/// <summary>
/// Главная ViewModel для Avalonia (Linux). Упрощённая, но функциональная версия
/// WPF-<c>MainViewModel</c>: загрузка и сохранение списка баз, группы, поиск и теги,
/// избранное, запуск 1С, переключение темы, синхронизация с ibases.v8i.
/// Коллекции на <see cref="ObservableCollection{T}"/> (без ICollectionView) с ручной
/// фильтрацией/сортировкой.
/// Разбит на partial-файлы по ответственности, зеркально WPF-версии:
/// <see cref="MainViewModel.Avalonia.Commands"/> (.Commands.cs), .Display.cs,
/// .Launch.cs, .SwitchUser.cs, .Sync.cs, .Theme.cs, .Tools.cs.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly IInfobaseRepository _repository;
    private readonly IAppLogger _logger;
    private readonly IDialogService _dialog;
    private readonly IOneCLauncher _launcher;
    private readonly IIbasesSyncService _sync;
    private readonly IDeletedGroupPathsStore _deletedGroupPaths;
    private readonly IPlatformVersionService _platformService;

    /// <summary>
    /// Кэш отфильтрованных списков «Избранное»/«Недавние» (issue #21): пересчитывается
    /// только при изменении данных (инвалидация в <see cref="ApplyFilter"/>),
    /// при переключении вкладок без изменения данных возвращается готовый кэш.
    /// </summary>
    private readonly InfobaseListFilter _listFilter;

    /// <summary>
    /// Постоянный плоский узел для режимов фильтра (issue #21, Этап C): переиспользуется
    /// при пересборке дерева вместо создания нового <see cref="GroupNodeViewModel"/> на
    /// каждый вызов — контейнер корневого узла в дереве не пересоздаётся.
    /// </summary>
    private GroupNodeViewModel? _flatNode;

    private List<Infobase> _allInfobases = new();
    private List<Group> _groups = new();
    private bool _groupSortAscending = true;
    private string _sortField = "Name";
    private Avalonia.Threading.DispatcherTimer? _syncTimer;
    private DateTime? _nextScheduleRun;
    private bool _sortAscending = true;
    private readonly HashSet<string> _collapsedGroups = new(StringComparer.OrdinalIgnoreCase);
    private bool _deferCollapsedSave;
    private Avalonia.Threading.DispatcherTimer? _listStateAutoSaveTimer;
    private bool _listStateDirty;

    private AppSettings _settings = new();

    /// <summary>Id последней выбранной базы (issue #182): восстанавливается при запуске.</summary>
    private string _lastSelectedInfobaseId = string.Empty;

    /// <summary>Полный путь последней выбранной группы (issue #182).</summary>
    private string _lastSelectedGroupPath = string.Empty;

    /// <summary>
    /// Debounce-хранилище отложенного сохранения настроек (issue #182): выбор строки
    /// сохраняется не на каждый клик, а через небольшую задержку; при закрытии окна
    /// ожидающее сохранение принудительно сбрасывается (<see cref="FlushPendingSettingsSave"/>).
    /// </summary>
    private readonly SettingsSaveDebouncer _settingsSaveDebouncer = new();

    /// <summary>Задержка debounce сохранения выбора строки (issue #182).</summary>
    private static readonly TimeSpan SelectionSaveDebounceDelay = TimeSpan.FromMilliseconds(150);

    /// <summary>Пользовательские параметры запуска, добавленные в справочник параметров (issue #141).</summary>
    private List<string> _customLaunchParameters = new();

    /// <summary>
    /// Текущие настройки приложения (issue #374): нужны построителю меню «Утилиты»
    /// для выбора компоновки (стандартная/пользовательская) по
    /// <see cref="AppSettings.UtilitiesMenuEditingEnabled"/>.
    /// </summary>
    public AppSettings Settings => _settings;

    /// <summary>
    /// Разрешить правку структуры меню «Утилиты» (issue #374). По умолчанию выключено —
    /// меню строится по стандартной компоновке (обратная совместимость).
    /// </summary>
    public bool UtilitiesMenuEditingEnabled
    {
        get => _settings.UtilitiesMenuEditingEnabled;
        set
        {
            _settings.UtilitiesMenuEditingEnabled = value;
            // Явное сохранение настройки: флаг инициализации (issue #146) больше не даёт
            // автоматически включать правку при следующем запуске.
            _settings.UtilitiesMenuEditingEnabledInitialized = true;
        }
    }

    /// <summary>
    /// Разрешить правку структуры меню трея (issue #62). По умолчанию выключено —
    /// меню трея строится по стандартной компоновке (обратная совместимость).
    /// </summary>
    public bool TrayMenuEditingEnabled
    {
        get => _settings.TrayMenuEditingEnabled;
        set => _settings.TrayMenuEditingEnabled = value;
    }

    /// <summary>
    /// Разрешить правку структуры контекстного меню базы (issue #56). По умолчанию
    /// выключено — контекстное меню строится по стандартной компоновке (обратная
    /// совместимость).
    /// </summary>
    public bool ContextMenuEditingEnabled
    {
        get => _settings.ContextMenuEditingEnabled;
        set => _settings.ContextMenuEditingEnabled = value;
    }

    /// <summary>
    /// Общая авторизация для всех ИБ (issue #57): если у базы не задана собственная
    /// (для режима или базы), при запуске подставляются эти учётные данные.
    /// Остаётся legacy: применяется для обоих режимов при незаданной раздельной
    /// общей авторизации. Сеттер немедленно синхронизирует значение со статиком
    /// <see cref="OneCLauncher.CommonAuthorization"/>, который использует резолвер
    /// <see cref="InfobaseAuthResolver"/> при сборке аргументов запуска.
    /// </summary>
    public InfobaseAuthSettings? CommonAuthorization
    {
        get => _settings.CommonAuthorization;
        set
        {
            _settings.CommonAuthorization = value;
            OneCLauncher.CommonAuthorization = value;
            // Статики установлены явно — EnsureCommonAuthLoaded() больше не перечитывает
            // настройки (issue #57, 1.0.1.7).
            OneCLauncher.MarkCommonAuthLoaded();
        }
    }

    /// <summary>
    /// Раздельная общая авторизация для «1С:Предприятия» (issue #57): применяется для
    /// запусков в режиме Enterprise, у которых не задана собственная авторизация.
    /// При незаданной (null или IsDefault) используется прежняя общая
    /// <see cref="CommonAuthorization"/> (обратная совместимость). Сеттер немедленно
    /// синхронизирует значение со статиком
    /// <see cref="OneCLauncher.CommonEnterpriseAuthorization"/>.
    /// </summary>
    public InfobaseAuthSettings? CommonEnterpriseAuth
    {
        get => _settings.CommonEnterpriseAuth;
        set
        {
            _settings.CommonEnterpriseAuth = value;
            OneCLauncher.CommonEnterpriseAuthorization = value;
            OneCLauncher.MarkCommonAuthLoaded();
        }
    }

    /// <summary>
    /// Раздельная общая авторизация для «Конфигуратора» (issue #57): применяется для
    /// запусков в режиме Configurator, у которых не задана собственная авторизация.
    /// При незаданной (null или IsDefault) используется прежняя общая
    /// <see cref="CommonAuthorization"/> (обратная совместимость). Сеттер немедленно
    /// синхронизирует значение со статиком
    /// <see cref="OneCLauncher.CommonConfiguratorAuthorization"/>.
    /// </summary>
    public InfobaseAuthSettings? CommonConfiguratorAuth
    {
        get => _settings.CommonConfiguratorAuth;
        set
        {
            _settings.CommonConfiguratorAuth = value;
            OneCLauncher.CommonConfiguratorAuthorization = value;
            OneCLauncher.MarkCommonAuthLoaded();
        }
    }

    /// <summary>Глобальное действие по двойному щелчку на базе (функция №28 StartManager).</summary>
    private string _defaultDoubleClickAction = DoubleClickAction.GlobalDefault;

    // ---- Поиск / теги ----
    private string _searchText = string.Empty;
    private bool _showTagFilterPanel = true;

    // ---- Вид списка ----
    private string _listMode = "All"; // All / Favorites / Recent
    private string _baseListViewMode = BaseListViewModes.Default;
    private bool _groupByGroup = true;
    private bool _showEmptyGroups;
    /// <summary>Признак «идёт чистое переключение вкладки списка» (issue #21): true на время
    /// <see cref="SetListMode"/>. Окно не восстанавливает выделение/фокус — цель из прежнего
    /// режима в новом, как правило, недостижима, а обязанное за ней восстановление вызывало
    /// принудительные UpdateLayout и повторные проходы Reveal (рост задержки переключения).</summary>
    private bool _listModeSwitchInProgress;

    // ---- Правая панель ----
    private Infobase? _selectedInfobase;
    private GroupNodeViewModel? _selectedGroupNode;
    private bool _showRightPanelDetails = true;

    // ---- Строка состояния ----
    private string _statusBarInfo = LocalizationManager.T("Main.Ready");
    private string _syncMessage = string.Empty;
    private System.Threading.CancellationTokenSource? _statusMessageCts;

    // ---- Тема ----
    private string _themeName = ThemeManager.LightThemeName;

    // ---- Компактный режим интерфейса ----
    private bool _compactMode;

    private string _sessionClient = "Авто";
    private string _sessionArch = "Авто";
    /// <summary>
    /// Скрепка «Текущей сессии» (issue #156, S2): значения не сбрасываются после
    /// запуска. Только runtime-состояние — в <see cref="Models.AppSettings"/> не
    /// сохраняется (S3), после перезапуска всегда <c>false</c>.
    /// </summary>
    private bool _sessionPinned;

    private bool _isExporting;
    private string _exportIndicatorTooltip = string.Empty;

    private readonly LaunchViewModel _launchVm;

    private bool _isLoading;
    private string _loadingMessage = string.Empty;

    /// <summary>
    /// Приложение заблокировано паролем (функция №19 StartManager, issue #294).
    /// Пока оно активно, главное окно закрыто оверлеем блокировки, ввод перехватывается,
    /// а окно разблокировки можно закрыть — блокировка при этом не снимается.
    /// Состояние сохраняется в настройках (AppLockActive): блокировка переживает
    /// перезапуск приложения и снимается только верным паролем.
    /// </summary>
    public bool IsAppLocked
    {
        get => _isAppLocked;
        private set => SetProperty(ref _isAppLocked, value);
    }
    private bool _isAppLocked;

    /// <summary>
    /// Настраиваемый шаблон имени COM-коннектора 1С (issue #175).
    /// Пустая строка — стандартные ProgID V85/V83/V82/V81.COMConnector; иначе шаблон
    /// разворачивается по версии платформы каждой базы (плейсхолдеры %V12%/%V3%/%V4%)
    /// и пробуется первым в переборе. Применяется сразу: новое значение передаётся коннектору
    /// (issue #175). На Linux COM отсутствует, но значение сохраняется в общий файл настроек,
    /// чтобы не теряться при переходе между платформами.
    /// </summary>
    public string ComConnectorNameTemplate
    {
        get => _settings.ComConnectorNameTemplate ?? "";
        set
        {
            var normalized = value?.Trim() ?? string.Empty;
            if (string.Equals(_settings.ComConnectorNameTemplate, normalized, StringComparison.Ordinal))
                return;
            _settings.ComConnectorNameTemplate = normalized;
            // Симметрично Windows-сборке (issue #175). На Linux вызов — no-op: COM
            // отсутствует, кэшировать нечего, но ветки держим одинаковыми.
            OneCComConnector.ApplyTemplate(normalized);
            SaveSettingsSilently();
        }
    }

    /// <summary>
    /// Таймаут определения свойств конфигурации через COM-коннектор (issue #174), мс.
    /// На Linux COM отсутствует, но значение сохраняется в общий файл настроек,
    /// чтобы не теряться при переходе между платформами. Минимум 1000 мс.
    /// </summary>
    public int ComDetectTimeoutMs
    {
        get => Math.Max(1000, _settings.ComDetectTimeoutMs);
        set
        {
            var v = Math.Max(1000, value);
            if (_settings.ComDetectTimeoutMs == v)
                return;
            _settings.ComDetectTimeoutMs = v;
            SaveSettingsSilently();
        }
    }

    /// <summary>
    /// Быстрая TCP-проверка порта кластера перед проверкой доступности клиент-серверных
    /// баз (функция 12, этап 0.3.9.233). По умолчанию выключена; при включении закрытый
    /// порт даёт мгновенное «недоступно» без ожидания длинного таймаута, открытый —
    /// продолжает COM-проверку (ложных результатов нет).
    /// </summary>
    public bool AvailabilityTcpPrecheckEnabled
    {
        get => _settings.AvailabilityTcpPrecheckEnabled;
        set
        {
            if (_settings.AvailabilityTcpPrecheckEnabled == value)
                return;
            _settings.AvailabilityTcpPrecheckEnabled = value;
            SaveSettingsSilently();
        }
    }

    /// <summary>
    /// Диагностика резервного копирования средствами СУБД (issue #143, 1.0.1.125):
    /// включает подробный журнал <c>dbms-backup-debug.log</c> из окна
    /// «Настройки → Логирование». Эквивалент <c>CM_DEBUG_DBMS=1</c>; применяется
    /// сразу, сохраняется в общем файле настроек.
    /// </summary>
    public bool DbmsBackupDiagnosticsEnabled
    {
        get => _settings.DbmsBackupDiagnosticsEnabled;
        set
        {
            if (_settings.DbmsBackupDiagnosticsEnabled == value)
                return;
            _settings.DbmsBackupDiagnosticsEnabled = value;
            DbmsBackupTrace.ApplySettings(value);
            SaveSettingsSilently();
        }
    }

    /// <summary>
    /// Подробное логирование создания информационной базы (issue #197): включает журнал
    /// <c>create-infobase-debug.log</c> из окна «Настройки → Логирование». В журнал пишутся
    /// команда CREATEINFOBASE (пароль СУБД маскируется), код возврата, stdout/stderr и этап
    /// операции. Применяется сразу, сохраняется в общем файле настроек.
    /// </summary>
    public bool CreateInfobaseVerboseLogging
    {
        get => _settings.CreateInfobaseVerboseLogging;
        set
        {
            if (_settings.CreateInfobaseVerboseLogging == value)
                return;
            _settings.CreateInfobaseVerboseLogging = value;
            CreateInfobaseTrace.ApplySettings(value);
            SaveSettingsSilently();
        }
    }

    /// <summary>
    /// Разрешено ли несколько экземпляров: от этого зависит, вернётся ли
    /// спрятанное окно повторным запуском приложения.
    /// </summary>
    public bool AllowMultipleInstances => _settings.AllowMultipleInstances;

    /// <summary>
    /// Запоминать ли размер, положение и состояние главного окна между запусками.
    /// </summary>
    public bool RememberWindowLayout => _settings.RememberWindowLayout;

    /// <summary>Режим обновления приложения (issue #116): «обновлять при запуске»,
    /// «загружать с предложением установки», «только уведомлять» или «вручную».</summary>
    public AppUpdateMode UpdateMode => _settings.GetUpdateMode();

    /// <summary>Идентификатор выбранной учётной записи ИТС (issue #333); пусто — «Основная».</summary>
    public string ItsAccountId
    {
        get => _settings.ItsAccountId ?? "";
        set
        {
            var v = value ?? string.Empty;
            if (string.Equals(_settings.ItsAccountId, v, StringComparison.Ordinal))
                return;
            _settings.ItsAccountId = v;
            SaveSettingsSilently();
        }
    }

    /// <summary>Сохранённая ширина главного окна; ноль означает «не сохранялась».</summary>
    public double SavedWindowWidth => _settings.WindowWidth;

    /// <summary>Сохранённая высота главного окна; ноль означает «не сохранялась».</summary>
    public double SavedWindowHeight => _settings.WindowHeight;

    /// <summary>Сохранённая позиция главного окна по горизонтали.</summary>
    public double SavedWindowLeft => _settings.WindowLeft;

    /// <summary>Сохранённая позиция главного окна по вертикали.</summary>
    public double SavedWindowTop => _settings.WindowTop;

    /// <summary>Сохранённое состояние главного окна (Normal, Maximized).</summary>
    public string SavedWindowState => _settings.WindowState;

    /// <summary>
    /// Глобальная горячая клавиша «показать главное окно» (issue #82): работает из трея,
    /// свёрнутого или находящегося на заднем плане окна. По умолчанию Ctrl+Alt+W
    /// (дефолт задаёт свойство AppSettings.GlobalShowWindowHotkey для свежих установок).
    /// Issue #111: пустое сохранённое значение возвращается как есть — «клавиша снята»,
    /// дефолт не подставляется. Применяется без перезапуска — окно перерегистрирует
    /// X11-захват по PropertyChanged.
    /// </summary>
    public string GlobalShowWindowHotkey
    {
        get => _settings.GlobalShowWindowHotkey ?? string.Empty;
        set
        {
            var normalized = Services.GlobalHotkeyLogic.Normalize(value);
            if (string.IsNullOrEmpty(_settings.GlobalShowWindowHotkey) == string.IsNullOrEmpty(normalized) &&
                string.Equals(_settings.GlobalShowWindowHotkey ?? string.Empty, normalized, StringComparison.Ordinal))
                return;
            _settings.GlobalShowWindowHotkey = normalized;
            OnPropertyChanged(nameof(GlobalShowWindowHotkey));
        }
    }

    /// <summary>Сохраняет размер, положение и состояние главного окна.</summary>
    public void SaveWindowLayout(double width, double height, double left, double top, string state)
    {
        _settings.WindowWidth = width;
        _settings.WindowHeight = height;
        _settings.WindowLeft = left;
        _settings.WindowTop = top;
        _settings.WindowState = state ?? string.Empty;
        SaveSettingsSilently();
    }

    /// <summary>Показывать ли значок в области уведомлений.</summary>
    public bool ShowTrayIcon => _settings.ShowTrayIcon;

    /// <summary>Системные уведомления ОС о завершении фоновых операций (функция №4).</summary>
    public bool ShowSystemNotifications => _settings.ShowSystemNotifications;

    /// <summary>
    /// Догоняющее выполнение пропущенных заданий по расписанию при старте (функция №7):
    /// задания, чьё плановое время наступило, пока приложение было выключено, выполняются
    /// сразу при следующем запуске (один раз, только свежие пропуски — не старше 7 суток).
    /// </summary>
    public bool CatchUpMissedTasks => _settings.CatchUpMissedTasks;

    /// <summary>Применяет настройку догоняющего выполнения пропущенных заданий из окна настроек.</summary>
    public void ApplyScheduleSettings(bool catchUpMissedTasks)
    {
        if (_settings.CatchUpMissedTasks == catchUpMissedTasks)
            return;
        _settings.CatchUpMissedTasks = catchUpMissedTasks;
        SaveSettingsSilently();
        OnPropertyChanged(nameof(CatchUpMissedTasks));
    }

    /// <summary>
    /// Порог предупреждения «Свободно на диске» в Центре обслуживания (0.3.9.96),
    /// ГБ. 0 — не предупреждать.
    /// </summary>
    public int MaintenanceFreeSpaceWarningGb
    {
        get => _settings.MaintenanceFreeSpaceWarningGb;
        set
        {
            var clamped = Math.Max(0, value);
            if (_settings.MaintenanceFreeSpaceWarningGb == clamped)
                return;
            _settings.MaintenanceFreeSpaceWarningGb = clamped;
            SaveSettingsSilently();
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Общий тип СУБД по умолчанию (issue #106, v1.0.1.73): «PostgreSQL», «MsSql»
    /// или пусто — «не задан». Используется профилем резервных копий СУБД как fallback.
    /// </summary>
    public string DefaultDbmsKind
    {
        get => Services.DbmsDefaults.NormalizeSetting(_settings.DefaultDbmsKind);
        set
        {
            var normalized = Services.DbmsDefaults.NormalizeSetting(value);
            if (string.Equals(_settings.DefaultDbmsKind, normalized, StringComparison.Ordinal))
                return;
            _settings.DefaultDbmsKind = normalized;
            SaveSettingsSilently();
            OnPropertyChanged();
        }
    }

    /// <summary>Уводить ли окно в трей вместо выхода при закрытии.</summary>
    public bool CloseToTray => _settings.CloseToTray;

    /// <summary>
    /// Показывать стандартный системный заголовок окна вместо собственного
    /// безрамкового (issue #152). Изменение вступает в силу после перезапуска,
    /// так как декор окна задаётся при построении главного окна.
    /// </summary>
    public bool UseSystemTitleBar
    {
        get => _settings.UseSystemTitleBar;
        set
        {
            if (_settings.UseSystemTitleBar == value && _settings.SystemTitleBarConfigured)
                return;
            // Issue #237: фиксируем явный выбор пользователя (SystemTitleBarConfigured = true),
            // чтобы дочерние окна (ModalWindowBase) всегда применяли актуальную настройку.
            Themes.SystemTitleBarPolicy.Configure(_settings, value);
            SaveSettingsSilently();
            OnPropertyChanged();
        }
    }

    /// <summary>Уводить ли окно в трей по клавише Esc.</summary>
    public bool EscapeToTray => _settings.EscapeToTray;

    /// <summary>Настройки трея изменились: окну нужно обновить значок.</summary>
    public event Action? TraySettingsChanged;

    /// <summary>
    /// Применяет настройки поведения приложения. Обе лежали в общем с версией
    /// для Windows файле настроек, но в Linux-сборке их нечем было изменить.
    /// </summary>
    public void ApplyBehaviorSettings(
        bool allowMultipleInstances,
        bool rememberWindowLayout,
        AppUpdateMode updateMode,
        int updateCheckIntervalMinutes = -1)
    {
        _settings.AllowMultipleInstances = allowMultipleInstances;
        _settings.RememberWindowLayout = rememberWindowLayout;
        // issue #116: единый режим обновления вместо пары флагов; устаревшие флаги
        // синхронизируются внутри SetUpdateMode.
        _settings.SetUpdateMode(updateMode);
        // issue #116 п.2 (v1.0.1.49): периодичность фоновой проверки обновлений
        // (минуты); −1 — параметр не задан (старые вызовы), значение не менять.
        if (updateCheckIntervalMinutes >= 0)
            _settings.UpdateCheckIntervalMinutes =
                Models.AppSettings.NormalizeUpdateInterval(updateCheckIntervalMinutes);
        // Служба обновления живёт до перезапуска, а кнопка «Проверить обновления» стоит
        // в том же окне настроек: без этого смена режима вступала бы в силу только
        // со следующего запуска.
        AppServices.GetRequiredService<UpdateService>().ApplyUpdateMode(updateMode);
        // issue #116 п.2 (v1.0.1.49): периодичность фоновой проверки обновлений —
        // применяется сразу, не дожидаясь перезапуска.
        AppServices.GetRequiredService<UpdateService>().ApplyInterval(_settings.UpdateCheckIntervalMinutes);
        if (!SaveSettingsSafe())
            _dialog.ShowError(LocalizationManager.T("Main.SaveFailedHint"),
                LocalizationManager.T("Settings.Title"));
        OnPropertyChanged(nameof(AllowMultipleInstances));
        OnPropertyChanged(nameof(RememberWindowLayout));
        OnPropertyChanged(nameof(UpdateMode));
        OnPropertyChanged(nameof(UpdateCheckIntervalMinutes));
    }

    /// <summary>Периодичность фоновой проверки обновлений в минутах (issue #116 п.2):
    /// 0 — только при запуске и вручную; 60 — час; 360 — 6 часов; 1440 — сутки.</summary>
    public int UpdateCheckIntervalMinutes => _settings.UpdateCheckIntervalMinutes;

    /// <summary>
    /// Галочка «Уведомлять» о длительных операциях (issue #131): читается и
    /// переключается колокольчиком в подвале и в окне настроек.
    /// </summary>
    public bool LongOperationNotificationsEnabled
    {
        get => _settings.LongOperationNotifications?.Enabled == true;
        set
        {
            var settings = _settings.LongOperationNotifications ??=
                new Models.LongOperationNotificationsSettings();
            if (settings.Enabled == value)
                return;
            settings.Enabled = value;
            SaveSettingsSilently();
            OnPropertyChanged();
            OnPropertyChanged(nameof(LongOperationAlarmTooltip));
        }
    }

    /// <summary>
    /// Текст подсказки колокольчика (issue #131): тот же контракт, что и в WPF —
    /// текст вычисляется в VM по текущему состоянию настройки, а не собирается
    /// конвертером в UI (иначе не пересчитывался при смене языка).
    /// Смена языка пересчитывает все привязки через <c>OnPropertyChanged(string.Empty)</c>
    /// в <see cref="ApplyLanguage"/>.
    /// </summary>
    public string LongOperationAlarmTooltip =>
        _settings.LongOperationNotifications?.Enabled == true
            ? LocalizationManager.T("LongOperation.Alarm.TooltipOn")
            : LocalizationManager.T("LongOperation.Alarm.TooltipOff");

    /// <summary>Канал уведомлений о длительных операциях (System/Telegram, issue #131).</summary>
    public string LongOperationNotificationsChannel =>
        Models.LongOperationNotificationChannels.Normalize(_settings.LongOperationNotifications?.Channel);

    /// <summary>Отдельная группа/подгруппа Telegram для длительных операций (issue #131).</summary>
    public string LongOperationTelegramTarget =>
        _settings.LongOperationNotifications?.TelegramTarget ?? "";

    /// <summary>Значение порога «Длительность простоя» (issue #131).</summary>
    public int LongOperationThresholdValue =>
        _settings.LongOperationNotifications?.ThresholdValue > 0
            ? _settings.LongOperationNotifications!.ThresholdValue
            : 30;

    /// <summary>Единица измерения порога (Seconds/Minutes/Hours, issue #131).</summary>
    public string LongOperationThresholdUnit =>
        Models.LongOperationThresholdUnits.Normalize(_settings.LongOperationNotifications?.ThresholdUnit);

    /// <summary>
    /// Применяет группу «Уведомления о длительных операциях» из окна настроек
    /// (issue #131). Сохраняется сразу; монитор читает настройки на каждом опросе.
    /// </summary>
    public void ApplyLongOperationNotificationSettings(
        bool enabled, string? channel, string? telegramTarget, int thresholdValue, string? unit)
    {
        var settings = _settings.LongOperationNotifications ??=
            new Models.LongOperationNotificationsSettings();
        settings.Enabled = enabled;
        settings.Channel = Models.LongOperationNotificationChannels.Normalize(channel);
        settings.TelegramTarget = telegramTarget?.Trim() ?? "";
        settings.ThresholdValue = thresholdValue > 0 ? thresholdValue : 30;
        settings.ThresholdUnit = Models.LongOperationThresholdUnits.Normalize(unit);

        if (!SaveSettingsSafe())
            _dialog.ShowError(LocalizationManager.T("Main.SaveFailedHint"),
                LocalizationManager.T("Settings.Title"));

        OnPropertyChanged(nameof(LongOperationNotificationsEnabled));
        OnPropertyChanged(nameof(LongOperationAlarmTooltip));
        OnPropertyChanged(nameof(LongOperationNotificationsChannel));
        OnPropertyChanged(nameof(LongOperationTelegramTarget));
        OnPropertyChanged(nameof(LongOperationThresholdValue));
        OnPropertyChanged(nameof(LongOperationThresholdUnit));
    }

    /// <summary>Применяет настройки поведения трея и системных уведомлений из окна настроек.</summary>
    public void ApplyTraySettings(
        bool showTrayIcon, bool closeToTray, bool escapeToTray, bool showSystemNotifications)
    {
        _settings.ShowTrayIcon = showTrayIcon;
        _settings.CloseToTray = closeToTray;
        _settings.EscapeToTray = escapeToTray;
        _settings.ShowSystemNotifications = showSystemNotifications;
        if (!SaveSettingsSafe())
            _dialog.ShowError(LocalizationManager.T("Main.SaveFailedHint"),
                LocalizationManager.T("Settings.Title"));
        // Значок показывается и прячется сразу, как в версии для Windows,
        // иначе настройка действовала бы только после перезапуска.
        TraySettingsChanged?.Invoke();
    }

    /// <summary>Текущее глобальное действие по двойному щелчку на базе (функция №28 StartManager).</summary>
    public string DefaultDoubleClickAction => _defaultDoubleClickAction;

    /// <summary>
    /// Устанавливает глобальное действие по двойному щелчку на базе и сохраняет настройки.
    /// </summary>
    public void SetDefaultDoubleClickAction(string value)
    {
        var normalized = DoubleClickAction.Normalize(value);
        if (string.Equals(_defaultDoubleClickAction, normalized, StringComparison.Ordinal))
            return;
        _defaultDoubleClickAction = normalized;
        _settings.DefaultDoubleClickAction = normalized;
        SaveSettingsSilently();
    }

    /// <summary>
    /// Определяет действие по двойному щелчку для конкретной базы (функция №28 StartManager):
    /// индивидуальное значение ИБ имеет приоритет; если оно пусто — глобальная настройка.
    /// </summary>
    public string ResolveDoubleClickAction(Infobase? infobase)
    {
        var perBase = (infobase?.DoubleClickAction ?? string.Empty).Trim();
        return string.IsNullOrEmpty(perBase)
            ? _defaultDoubleClickAction
            : DoubleClickAction.Normalize(perBase);
    }

    /// <summary>Создаёт главную ViewModel и подключает сервисы.</summary>
    public MainViewModel(
        IInfobaseRepository repository,
        IAppLogger logger,
        IDialogService dialog,
        IOneCLauncher launcher,
        IIbasesSyncService sync,
        IPlatformVersionService platformService,
        IDeletedGroupPathsStore? deletedGroupPaths = null)
    {
        _repository = repository;
        _logger = logger;
        _dialog = dialog;
        _launcher = launcher;
        _sync = sync;
        _deletedGroupPaths = deletedGroupPaths ?? new DeletedGroupPathsStore();
        _platformService = platformService;

        // Кэш списков «Избранное»/«Недавние» (issue #21). Провайдеры ленивые: вызываются
        // только при первом обращении к режиму, поэтому ссылки на this безопасны.
        _listFilter = new InfobaseListFilter(
            favoritesProvider: () => ApplyCurrentSort(
                InfobaseListFilter.FilterFavorites(_allInfobases.Where(MatchesSearchTagFilter))).ToList(),
            recentProvider: () => InfobaseListFilter.FilterRecent(_allInfobases.Where(MatchesSearchTagFilter)).ToList());

        // ObservableRangeCollection: массовое обновление одним Reset без сброса
        // ItemsSource (issue #21).
        GroupNodes = new ObservableRangeCollection<GroupNodeViewModel>();
        AllGroupNodes = new ObservableCollection<GroupNodeViewModel>();
        FlatItems = new ObservableRangeCollection<object>();
        TagFilterItems = new ObservableCollection<TagFilterItem>();

        // Блок «Текущая сессия» действует на очередной запуск Предприятия.
        // Issue #156: после успешного запуска с переопределениями LaunchViewModel
        // сообщает об этом — здесь сбрасываем разовый override в «Авто» (если не закреплён).
        _launchVm = new LaunchViewModel(
            () => SelectedInfobase,
            launcher,
            logger,
            dialog,
            OnLaunched)
        {
            EnterpriseOverrides = ResolveSessionOverrides,
            EnterpriseOverridesConsumed = ResetSessionOverridesAfterLaunch
        };

        InitializeCommands();

        // При изменении реестра учётных записей (создание/переименование/удаление в окне
        // настроек) обновляем видимость кнопки «Смена пользователя» (issue #200).
        try
        {
            AppServices.GetRequiredService<IProfileService>().ProfilesChanged += (_, _) =>
                OnPropertyChanged(nameof(SwitchUserVisible));
        }
        catch { /* сервис профилей может отсутствовать в изолированном контексте */ }

        // Кэш пользовательских действий контекстного меню (функция 7): загружается при
        // старте, перечитывается после окна настроек (ReloadCustomActions).
        ReloadCustomActions();

        // Индикатор фоновых загрузок (issue #334, #360, #359): подписка на общий
        // менеджер загрузок, как в конструкторе MainViewModel.WPF.
        InitializeBackgroundDownloadsIndicator();

        // Issue #181: асинхронная ошибка пакетной операции (1С сообщила о монопольном
        // доступе/занятом файле уже после старта) показывается понятным предупреждением,
        // а не сырым текстом лога. Подписка живёт вместе с главной ViewModel.
        OneCLauncher.DesignerBatchCompleted += OnDesignerBatchCompletedLockAware;
    }

    // ======================= Коллекции =======================

    /// <summary>Корневые узлы дерева групп для отображения.</summary>
    public ObservableRangeCollection<GroupNodeViewModel> GroupNodes { get; }

    /// <summary>Полный список корневых узлов (до фильтрации по виду/поиску).</summary>
    public ObservableCollection<GroupNodeViewModel> AllGroupNodes { get; }

    /// <summary>Плоский список элементов (для режима «Избранное»/«Недавние»/поиска).</summary>
    public ObservableRangeCollection<object> FlatItems { get; }

    /// <summary>Чипы тегов на панели быстрого отбора.</summary>
    public ObservableCollection<TagFilterItem> TagFilterItems { get; }

    public Infobase? SelectedInfobase
    {
        get => _selectedInfobase;
        set
        {
            if (SetPropertyWithRelated(ref _selectedInfobase, value, nameof(SelectedInfobase), nameof(RightPanelTitle), nameof(RightPanelSubtitle),
                    nameof(IsInfobaseSelected), nameof(ShowConnectionInfo), nameof(ShowRightPanelHint),
                    nameof(RightPanelIconKey), nameof(HasRightPanelIcon), nameof(ShowOpenFolderLink),
                    // Issue #180: подсказка кнопки «Конфигуратор» зависит от вида базы.
                    nameof(ConfiguratorLaunchToolTip)))
            {
                if (value is not null)
                {
                    // issue #182: запоминаем последнюю активную строку для восстановления
                    // при следующем запуске (в Avalonia сохранение отсутствовало вовсе).
                    _lastSelectedInfobaseId = value.Id ?? string.Empty;
                    _lastSelectedGroupPath = string.Empty;
                    ScheduleSaveSelection();
                    SelectedGroupNode = null;
                }
                // Состав блока «Информация о подключении» зависит от вида базы
                // (issue #138, 1.0.1.84).
                RebuildConnectionInfoFields();
                RaiseCommandCanExecuteChanged();
                UpdateStatus();
            }
        }
    }

    /// <summary>
    /// Строки блока «Информация о подключении» (issue #138, 1.0.1.84): заголовки и
    /// состав зависят от вида информационной базы (файловая, веб-сервер, серверная).
    /// </summary>
    public ObservableCollection<ConnectionInfoFieldInfo> ConnectionInfoFields { get; } = new();

    /// <summary>
    /// Показывать кнопку «Открыть каталог» рядом с заголовком блока подключения
    /// (issue #138, 1.0.1.84) — только для файловой базы с непустым путём.
    /// </summary>
    public bool ShowOpenFolderLink =>
        SelectedInfobase is { } ib && ConnectionInfoPresenter.CanOpenFolder(ib);

    /// <summary>
    /// Пересобирает строки блока «Информация о подключении» (issue #138, 1.0.1.84)
    /// и уведомляет об изменении видимости кнопки «Открыть каталог».
    /// </summary>
    private void RebuildConnectionInfoFields()
    {
        ConnectionInfoFields.Clear();
        foreach (var field in ConnectionInfoPresenter.Build(SelectedInfobase))
            ConnectionInfoFields.Add(field);
        OnPropertyChanged(nameof(ShowOpenFolderLink));
    }

    public GroupNodeViewModel? SelectedGroupNode
    {
        get => _selectedGroupNode;
        set
        {
            if (SetPropertyWithRelated(ref _selectedGroupNode, value, nameof(SelectedGroupNode), nameof(RightPanelTitle), nameof(RightPanelSubtitle),
                    nameof(IsInfobaseSelected), nameof(ShowConnectionInfo), nameof(ShowRightPanelHint),
                    nameof(RightPanelIconKey), nameof(HasRightPanelIcon)))
            {
                if (value?.Group is not null)
                {
                    // issue #182: запоминаем группу (по полному пути) как последнюю активную строку.
                    _lastSelectedGroupPath = value.FullPath;
                    _lastSelectedInfobaseId = string.Empty;
                    ScheduleSaveSelection();
                }

                if (value is not null)
                    SelectedInfobase = null;
                UpdateStatus();
                // Удаление доступно и при выбранной группе, а без этого
                // события кнопка и клавиша остались бы неактивными.
                RaiseCommandCanExecuteChanged();
            }
        }
    }

    /// <summary>Id последней выбранной базы (issue #182) — для восстановления строки при запуске.</summary>
    public string LastSelectedInfobaseId => _lastSelectedInfobaseId;

    /// <summary>Полный путь последней выбранной группы (issue #182).</summary>
    public string LastSelectedGroupPath => _lastSelectedGroupPath;

    /// <summary>
    /// Планирует отложенное сохранение выбора строки (issue #182): значения сразу
    /// попадают в кэш <see cref="_settings"/>, запись файла — через debounce.
    /// </summary>
    private void ScheduleSaveSelection()
    {
        _settings.LastSelectedInfobaseId = _lastSelectedInfobaseId;
        _settings.LastSelectedGroupPath = _lastSelectedGroupPath;
        // issue #187: секция выделения (Pinned/Home) сохраняется вместе со строкой.
        _settings.LastSelectionScope = LastSelectionScope;

        var cts = _settingsSaveDebouncer.Schedule();
        _ = RunDelayedSaveSettingsAsync(cts);
    }

    /// <summary>
    /// Отложенная запись настроек (issue #182): отменяется новым выбором строки,
    /// выполняется на UI-потоке Avalonia (репозиторий не потокобезопасен).
    /// </summary>
    private async Task RunDelayedSaveSettingsAsync(System.Threading.CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(SelectionSaveDebounceDelay, cts.Token).ConfigureAwait(false);
            Avalonia.Threading.Dispatcher.UIThread.Post(SaveSettingsSilently);
        }
        catch (OperationCanceledException)
        {
            // Отменено новым вызовом — штатный debounce.
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка отложенного сохранения выбранной строки", ex);
        }
        finally
        {
            // issue #96/#182: CTS не освобождается; Complete лишь убирает ссылку,
            // если не запланирован более новый вызов.
            _settingsSaveDebouncer.Complete(cts);
        }
    }

    /// <summary>
    /// Принудительно сбрасывает отложенное сохранение и пишет настройки на диск
    /// (issue #182): вызывается при закрытии окна, чтобы последняя активная строка
    /// гарантированно попала в settings.json.
    /// </summary>
    public void FlushPendingSettingsSave()
    {
        _settingsSaveDebouncer.CancelPending();
        _settings.LastSelectedInfobaseId = _lastSelectedInfobaseId;
        _settings.LastSelectedGroupPath = _lastSelectedGroupPath;
        // issue #187: секция выделения гарантированно попадает в settings.json.
        _settings.LastSelectionScope = LastSelectionScope;
        SaveSettingsSilently();
    }

    /// <summary>
    /// Изменение секции выделения (issue #187): обновляем кэш настроек и сохраняем его
    /// отложенно тем же механизмом, что и саму последнюю строку.
    /// </summary>
    partial void OnSelectionScopeChanged()
    {
        _settings.LastSelectionScope = LastSelectionScope;
        ScheduleSaveSelection();
    }

    /// <summary>
    /// Принудительно раскрывает цепочку групп до указанного полного пути и убирает
    /// их из набора свёрнутых (issue #182). Нужно перед восстановлением последней
    /// активной строки: у свёрнутой группы дочерние строки не материализуются.
    /// </summary>
    /// <param name="fullPath">Полный путь группы-цели (для базы — путь её группы).</param>
    public void ExpandGroupPathForRestore(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            return;

        // Служебный узел «Закреплённые» не имеет физического пути группы, поэтому
        // дополнительно ищем его по NodeKey (issue #187).
        var node = FindGroupNodeByPathForRestore(fullPath)
            ?? FindNode(n => n.Group is null && n.IsVisible
                && string.Equals(n.NodeKey, fullPath, StringComparison.OrdinalIgnoreCase));
        if (node is null)
            return;

        var chain = new List<GroupNodeViewModel>();
        for (var n = node; n is not null; n = n.Parent)
            chain.Add(n);
        chain.Reverse();
        foreach (var n in chain)
        {
            n.SetExpandedSilent(true);
            n.NotifyIsExpanded();
            // Ключ свёрнутой группы убираем: RebuildTree создаёт узлы заново по
            // _collapsedGroups, иначе группа-предок осталась бы свёрнутой (issue #182).
            if (!string.IsNullOrEmpty(n.NodeKey))
                _collapsedGroups.Remove(n.NodeKey);
        }
    }

    /// <summary>
    /// Строит план раскрытия групп для цели восстановления по текущему дереву и режиму
    /// списка (issue #187). Если цель видна в «Закреплённых», физическая папка базы
    /// не раскрывается — окно раскрывает только <see cref="SelectionExpansionPlan.PathsToExpand"/>.
    /// </summary>
    /// <param name="target">Цель восстановления (база или группа).</param>
    public SelectionExpansionPlan PlanLastSelectionExpansion(LastSelectionTarget target)
    {
        var infobase = target.Kind == LastSelectionTargetKind.Infobase
            ? Infobases.FirstOrDefault(i => string.Equals(i.Id, target.Value, StringComparison.Ordinal))
            : null;
        var mode = ResolveSelectionListMode();
        // issue #187: порядок вхождений и раскрытие зависят от сохранённой секции —
        // для Home первой идёт строка физической группы, для Pinned/Auto — «Закреплённые».
        var occurrences = SelectionOccurrenceBuilder.Build(GroupNodes, target, mode, infobase, target.Scope);
        // Свёрнутый узел «Закреплённые» раскрывается только для закреплённого вхождения:
        // без этого его строки не материализуются (issue #187). Физическая группа при
        // этом по-прежнему не раскрывается.
        var pinnedSectionPath = SelectionOccurrenceBuilder.ResolvePinnedSectionPath(GroupNodes);
        return SelectionRestoreExpansionPlanner.Plan(
            target, occurrences, mode, pinnedSectionPath, target.Scope);
    }

    /// <summary>
    /// Текущий режим списка в терминах политики раскрытия (issue #187): плоские режимы
    /// («Избранное»/«Недавние»/«Запущенные», поиск, теги, отключённая группировка)
    /// не имеют дерева групп, поэтому раскрывать в них нечего.
    /// </summary>
    private SelectionListMode ResolveSelectionListMode()
    {
        if (!_groupByGroup)
            return SelectionListMode.AllBases;
        if (!string.IsNullOrWhiteSpace(SearchText))
            return SelectionListMode.Search;
        if (HasActiveTagFilter)
            return SelectionListMode.Tags;

        return _listMode switch
        {
            ListViewModes.Favorites => SelectionListMode.Favorites,
            ListViewModes.Recent => SelectionListMode.Recent,
            ListViewModes.Running => SelectionListMode.Running,
            _ => SelectionListMode.Grouped
        };
    }

    /// <summary>
    /// Ищет узел группы по полному пути для восстановления последней активной строки
    /// (issue #182). Возвращает null, если путь пуст или группа отсутствует в дереве.
    /// </summary>
    /// <param name="fullPath">Полный путь группы.</param>
    public GroupNodeViewModel? FindGroupNodeByPathForRestore(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
            return null;
        return FindNode(n => string.Equals(n.FullPath, fullPath, StringComparison.OrdinalIgnoreCase));
    }

    // ---- Текущая сессия ----
    public string SessionClient
    {
        get => _sessionClient;
        set
        {
            if (!SetPropertyWithRelated(ref _sessionClient, value, nameof(SessionClient),
                    nameof(IsSessionClientAuto), nameof(IsSessionClientOrdinary), nameof(IsSessionClientThick),
                    nameof(IsSessionClientThin)))
                return;

            // Issue #156 (S4): значения «Текущей сессии» — runtime-only, в настройки
            // не пишутся: разовый override не должен переживать перезапуск.
        }
    }
    public bool IsSessionClientAuto { get => SessionClient == "Авто"; set { if (value) SessionClient = "Авто"; } }
    public bool IsSessionClientOrdinary { get => SessionClient == "Обычный"; set { if (value) SessionClient = "Обычный"; } }
    public bool IsSessionClientThick { get => SessionClient == "Толстый"; set { if (value) SessionClient = "Толстый"; } }
    public bool IsSessionClientThin { get => SessionClient == "Тонкий"; set { if (value) SessionClient = "Тонкий"; } }

    public string SessionArch
    {
        get => _sessionArch;
        set
        {
            if (!SetPropertyWithRelated(ref _sessionArch, value, nameof(SessionArch), nameof(IsSessionArchAuto), nameof(IsSessionArch32), nameof(IsSessionArch64)))
                return;

            // «Текущая сессия» учитывается лаунчером первым шагом приоритета (issue #146).
            OneCLauncher.SessionArchitecture = SessionArchitectureMode();
            // Issue #156 (S4): в настройки не пишем — значение runtime-only.
        }
    }

    /// <summary>Режим клиента текущей сессии в терминах модели.</summary>
    private SessionClientMode SessionClientMode() => _sessionClient switch
    {
        "Обычный" => Models.SessionClientMode.Ordinary,
        "Толстый" => Models.SessionClientMode.Thick,
        "Тонкий" => Models.SessionClientMode.Thin,
        _ => Models.SessionClientMode.Auto
    };

    /// <summary>Разрядность текущей сессии в терминах модели.</summary>
    private SessionArchitectureMode SessionArchitectureMode() => _sessionArch switch
    {
        "32" => Models.SessionArchitectureMode.X86,
        "64" => Models.SessionArchitectureMode.X64,
        _ => Models.SessionArchitectureMode.Auto
    };

    /// <summary>
    /// Переопределения очередного запуска Предприятия по блоку «Текущая сессия».
    /// Возвращает null, когда оба переключателя в «Авто»: тогда запуск идёт
    /// по настройкам самой базы, как в WPF-версии.
    /// </summary>
    private LaunchOverrides? ResolveSessionOverrides(Infobase infobase)
    {
        var client = SessionClientMode();
        var arch = SessionArchitectureMode();
        if (client == Models.SessionClientMode.Auto && arch == Models.SessionArchitectureMode.Auto)
            return null;

        OneCClientType? clientType = client switch
        {
            Models.SessionClientMode.Thin => OneCClientType.Thin,
            Models.SessionClientMode.Thick => OneCClientType.Thick,
            // «Обычный режим» и «Толстый (обычные формы)» объединены (issue #144).
            Models.SessionClientMode.Ordinary => OneCClientType.Thick,
            _ => ClientFromInfobase(infobase)
        };

        // Разрядность полностью определяет лаунчер по приоритету (issue #146):
        // 1) «Текущая сессия» (передана через OneCLauncher.SessionArchitecture),
        // 2) суффикс версии, 3) глобальная настройка, 4) настройка базы / priority.
        var architecture = OneCLauncher.ResolveArchitecture(infobase.Architecture, infobase.PlatformVersion);

        OneCRunMode? runMode = client switch
        {
            Models.SessionClientMode.Thick => OneCRunMode.Managed,
            // «Обычный режим» соответствует бывшему «Толстый (обычные формы)» (issue #144).
            Models.SessionClientMode.Ordinary => OneCRunMode.Ordinary,
            Models.SessionClientMode.Auto => OneCLauncher.GetRunModeFromLaunchMode(infobase.LaunchMode),
            _ => null
        };

        return new LaunchOverrides(clientType, runMode, architecture);
    }

    /// <summary>Тип клиента из настройки базы, как в WPF-версии.</summary>
    private static OneCClientType? ClientFromInfobase(Infobase infobase)
    {
        if (string.Equals(infobase.LaunchMode, "Автоматический", StringComparison.OrdinalIgnoreCase))
            return null;
        if (string.Equals(infobase.LaunchMode, "Толстый клиент (обычные формы)", StringComparison.OrdinalIgnoreCase))
            return OneCClientType.Thick;
        if (string.Equals(infobase.LaunchMode, "Толстый клиент", StringComparison.OrdinalIgnoreCase))
            return OneCClientType.Thick;
        if (string.Equals(infobase.LaunchMode, "Тонкий клиент", StringComparison.OrdinalIgnoreCase))
            return OneCClientType.Thin;
        return null;
    }
    public bool IsSessionArchAuto { get => SessionArch == "Авто"; set { if (value) SessionArch = "Авто"; } }
    public bool IsSessionArch32 { get => SessionArch == "32"; set { if (value) SessionArch = "32"; } }
    public bool IsSessionArch64 { get => SessionArch == "64"; set { if (value) SessionArch = "64"; } }

    /// <summary>
    /// Скрепка «Текущей сессии» (issue #156, S2): выбранные значения не сбрасываются
    /// после успешного запуска «Предприятия». Только runtime-состояние — в настройки
    /// не пишется, после перезапуска всегда <c>false</c> (S3).
    /// Кнопка-скрепка в заголовке карточки привязана к этому свойству (A2).
    /// </summary>
    public bool IsSessionPinned
    {
        get => _sessionPinned;
        set
        {
            if (SetProperty(ref _sessionPinned, value))
                OnPropertyChanged(nameof(SessionPinTooltip));
        }
    }

    /// <summary>
    /// Локализованная подсказка скрепки «Текущей сессии» (issue #156, A2):
    /// меняется вместе с состоянием — закрепить или открепить значения.
    /// </summary>
    public string SessionPinTooltip =>
        LocalizationManager.T(IsSessionPinned ? "Main.SessionPinOff" : "Main.SessionPinOn");

    /// <summary>
    /// Возвращает переключатели «Текущей сессии» в «Авто» после успешного запуска
    /// «Предприятия» (issue #156, S1). Вызывается из
    /// <see cref="LaunchViewModel.EnterpriseOverridesConsumed"/> только для запусков,
    /// к которым применялись переопределения, поэтому «Конфигуратор» и явные
    /// Thin32/Thick32/Thin64/Thick64 сюда не попадают (S6). Индивидуальные настройки
    /// баз (<see cref="Infobase.LaunchMode"/>) не меняются никогда (S5).
    /// </summary>
    private void ResetSessionOverridesAfterLaunch()
    {
        if (!SessionLaunchPolicy.ShouldResetAfterLaunch(
                _sessionPinned, SessionClientMode(), SessionArchitectureMode(),
                OneCLaunchMode.Enterprise, launchSucceeded: true))
        {
            return;
        }

        SessionClient = "Авто";
        SessionArch = "Авто";
        // Страховка (issue #156, R3): сеттеры не срабатывают при равенстве значений,
        // а в статике лаунчера могло остаться прежнее переопределение.
        OneCLauncher.SessionArchitecture = Models.SessionArchitectureMode.Auto;
        NotifySessionValues();
    }

    // ======================= Загрузка данных =======================

    /// <summary>Загружает настройки, список баз и групп, строит дерево.</summary>
    public void Initialize()
    {
        try
        {
            _settings = _repository.LoadSettings();
            // issue #182: последняя активная строка (база или группа) — для восстановления
            // выделения и прокрутки после запуска (в Avalonia не сохранялась вовсе).
            _lastSelectedInfobaseId = _settings.LastSelectedInfobaseId ?? string.Empty;
            _lastSelectedGroupPath = _settings.LastSelectedGroupPath ?? string.Empty;
            // issue #187: секция выделения (Pinned/Home); пусто — автоопределение
            // для старых settings.json.
            LoadSelectionScope(_settings.LastSelectionScope);
            // issue #145: доли цвета строки-папки применяются к ThemeManager до
            // построения дерева, чтобы строки сразу получили правильные кисти.
            Themes.ThemeManager.ConfigureGroupRowTint(
                AppSettings.NormalizeGroupColorTintPercent(_settings.GroupColorTintPercent),
                AppSettings.NormalizeGroupColorTintPercent(_settings.GroupColorHoverTintPercent));
            _customLaunchParameters = new List<string>(_settings.CustomLaunchParameters ?? new List<string>());
            _allInfobases = _repository.Load();
            _groups = _repository.LoadGroups();

            // Режим функциональности и параметры 1CLaunch.cfg (Этап 10 StartManager).
            LoadFunctionalSettings();

            _collapsedGroups.Clear();
            foreach (var key in _settings.CollapsedGroups)
                _collapsedGroups.Add(key);

            _groupByGroup = _settings.GroupByGroup;
            _showEmptyGroups = _settings.ShowEmptyGroups;
            _showTagFilterPanel = _settings.ShowTagFilterPanel;
            _showBaseIcons = _settings.ShowBaseIcons;
            OnPropertyChanged(nameof(ShowBaseIcons));
            _stickyGroupHeaders = _settings.StickyGroupHeaders;
            OnPropertyChanged(nameof(StickyGroupHeaders));
            _showFavoriteSlotColumn = _settings.ShowFavoriteSlotColumn;
            OnPropertyChanged(nameof(ShowFavoriteSlotColumn));
            _favoriteSlotColumnWidth = _settings.FavoriteSlotColumnWidth > 0 ? _settings.FavoriteSlotColumnWidth : 42;
            OnPropertyChanged(nameof(FavoriteSlotColumnWidth));
            _configurationIconRules = _settings.ConfigurationIconRules?
                .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Pattern))
                .Select(r => new ConfigurationIconRule { Pattern = r.Pattern.Trim(), Icon = r.Icon?.Trim() ?? string.Empty, Color = r.Color?.Trim() ?? string.Empty })
                .ToList() ?? new List<ConfigurationIconRule>();
            CardIconResolver.SetCustomRules(_configurationIconRules);
            OnPropertyChanged(nameof(ConfigurationIconRules));
            _baseListViewMode = BaseListViewModes.Normalize(_settings.BaseListViewMode);
            OnPropertyChanged(nameof(BaseListViewMode));
            OnPropertyChanged(nameof(IsCardsView));
            OnPropertyChanged(nameof(IsTableView));
            // Компактный режим правой панели восстанавливается из настроек (issue #149).
            _showRightPanelDetails = _settings.ShowRightPanelDetails;
            // Уведомляем производные признаки, чтобы уже построенное главное окно
            // (панель могла быть собрана с дефолтным значением до загрузки настроек)
            // сразу применило компактный режим и скрыло лишние блоки информации.
            OnPropertyChanged(nameof(ShowRightPanelDetails));
            OnPropertyChanged(nameof(ShowRightPanelHint));
            OnPropertyChanged(nameof(ShowConnectionInfo));
            OnPropertyChanged(nameof(OpenByLinkCaption));
            OnPropertyChanged(nameof(RightPanelToggleTooltip));
            _themeName = _settings.Theme;
            _compactMode = _settings.CompactMode;
            _afterLaunchAction = _settings.AfterLaunchAction ?? "None";
            // Глобальное действие по двойному щелчку на базе (функция №28 StartManager).
            _defaultDoubleClickAction = DoubleClickAction.Normalize(_settings.DefaultDoubleClickAction);
            _sortField = string.IsNullOrWhiteSpace(_settings.SortField) ? "Name" : _settings.SortField;
            _sortAscending = _settings.SortAscending;
            // Вид списка хранится единым полем ListMode (issue #52); старые файлы
            // мигрируются в NormalizeForLoad из флагов ShowFavoritesOnly/ShowRunningOnly.
            _listMode = ListViewModes.Normalize(_settings.ListMode);
            // Issue #156 (S4): «Текущая сессия» — runtime-only. Сохранённые ранее
            // SessionClientMode/SessionArchitecture (устаревшие поля AppSettings)
            // игнорируются: после старта всегда «Авто»/«Авто», скрепка отжата.
            _sessionClient = "Авто";
            _sessionArch = "Авто";
            _sessionPinned = false;
            // «Текущая сессия» учитывается лаунчером первым шагом приоритета
            // выбора разрядности (issue #146), даже для запусков напрямую.
            // Явная установка Auto — страховка от значения, оставшегося в статике (R3).
            OneCLauncher.SessionArchitecture = Models.SessionArchitectureMode.Auto;
            // Общая авторизация для всех ИБ (issue #57): fallback при незаданной
            // авторизации базы. Передаётся резолверу через статики лаунчера.
            // Раздельные по режимам (Enterprise/Configurator) при незаданности
            // дают fallback на legacy (CommonAuthorization) — см. InfobaseAuthResolver.
            OneCLauncher.CommonAuthorization = _settings.CommonAuthorization;
            OneCLauncher.CommonEnterpriseAuthorization = _settings.CommonEnterpriseAuth;
            OneCLauncher.CommonConfiguratorAuthorization = _settings.CommonConfiguratorAuth;
            // Настройки загружены, статики заполнены (issue #57, 1.0.1.7) — ленивое
            // EnsureCommonAuthLoaded() для CLI/проводника больше не нужно.
            OneCLauncher.MarkCommonAuthLoaded();
            ApplyDefaultArchitecture();
            ApplyAdditionalSearchPaths();
            ApplyTemplateCatalogPaths();
            // Дополнительные корни кеша 1С (issue #109): применяются к статическому
            // OneCCacheCleaner при загрузке настроек.
            Services.OneCCacheCleaner.SetAdditionalRoots(_settings.AdditionalCacheRoots);

            OnPropertyChanged(nameof(GroupByGroup));
            OnPropertyChanged(nameof(ShowEmptyGroups));
            OnPropertyChanged(nameof(ShowTagFilterPanel));
            // Сегменты «Все / Избранное / Недавние» привязаны к производным
            // признакам, а вид списка восстановлен полем, поэтому уведомляем.
            OnPropertyChanged(nameof(IsListModeAll));
            OnPropertyChanged(nameof(IsListModeFavorites));
            OnPropertyChanged(nameof(IsListModeRecent));
            OnPropertyChanged(nameof(IsListModeRunning));
            NotifyColumnSettings();
            NotifySessionSettings();

            RebuildTree();
            // Группа «Мои программы» (issue #91): «1С:Стартер» переносится в группу при
            // первом запуске (пустой список), отдельной кнопки стартера на панели нет;
            // затем список загружается после настроек, чтобы панель запуска сразу
            // показала сохранённые программы.
            EnsureCustomProgramsStarterMigration();
            ReloadCustomPrograms();
            UpdateStatus(string.Format(LocalizationManager.T("Main.LoadedBases"), _allInfobases.Count));

            // Дата изменений файла ИБ для колонки «Дата изменений» (Этап 13) считается
            // в фоне после показа дерева: дисковые обращения не должны задерживать старт.
            RefreshFileModifiedTimesInBackground();

            // Слоты Alt+1…9 читаются из общего с версией для Windows файла
            // настроек, затем раздаются избранным без слота.
            _favoriteHotkeyIds.Clear();
            if (_settings.FavoriteHotkeyIds is { } savedSlots)
                _favoriteHotkeyIds.AddRange(savedSlots.Where(k => !string.IsNullOrWhiteSpace(k)).Take(9));
            SyncFavoriteHotkeys();

            // При запуске синхронизируемся при любом триггере, как в WPF:
            // «при старте» это сразу и только, интервал и расписание это сразу
            // и дальше по таймеру.
            if (_settings.IbasesSyncMode != IbasesSyncMode.None)
                SynchronizeSilently();
            RestartAutoSync();
            StartListStateAutoSave();

            // Миграция старой модели схем (активная + раздельные слоты) в единую схему
            // с двумя палитрами; устаревшие поля обнуляем, чтобы сохранялся новый формат.
            _settings.ActiveColorScheme = Models.ColorScheme.FromLegacy(
                _settings.ActiveColorScheme, _settings.LightColorScheme, _settings.DarkColorScheme);
            _settings.LightColorScheme = null;
            _settings.DarkColorScheme = null;

            // Полноценная тема уже применена при старте (App.OnFrameworkInitializationCompleted
            // вызывает ApplyFullTheme): синхронизируем поля настроек с актуальным выбором,
            // чтобы перезапуск восстановил ту же тему.
            if (ThemeManager.CurrentFullTheme is not null)
            {
                _themeName = ThemeManager.CurrentTheme;
                _settings.Theme = _themeName;
                _settings.FullTheme = ThemeManager.CurrentFullTheme.Id;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(_themeName))
                    _themeName = ThemeManager.LightThemeName;
                _settings.Theme = _themeName;
                _settings.FullTheme = _settings.NormalizeThemeSelection();
            }

            // Применяем схему и вариант темы: палитра выбирается по варианту.
            ThemeManager.ApplyScheme(_settings.ActiveColorScheme);
            ThemeManager.ApplyTheme(_themeName == ThemeManager.DarkThemeName);
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка загрузки данных главного окна", ex);
            _dialog.ShowError(string.Format(LocalizationManager.T("Main.ErrLoadBases"), ex.Message));
        }
    }

    /// <summary>
    /// Считает дату последнего изменения файла ИБ для колонки «Дата изменений» (Этап 13)
    /// в фоне после показа дерева: дисковые обращения не должны задерживать старт.
    /// Для каждой файловой базы определяется время записи файла базы (1Cv8.1CD) и
    /// помещается в <see cref="Infobase.FileLastWriteTimeUtc"/>, что обновляет колонку.
    /// </summary>
    private async void RefreshFileModifiedTimesInBackground()
    {
        // v100114: фоновый async void — исключение не должно ронять приложение;
        // тихо пишем в журнал (диалоги из фонового обновления колонки не нужны).
        try
        {
            await RefreshFileModifiedTimesInBackgroundCoreAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка фонового расчёта дат изменения файловых баз", ex);
        }
    }

    /// <summary>Тело фонового расчёта дат изменения (см. <see cref="RefreshFileModifiedTimesInBackground"/>).</summary>
    private async System.Threading.Tasks.Task RefreshFileModifiedTimesInBackgroundCoreAsync()
    {
        var fileBases = _allInfobases.Where(ib => ib.Connection.Type == ConnectionType.File).ToList();
        if (fileBases.Count == 0)
            return;

        var results = await System.Threading.Tasks.Task.Run(() =>
        {
            var map = new Dictionary<Infobase, DateTime?>(fileBases.Count);
            foreach (var ib in fileBases)
                map[ib] = CalculateFileLastWriteTimeUtc(ib);
            return map;
        });

        foreach (var kv in results)
            kv.Key.FileLastWriteTimeUtc = kv.Value;
    }

    /// <summary>Время последней записи файловой ИБ (UTC) или null, если определить не удалось.</summary>
    private static DateTime? CalculateFileLastWriteTimeUtc(Infobase ib)
    {
        try
        {
            var path = ib.Connection.FilePath?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(path))
                return null;
            // Маркер актуальности: для каталога берём время записи самого файла базы
            // 1Cv8.1CD (оно меняется при изменении данных базы), иначе — файла/каталога.
            string marker;
            if (System.IO.File.Exists(path))
                marker = path;
            else
            {
                var dbFile = System.IO.Path.Combine(path, "1Cv8.1CD");
                marker = System.IO.File.Exists(dbFile) ? dbFile : path;
            }
            return System.IO.File.Exists(marker)
                ? System.IO.File.GetLastWriteTimeUtc(marker)
                : System.IO.Directory.GetLastWriteTimeUtc(path);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Перестраивает дерево групп из моделей.</summary>
    public void RebuildTree()
    {
        // Узлы пересоздаются, поэтому прежний выбранный узел больше не тот,
        // что показан в дереве: правая панель иначе показывала бы старую группу.
        // Ключ запоминается, чтобы выбор вернулся на равнозначный новый узел.
        // Для настоящей группы главным остаётся её идентификатор: перенос
        // подветки меняет путь, а вместе с ним и ключ, но группа та же.
        var selectedKey = SelectedGroupNode?.NodeKey;
        var selectedGroupId = SelectedGroupNode?.Group?.Id;
        SelectedGroupNode = null;
        // Узлы пересборкой уничтожаются (issue #21, эксперимент A 1.0.0.34): отписываем
        // их от собственных коллекций Infobases/Children, чтобы ставшие мусором узлы
        // не удерживались обработчиками. Постоянный плоский узел _flatNode не детачится.
        foreach (var root in AllGroupNodes)
        {
            if (!ReferenceEquals(root, _flatNode))
                root.Detach();
        }
        AllGroupNodes.Clear();
        FlatItems.Clear();

        var roots = GroupNodeViewModel.BuildTree(_groups);
        DistributeInfobases(roots);

        foreach (var root in roots)
            AllGroupNodes.Add(root);

        // Стабильный набор корней (issue #21, Этап F): плоский узел + все корни групп.
        // Видимость узлов применяет ApplyFilterCore/ApplyStableRoots — переключение
        // вкладки не меняет состав GroupNodes (нет Reset, контейнеры корней не
        // пересоздаются).
        _flatNode ??= new GroupNodeViewModel(null);
        var stable = new List<GroupNodeViewModel>(AllGroupNodes.Count + 1) { _flatNode };
        stable.AddRange(AllGroupNodes);
        GroupNodes.ReplaceAll(stable);

        RebuildTagFilters();
        ApplyFilter();

        // Пустой идентификатор группы штатно возможен (значение по умолчанию
        // в модели), и сравнение по нему совпало бы с первой попавшейся группой.
        var hasGroupId = !string.IsNullOrEmpty(selectedGroupId);
        if (hasGroupId || selectedKey is not null)
            SelectedGroupNode = FindNode(node =>
                hasGroupId
                && string.Equals(node.Group?.Id, selectedGroupId, StringComparison.OrdinalIgnoreCase))
                ?? (selectedKey is null ? null : FindNode(node =>
                    string.Equals(node.NodeKey, selectedKey, StringComparison.OrdinalIgnoreCase)));

        // Состав списка мог смениться импортом, удалением или очисткой,
        // а его показывает меню трея.
        OnPropertyChanged(nameof(RecentInfobases));
    }

    /// <summary>Состав списка вот-вот сменится: окну нужно запомнить прокрутку.</summary>
    public event Action? TreeRebuilding;

    /// <summary>
    /// true, пока выполняется целевая навигация «переход к строке» (issue #31): «Найти в
    /// списке» (Ctrl+T) или переход к закладке (Ctrl+цифра). Окно в обработчике TreeRebuilt
    /// видит флаг и не планирует промежуточное восстановление выделения во время серии
    /// пересборок команды — единственный reveal выполнит запрос RevealFindInListRequested
    /// по окончании операции (паритет с WPF).
    /// </summary>
    public bool IsRevealNavigationInProgress { get; private set; }

    /// <summary>
    /// «Найти в списке» (issue #285) завершил переход: цель выставлена и дерево пересобрано.
    /// Окну нужно показать строку цели, а не восстанавливать прежнюю позицию прокрутки.
    /// </summary>
    public event Action? RevealFindInListRequested;

    /// <summary>Состав списка обновлён: окну нужно вернуть выделение строки и прокрутку.</summary>
    public event Action? TreeRebuilt;

    /// <summary>
    /// Модальное окно свойств базы вот-вот откроется: окну нужно запомнить позицию
    /// прокрутки, чтобы вернуть её даже если пользователь закроет окно без сохранения
    /// («Нет») и пересборки не будет (issue #252).
    /// </summary>
    public event Action? TreeModalOpening;

    /// <summary>
    /// Модальное окно свойств базы закрылось без сохранения («Нет»): пересборки дерева
    /// не было, событий <see cref="TreeRebuilding"/>/<see cref="TreeRebuilt"/> не случилось,
    /// а закрытие модального окна само подтягивает выбранную строку в видимую область.
    /// Окну нужно вернуть прежнюю позицию прокрутки явно (issue #252).
    /// </summary>
    public event Action? TreeModalClosed;

    /// <summary>Ищет узел дерева по признаку, включая служебные узлы и подгруппы.</summary>
    private GroupNodeViewModel? FindNode(Func<GroupNodeViewModel, bool> match)
    {
        GroupNodeViewModel? Search(GroupNodeViewModel node)
        {
            if (match(node))
                return node;
            foreach (var child in node.Children)
            {
                var found = Search(child);
                if (found is not null)
                    return found;
            }
            return null;
        }

        foreach (var root in GroupNodes)
        {
            var found = Search(root);
            if (found is not null)
                return found;
        }
        return null;
    }

    /// <summary>
    /// Раскладывает базы по узлам дерева: по полному пути группы, закреплённые
    /// дополнительно в отдельный узел, остальные в узел «без группы». Узлы
    /// «закреплённые» и «без группы» добавляются к корням, если непусты.
    /// </summary>
    private void DistributeInfobases(List<GroupNodeViewModel> roots)
    {
        // Служебным узлам передаём их собственные цвета по умолчанию (issue #240),
        // иначе заданное оформление не применяется к узлу на Linux/Avalonia.
        var pinnedNode = new GroupNodeViewModel(
            null,
            marker: GroupNodeViewModel.PinnedMarker,
            defaultColor: _settings.PinnedColor,
            defaultIconColor: _settings.PinnedIconColor,
            defaultIcon: _settings.PinnedIcon ?? string.Empty);
        var noGroupNode = new GroupNodeViewModel(
            null,
            marker: GroupNodeViewModel.NoGroupMarker,
            defaultColor: _settings.NoGroupColor,
            defaultIconColor: _settings.NoGroupIconColor,
            defaultIcon: _settings.NoGroupIcon ?? string.Empty);

        // Индексация по полному пути узла: база хранит путь группы строкой.
        var pathToNode = new Dictionary<string, GroupNodeViewModel>(StringComparer.OrdinalIgnoreCase);
        void Index(GroupNodeViewModel node)
        {
            if (node.Group is not null && !string.IsNullOrEmpty(node.FullPath))
            {
                pathToNode[node.FullPath] = node;
                var normalized = NormalizeGroupPath(node.FullPath);
                if (!string.IsNullOrEmpty(normalized))
                    pathToNode[normalized] = node;
            }
            foreach (var child in node.Children)
                Index(child);
        }
        foreach (var root in roots)
            Index(root);

        foreach (var node in pathToNode.Values)
            node.SetNotificationsSuppressed(true);
        pinnedNode.SetNotificationsSuppressed(true);
        noGroupNode.SetNotificationsSuppressed(true);

        // Приватные базы заблокированного профиля в дерево не раскладываются (0.3.9.85).
        foreach (var infobase in ApplyCurrentSort(_allInfobases).Where(IsVisibleForPrivateFilter))
        {
            if (infobase.IsPinned)
                pinnedNode.Infobases.Add(infobase);

            var groupPath = infobase.Group?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(groupPath)
                && (pathToNode.TryGetValue(groupPath, out var node)
                    || pathToNode.TryGetValue(NormalizeGroupPath(groupPath), out node)))
                node.Infobases.Add(infobase);
            else
                noGroupNode.Infobases.Add(infobase);
        }

        foreach (var node in pathToNode.Values)
            node.SetNotificationsSuppressed(false);
        pinnedNode.SetNotificationsSuppressed(false);
        noGroupNode.SetNotificationsSuppressed(false);

        // Порядок как в WPF-версии: закреплённые, без группы, затем группы
        // по алфавиту в выбранном направлении.
        var comparer = StringComparer.OrdinalIgnoreCase;
        roots.Sort(_groupSortAscending
            ? (a, b) => comparer.Compare(a.DisplayName, b.DisplayName)
            : (a, b) => comparer.Compare(b.DisplayName, a.DisplayName));
        foreach (var root in roots)
            root.SortChildrenRecursive(_groupSortAscending);

        if (noGroupNode.Infobases.Count > 0)
            roots.Insert(0, noGroupNode);
        if (pinnedNode.Infobases.Count > 0)
            roots.Insert(0, pinnedNode);

        foreach (var root in roots)
        {
            root.PopulateItems(_showEmptyGroups);
            ApplyExpandedState(root);
            SubscribeExpandedTracking(root);
        }
    }

    /// <summary>
    /// Временный фильтр: поиск, отбор по тегам или вид списка кроме «Все».
    /// В этом режиме дерево показывает плоский найденный список, а не группы.
    /// </summary>
    private bool IsFilterModeActive() =>
        !string.IsNullOrWhiteSpace(SearchText) || HasActiveTagFilter || _listMode != "All";

    /// <summary>
    /// Активен ли плоский режим дерева (issue #21, Этап F): фильтр/поиск/«Избранное»/
    /// «Недавние»/отключённая группировка — виден только плоский узел, группы скрыты.
    /// </summary>
    public bool IsFlatModeActive => !_groupByGroup || IsFilterModeActive();

    /// <summary>
    /// true, если база должна показываться в списках с учётом приватности (0.3.9.85):
    /// не приватная — всегда; приватная — только когда активный профиль разблокирован
    /// паролем (или у профиля нет пароля). Сбой получения сервиса (тестовый контекст)
    /// не скрывает базы — приватность там не задействована.
    /// </summary>
    private bool IsVisibleForPrivateFilter(Infobase ib)
    {
        if (!ib.IsPrivate)
            return true;
        try
        {
            return AppServices.GetRequiredService<Services.IProfileService>().CanShowPrivateBases;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>Применяет фильтр по виду списка и поиску.</summary>
    private void ApplyFilter()
    {
        // Любой вызов, кроме чистого переключения вкладки (SetListMode идёт через
        // ApplyFilterCore), означает изменение данных/фильтров — кэш «Избранное»/
        // «Недавние» сбрасываем, чтобы не показывать устаревший список (issue #21).
        _listFilter.Invalidate();
        ApplyFilterCore();
    }

    /// <summary>
    /// Применяет фильтр БЕЗ сброса кэша списков «Избранное»/«Недавние»: используется
    /// при чистом переключении вкладок, когда данные не менялись (issue #21).
    /// </summary>
    private void ApplyFilterCore()
    {
        // События подняты здесь, а не в RebuildTree: список меняет состав
        // и мимо полной пересборки, через поиск, вкладки, отбор по тегам,
        // переключатель тегов и группировки. Все эти пути идут сюда.
        TreeRebuilding?.Invoke();

        var filterActive = IsFilterModeActive();
        var flatMode = filterActive || !_groupByGroup;

        // Плоский список нужен в двух случаях: активен фильтр (поиск, теги,
        // «Избранное», «Недавние») либо пользователь отключил группировку.
        // Дерево привязано только к GroupNodes, поэтому результат кладётся
        // одним узлом туда же, иначе список остался бы пустым.
        if (flatMode)
        {
            // Для «Избранное»/«Недавние» берётся готовый кэш (не пересчитывается
            // при переключении вкладок без изменения данных, issue #21); для
            // остальных режимов — фильтрация+сортировка на лету.
            var visible = GetVisibleForCurrentMode();

            // Поштучное обновление (issue #21, Этап A): контейнеры строк, оставшихся
            // в списке, не пересоздаются; при неизменном составе событий нет вовсе.
            FlatItems.ReplaceItemWise(visible);

            // Подпись корня (issue #133): при пустом поле поиска — имя раздела
            // («Все»/«Избранное»/«Недавние»/«Запущенные»), при непустом — «Найдено».
            // Правило общее для WPF и Avalonia — TreeRootHeaderResolver.
            var header = TreeRootHeaderResolver.Resolve(
                TreeRootHeaderResolver.FromListViewMode(ListViewModes.Parse(_listMode)),
                !string.IsNullOrWhiteSpace(SearchText));

            // Постоянный плоский узел (issue #21, Этап C): переиспользуем один узел и
            // обновляем только его содержимое (маркер/имя + Items одним Reset) — контейнер
            // корневого узла в дереве не пересоздаётся при каждом переключении вкладки.
            _flatNode ??= new GroupNodeViewModel(null);
            _flatNode.ResetFlatContent(
                visible,
                displayName: LocalizationManager.T(header.NameKey),
                marker: header.UseAllBasesMarker ? GroupNodeViewModel.AllBasesMarker : null);
            _flatNode.SetExpandedSilent(true);
        }
        else
        {
            FlatItems.ReplaceItemWise(Array.Empty<object>());
        }

        // Стабильный набор корней (issue #21, Этап F): GroupNodes всегда содержит
        // плоский узел и все корни AllGroupNodes; переключение вкладки меняет только
        // видимость узлов, а не состав коллекции — контейнеры корней не пересоздаются
        // (нет Reset GroupNodes, collReset=0 в CM_TREESWITCH).
        ApplyStableRoots(flatMode);

        // Выбранный узел мог стать скрытым (плоский режим, пустая группа): иначе
        // правая панель продолжила бы показывать группу, которой в дереве нет.
        if (SelectedGroupNode is { } selected && !selected.IsVisible)
            SelectedGroupNode = null;

        TreeRebuilt?.Invoke();
    }

    /// <summary>
    /// Применяет стабильный набор корней дерева (issue #21, Этап F): GroupNodes всегда
    /// содержит плоский узел и все корни <see cref="AllGroupNodes"/>, а переключение
    /// вкладки меняет только видимость узлов (<see cref="GroupNodeViewModel.IsVisible"/>),
    /// а не состав коллекции. Так контейнеры корней не пересоздаются (нет Reset
    /// GroupNodes) — источник роста heapAfterGcMb и задержки переключения вкладок.
    /// </summary>
    /// <param name="flatMode">true — плоский режим (фильтр/поиск/«Избранное»/«Недавние»/
    /// отключённая группировка): виден только плоский узел, группы скрыты.</param>
    private void ApplyStableRoots(bool flatMode)
    {
        SyncStableRoots();

        _flatNode.IsVisible = flatMode;
        foreach (var root in AllGroupNodes)
            root.IsVisible = !flatMode && (_showEmptyGroups || root.ContainsInfobases);
    }

    /// <summary>
    /// Синхронизирует <see cref="GroupNodes"/> со стабильным набором
    /// [_flatNode, ...AllGroupNodes]. На чистом переключении вкладки состав не меняется —
    /// <see cref="ObservableRangeCollection{T}.ReplaceItemWise"/> ничего не делает (событий
    /// нет). Состав меняется только при пересборке дерева или добавлении/удалении узла
    /// «Закреплённые» — тогда поштучные события (пересечение велико, Reset не нужен).
    /// </summary>
    private void SyncStableRoots()
    {
        _flatNode ??= new GroupNodeViewModel(null);
        var desired = new List<GroupNodeViewModel>(AllGroupNodes.Count + 1) { _flatNode };
        desired.AddRange(AllGroupNodes);
        GroupNodes.ReplaceItemWise(desired);
    }

    /// <summary>
    /// Возвращает видимые базы для текущего режима списка. Для «Избранное»/«Недавние»
    /// берётся готовый кэш (issue #21); для остальных режимов — фильтрация+сортировка
    /// на лету (тот же набор, что в <see cref="MatchesFilter"/>).
    /// </summary>
    private IReadOnlyList<Infobase> GetVisibleForCurrentMode()
    {
        switch (_listMode)
        {
            case "Favorites":
                return _listFilter.GetFavorites();
            case "Recent":
                return _listFilter.GetRecent();
            default:
                var matched = IsFilterModeActive() ? _allInfobases.Where(MatchesFilter) : _allInfobases;
                return ApplyCurrentSort(matched).Where(IsVisibleForPrivateFilter).ToList();
        }
    }

    private bool MatchesFilter(Infobase ib)
    {
        // Приватная база заблокированного профиля не проходит ни один фильтр (0.3.9.85).
        if (!MatchesSearchTagFilter(ib))
            return false;
        if (_listMode == "Favorites" && !ib.IsFavorite)
            return false;
        if (_listMode == "Recent" && ib.LastLaunchDate is null)
            return false;
        // Отбор «Только запущенные» (issue #339): флаги обновляет монитор процессов 1С.
        if (_listMode == "Running" && !ib.IsRunning)
            return false;
        return true;
    }

    /// <summary>
    /// Фильтр по приватности, поиску и тегам (БЕЗ режима списка): общая основа для
    /// <see cref="MatchesFilter"/> и провайдеров кэша «Избранное»/«Недавние» (issue #21).
    /// </summary>
    partial void OnConnectionTypeFilterChanged() => ApplyFilter();

    partial void OnTeamProfileImported()
    {
        SaveGroupsSilently();
        SaveSilently();
        ApplyFilter();
        RefreshDashboardStatus();
    }

    partial void OnShowBaseIconsChanged(bool show)
    {
        _settings.ShowBaseIcons = show;
        SaveSettingsSilently();
    }

    partial void OnStickyGroupHeadersChanged(bool enabled)
    {
        _settings.StickyGroupHeaders = enabled;
        SaveSettingsSilently();
    }

    partial void OnShowFavoriteSlotColumnChanged(bool show)
    {
        _settings.ShowFavoriteSlotColumn = show;
        SaveSettingsSilently();
        ApplyFilter();
    }

    partial void OnFavoriteSlotColumnWidthChanged(double width)
    {
        _settings.FavoriteSlotColumnWidth = width;
        SaveSettingsSilently();
    }

    partial void OnConfigurationIconRulesChanged()
    {
        _settings.ConfigurationIconRules = _configurationIconRules
            .Select(r => new ConfigurationIconRule { Pattern = r.Pattern, Icon = r.Icon, Color = r.Color })
            .ToList();
        SaveSettingsSilently();
        ApplyFilter();
        OnPropertyChanged(nameof(SelectedInfobase));
    }

    private bool MatchesSearchTagFilter(Infobase ib)
    {
        // Приватная база заблокированного профиля не проходит ни один фильтр (0.3.9.85).
        if (!IsVisibleForPrivateFilter(ib))
            return false;

        if (!MatchesConnectionTypeFilter(ib))
            return false;

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var q = SearchText.Trim();
            if (!InfobaseSearch.Matches(ib, q, NoteSearchText))
                return false;
        }

        foreach (var tag in TagFilterItems.Where(t => t.IsSelected))
        {
            if (!ib.Tags.Any(t => string.Equals(t, tag.Name, StringComparison.OrdinalIgnoreCase)))
                return false;
        }
        return true;
    }

    private static bool ContainsIgnoreCase(string? source, string value) =>
        !string.IsNullOrWhiteSpace(source) && source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;

    // ======================= Теги =======================

    private void RebuildTagFilters()
    {
        // Выбор сохраняется: пересборка идёт при каждом перестроении дерева,
        // и без этого действующий отбор сбрасывался бы при любой правке базы.
        var selected = TagFilterItems.Where(t => t.IsSelected)
            .Select(t => t.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        TagFilterItems.Clear();
        // Приватные базы заблокированного профиля скрыты — их теги в панель не попадают (0.3.9.85).
        foreach (var tag in _allInfobases
                     .Where(IsVisibleForPrivateFilter)
                     .SelectMany(ib => ib.Tags)
                     .Where(t => !string.IsNullOrWhiteSpace(t))
                     .Select(t => t.Trim())
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(t => t, StringComparer.OrdinalIgnoreCase))
        {
            TagFilterItems.Add(new TagFilterItem(tag) { IsSelected = selected.Contains(tag) });
        }

        // HasActiveTagFilter отдельно не поднимается: интерфейс слушает и его,
        // и это событие, и панель пересобиралась бы дважды на одно перестроение.
        TagFiltersRebuilt?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Набор тегов пересобран целиком. Отдельное событие нужно, чтобы
    /// интерфейс перестраивал панель один раз, а не на каждый добавленный
    /// элемент коллекции.
    /// </summary>
    public event EventHandler? TagFiltersRebuilt;

    /// <summary>
    /// Добавляет тег к базе прямо в строке названия (без отдельного окна).
    /// Параметр приходит как object[]: [0] = Infobase, [1] = текст тега.
    /// </summary>
    private void AddTagInline(object? parameter)
    {
        if (parameter is not object[] values || values.Length < 2)
            return;
        if (values[0] is not Infobase infobase || values[1] is not string rawTag)
            return;

        var tag = rawTag.Trim();
        if (tag.Length == 0 || infobase.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            return;

        var wasFiltering = IsFilterModeActive();
        infobase.Tags.Add(tag);
        infobase.NotifyTagsChanged();
        SaveSilently();
        RebuildTagFilters();

        // Пересобираем список, только если состав видимых баз мог измениться:
        // без фильтра строка сама показывает новый чип по уведомлению модели.
        if (wasFiltering || IsFilterModeActive())
            ApplyFilter();
    }

    /// <summary>
    /// Убирает тег у базы. Параметр той же формы, что и в WPF-версии:
    /// массив из базы и тега.
    /// </summary>
    private void RemoveTag(object? parameter)
    {
        if (parameter is not object[] values || values.Length < 2)
            return;
        if (values[0] is not Infobase infobase || values[1] is not string tag)
            return;

        // Признак снимается до пересборки отбора: она убирает из панели тег,
        // которого больше нет ни у одной базы, и проверка после неё уже
        // не увидела бы, что список показан отобранным.
        var wasFiltering = IsFilterModeActive();
        infobase.Tags.RemoveAll(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
        infobase.NotifyTagsChanged();
        SaveSilently();
        RebuildTagFilters();

        if (wasFiltering || IsFilterModeActive())
            ApplyFilter();
    }

    private void SearchByTag(object? parameter)
    {
        var name = parameter as string;
        if (string.IsNullOrWhiteSpace(name))
            return;
        var item = TagFilterItems.FirstOrDefault(t => t.Name == name);
        if (item is null)
            return;
        item.IsSelected = !item.IsSelected;
        OnPropertyChanged(nameof(HasActiveTagFilter));
        ApplyFilter();
    }

    public bool HasActiveTagFilter => TagFilterItems.Any(t => t.IsSelected);

    private void ClearTagFilters()
    {
        foreach (var item in TagFilterItems)
            item.IsSelected = false;
        OnPropertyChanged(nameof(HasActiveTagFilter));
        ApplyFilter();
    }

    // ======================= Группы =======================

    /// <summary>Возвращает true, если группа свёрнута (используется конвертерами).</summary>
    public bool IsGroupCollapsed(string groupName)
    {
        if (string.IsNullOrWhiteSpace(groupName))
            return false;
        foreach (var node in AllGroupNodes)
        {
            var found = FindNode(node, groupName);
            if (found is not null)
                return !found.IsExpanded;
        }
        return false;
    }

    private static GroupNodeViewModel? FindNode(GroupNodeViewModel node, string fullPathOrName)
    {
        if (string.Equals(node.FullPath, fullPathOrName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(node.DisplayName, fullPathOrName, StringComparison.OrdinalIgnoreCase))
            return node;
        foreach (var child in node.Children)
        {
            var found = FindNode(child, fullPathOrName);
            if (found is not null)
                return found;
        }
        return null;
    }

    private void ExpandAllGroups() => SetExpandedForAll(true);

    private void CollapseAllGroups() => SetExpandedForAll(false);

    /// <summary>
    /// Массово меняет раскрытие всех узлов и сохраняет настройки один раз.
    /// Поузловое сохранение записывало бы весь файл настроек столько раз,
    /// сколько узлов в дереве, и всё это на потоке интерфейса.
    /// </summary>
    private void SetExpandedForAll(bool expanded)
    {
        var before = _collapsedGroups.Count;
        var snapshot = _collapsedGroups.ToHashSet(StringComparer.OrdinalIgnoreCase);

        _deferCollapsedSave = true;
        try
        {
            foreach (var root in AllGroupNodes)
                SetExpandedRecursive(root, expanded);
        }
        finally
        {
            _deferCollapsedSave = false;
        }

        // Файл настроек пишется только если набор действительно изменился:
        // «развернуть все» на уже развёрнутом дереве не должно трогать диск.
        if (_collapsedGroups.Count != before || !_collapsedGroups.SetEquals(snapshot))
        {
            MarkListStateDirty();
            PersistCollapsedGroups();
        }
    }

    private static void SetExpandedRecursive(GroupNodeViewModel node, bool expanded)
    {
        node.SetExpandedSilent(expanded);
        node.NotifyIsExpanded();
        foreach (var child in node.Children)
            SetExpandedRecursive(child, expanded);
    }

    // ===================== Ветки дерева групп (issue #341) =====================

    /// <summary>Узел «под курсором» для команд ветки: выбранная группа либо группа,
    /// в которой находится выбранная база. null — ветки нет.</summary>
    private GroupNodeViewModel? CurrentBranchNode()
    {
        if (SelectedGroupNode is { } group)
            return group;
        if (SelectedInfobase is { } ib && !string.IsNullOrWhiteSpace(ib.Group))
            return FindNode(n => string.Equals(n.FullPath, ib.Group, System.StringComparison.OrdinalIgnoreCase));
        return null;
    }

    /// <summary>Разворачивает ветку: узел и рекурсивно все подгруппы; соседние ветки
    /// не трогаются (issue #341). Свёрнутость отслеживается автоматически через
    /// <see cref="OnNodeExpandedChanged"/>.</summary>
    public void ExpandBranchOf(GroupNodeViewModel? node)
    {
        if (node is null)
            return;
        SetExpandedRecursive(node, expanded: true);
    }

    /// <summary>Сворачивает ветку: узел и рекурсивно все подгруппы; соседние ветки
    /// не трогаются (issue #341).</summary>
    public void CollapseBranchOf(GroupNodeViewModel? node)
    {
        if (node is null)
            return;
        SetExpandedRecursive(node, expanded: false);
    }

    /// <summary>Переключает ветку: свёрнутая — разворачивается, развёрнутая — сворачивается.</summary>
    public void ToggleGroupBranch(GroupNodeViewModel? node)
    {
        if (node is null)
            return;
        if (node.IsExpanded)
            CollapseBranchOf(node);
        else
            ExpandBranchOf(node);
    }

    private void SortGroups(bool ascending)
    {
        // Направление запоминается: RebuildTree пересобирает дерево из _groups
        // в исходном порядке, поэтому сортировать сами узлы бесполезно.
        _groupSortAscending = ascending;
        RebuildTree();
    }

    /// <summary>
    /// Issue #355: открывает окно свойств базы сразу на вкладке «Платформа».
    /// Вызывается при двойном клике по колонкам «Конфигурация»/«№ релиза».
    /// </summary>
    public void OpenPropertiesOnPlatformTab(Infobase infobase) =>
        EditInfobase(infobase, InfobasePropertiesTab.Platform);

    private void EditInfobase(Infobase? target = null,
        InfobasePropertiesTab initialTab = InfobasePropertiesTab.Default)
    {
        var ib = target ?? SelectedInfobase;
        if (ib is null)
            return;

        // Построение окна может упасть (битые ресурсы, иконки, темы, сбой локализации):
        // на Linux без обработчика это роняло приложение abort-ом (issue #168). Ловим
        // здесь, логируем и не даём сбою одного окна остановить работу программы.
        Workspace1C.ConnectionSettingsWindow dialog;
        try
        {
            dialog = new Workspace1C.ConnectionSettingsWindow(
                ib, _groups, FindInstalledPlatformVersions(), ib.Group,
                AvailableServers(), AvailablePorts(), AvailableConfigurations(),
                // Существующие теги всех баз — для автодополнения при добавлении (issue #283).
                _allInfobases.SelectMany(i => i.Tags)
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Distinct(StringComparer.OrdinalIgnoreCase),
                // Issue #355: вкладка «Платформа» при открытии из конфигурационных колонок.
                initialTab);
        }
        catch (Exception ex)
        {
            _logger.Error($"Не удалось открыть окно свойств базы: {ex.Message}", ex);
            return;
        }

        // Перед показом модального окна запоминаем позицию прокрутки списка: даже если
        // пользователь закроет окно без сохранения («Нет») и пересборки не будет, мы сможем
        // вернуть прежнюю позицию — иначе при закрытии модального окна Avalonia сама
        // подтягивает выбранную строку в видимую область и список «уезжает» (issue #252).
        TreeModalOpening?.Invoke();

        if (!dialog.ShowDialogSync(OwnerWindow()))
        {
            // Окно закрыто без сохранения («Нет») — пересборки дерева не было, поэтому
            // события TreeRebuilding/TreeRebuilt не сработали и позиция не восстановилась.
            // Возвращаем прежнюю позицию прокрутки явно (issue #252).
            TreeModalClosed?.Invoke();
            return;
        }

        // Применяем изменения к существующему объекту, а не заменяем его новым.
        // Диалог возвращает свежий Infobase, в который переносятся только
        // редактируемые поля, поэтому замена стёрла бы историю запусков,
        // порядок сортировки и номер горячей клавиши избранного. Перенос полей
        // вынесен в общий помощник InfobaseEditor.ApplyEdits (один источник для
        // WPF и Avalonia); он же поднимает NotifyAllPropertiesChanged — иначе при
        // активном отборе контейнер строки не пересоздаётся и привязки не
        // перечитывали бы обновлённые значения (issue #35).
        InfobaseEditor.ApplyEdits(ib, dialog.Result);

        // Правка могла снять или поставить звезду, а у базы без идентификатора
        // сменить и ключ слота: он строится из имени. Версия для Windows этого
        // не делает, и там слот теряется молча до следующего пересчёта.
        if (!ib.IsFavorite)
            _favoriteHotkeyIds.Remove(FavoriteKey(ib));
        SyncFavoriteHotkeys();

        SaveSilently();
        RebuildTree();
        ExportToIbasesAfterLocalChange();
        SelectedInfobase = ib;
        // Ссылка та же, поэтому сеттер молчит, а в строке состояния остаются
        // прежние порт, версия, пользователь и путь. Пересобираем явно.
        UpdateStatus();
        // Строки блока «Информация о подключении» тоже пересобираем явно
        // (issue #138, 1.0.1.84): сеттер не сработал из-за той же ссылки.
        RebuildConnectionInfoFields();
    }

    private void AddInfobase()
    {
        Workspace1C.AddEditWindow chooser;
        try { chooser = new Workspace1C.AddEditWindow(); }
        catch (Exception ex)
        {
            _logger.Error($"Не удалось открыть окно выбора типа элемента: {ex.Message}", ex);
            return;
        }
        if (!chooser.ShowDialogSync(OwnerWindow()))
            return;

        var defaultGroupPath = SelectedGroupNode?.Group is not null
            ? SelectedGroupNode.FullPath
            : (SelectedInfobase?.Group ?? string.Empty);

        switch (chooser.SelectedType)
        {
            case "Group":
                AddGroup();
                break;

            case "CreateEmpty":
            case "CreateFromTemplate":
                CreateInfobase(chooser.SelectedType == "CreateFromTemplate", defaultGroupPath);
                break;

            default:
                RegisterExistingInfobase(defaultGroupPath);
                break;
        }
    }

    /// <summary>Создание новой базы: пустой или из шаблона.</summary>
    private void CreateInfobase(bool fromTemplate, string defaultGroupPath)
    {
        Workspace1C.CreateInfobaseWindow dialog;
        try
        {
            dialog = new Workspace1C.CreateInfobaseWindow(
                fromTemplate,
                FindInstalledPlatformVersions(),
                defaultGroupPath,
                _groups,
                CreateInfobaseServers());
        }
        catch (Exception ex)
        {
            _logger.Error($"Не удалось открыть окно создания базы: {ex.Message}", ex);
            return;
        }

        if (!dialog.ShowDialogSync(OwnerWindow()) || dialog.Result is null)
            return;

        _allInfobases.Add(dialog.Result);
        Workspace1C.Services.Audit.AuditHub.Write(Workspace1C.Services.Audit.AuditActions.InfobaseAdd, dialog.Result.Name, true);
        SaveSilently();
        RebuildTree();
        ExportToIbasesAfterLocalChange();
        SelectedInfobase = dialog.Result;
        _dialog.ShowInfo(
            string.Format(LocalizationManager.T("Main.DlgBaseCreated"), dialog.Result.Name),
            LocalizationManager.T("Main.DlgBaseCreatedTitle"));
    }

    /// <summary>Регистрация уже существующей базы в списке.</summary>
    private void RegisterExistingInfobase(string defaultGroupPath)
    {
        Workspace1C.ConnectionSettingsWindow dialog;
        try
        {
            dialog = new Workspace1C.ConnectionSettingsWindow(
                null, _groups, FindInstalledPlatformVersions(), defaultGroupPath,
                AvailableServers(), AvailablePorts(), AvailableConfigurations(),
                // Существующие теги всех баз — для автодополнения при добавлении (issue #283).
                _allInfobases.SelectMany(i => i.Tags)
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Distinct(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            _logger.Error($"Не удалось открыть окно регистрации базы: {ex.Message}", ex);
            return;
        }

        if (!dialog.ShowDialogSync(OwnerWindow()))
            return;

        _allInfobases.Add(dialog.Result);
        Workspace1C.Services.Audit.AuditHub.Write(Workspace1C.Services.Audit.AuditActions.InfobaseAdd, dialog.Result.Name, true);
        SaveSilently();
        RebuildTree();
        ExportToIbasesAfterLocalChange();
        SelectedInfobase = dialog.Result;
    }

    /// <summary>Добавление группы: родитель берётся из выделения в дереве.</summary>
    private void AddGroup()
    {
        var parent = SelectedGroupNode?.Group;
        if (parent is null && !string.IsNullOrWhiteSpace(SelectedInfobase?.Group))
            parent = FindGroupByFullPath(SelectedInfobase!.Group);
        var dialog = new Workspace1C.GroupEditWindow(_groups, parent);
        if (!dialog.ShowDialogSync(OwnerWindow()))
            return;

        _groups.Add(dialog.Result);
        SaveGroupsSilently();
        RebuildTree();
    }

    private bool SaveList(List<Infobase> infobases)
    {
        try { _repository.Save(infobases); return true; }
        catch (Exception ex) { _logger.Error("Не удалось сохранить список баз", ex); return false; }
    }

    private bool SaveGroupList(List<Group> groups)
    {
        try { _repository.SaveGroups(groups); return true; }
        catch (Exception ex) { _logger.Error("Не удалось сохранить группы", ex); return false; }
    }

    /// <summary>Приводит путь группы к каноническому виду: и «/», и «\\» как разделители.</summary>
    private static string NormalizeGroupPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;
        var parts = path
            .Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0);
        return string.Join(GroupHierarchyHelper.PathSeparator, parts);
    }

    /// <summary>Находит группу по полному пути с учётом нормализации разделителей.</summary>
    private Group? FindGroupByFullPath(string? fullPath)
    {
        var target = NormalizeGroupPath(fullPath);
        if (string.IsNullOrEmpty(target))
            return null;
        return _groups.FirstOrDefault(g =>
            string.Equals(NormalizeGroupPath(GroupHierarchyHelper.GetFullPath(g, _groups)), target,
                StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Серверы из уже зарегистрированных клиент-серверных баз (для автодополнения).</summary>
    private IEnumerable<string> AvailableServers() => _allInfobases
        .Where(b => b?.Connection?.Type == ConnectionType.ClientServer)
        .Select(b => b.Connection!.Server?.Trim() ?? string.Empty)
        .Where(s => !string.IsNullOrEmpty(s))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Имена конфигураций из всех баз списка и из «Имени конфигурации» типовых конфигураций
    /// (без дублей, по алфавиту) для выпадающего списка поля «Конфигурация» в окне свойств
    /// базы (issue #338). Правило объединения — <see cref="ConnectionSettingsViewModel.MergeAvailableConfigurations"/>.
    /// </summary>
    private IEnumerable<string> AvailableConfigurations()
    {
        return ConnectionSettingsViewModel.MergeAvailableConfigurations(
            _allInfobases.Select(b => b?.ConfigurationName ?? string.Empty),
            AppServices.GetRequiredService<ICustomConfigTypesStore>().LoadAll());
    }

    /// <summary>
    /// Серверы 1С для выпадающего списка окна создания ИБ (issue #305): «server:port»,
    /// как в окне правки свойств базы, где сервер выбирается вместе с портом.
    /// Отдельный метод: окно правки свойств использует сервер и порт отдельными полями
    /// и остаётся на <see cref="AvailableServers"/>.
    /// </summary>
    private IEnumerable<string> CreateInfobaseServers() => _allInfobases
        .Where(b => b?.Connection?.Type == ConnectionType.ClientServer)
        .Select(b => CreateInfobaseService.Format1CServer(b.Connection!.Server, b.Connection!.Port))
        .Where(s => !string.IsNullOrEmpty(s))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);

    /// <summary>Порты из уже зарегистрированных клиент-серверных баз.</summary>
    private IEnumerable<int> AvailablePorts() => _allInfobases
        .Where(b => b?.Connection?.Type == ConnectionType.ClientServer)
        .Select(b => b.Connection!.Port)
        .Where(p => p > 0)
        .Distinct()
        .OrderBy(p => p);

    /// <summary>
    /// Ключ узла, пригодный для хранения в настройках, либо null.
    /// Годятся только полный путь группы и внутренний маркер служебного узла:
    /// они не зависят от языка интерфейса. У узла без группы и без маркера
    /// NodeKey это отображаемое имя, то есть локализованная строка, которая
    /// после смены языка перестанет совпадать, а с реальной группой такого же
    /// имени ещё и столкнётся.
    /// </summary>
    private static string? PersistableNodeKey(GroupNodeViewModel node)
    {
        if (node.Group is not null && !string.IsNullOrEmpty(node.FullPath))
            return node.FullPath;
        return string.IsNullOrEmpty(node.Marker) ? null : node.Marker;
    }

    /// <summary>
    /// Восстанавливает свёрнутость узла и его потомков из сохранённого набора.
    /// </summary>
    private void ApplyExpandedState(GroupNodeViewModel node)
    {
        var key = PersistableNodeKey(node);
        if (key is not null)
            node.SetExpandedSilent(!_collapsedGroups.Contains(key));
        foreach (var child in node.Children)
            ApplyExpandedState(child);
    }

    /// <summary>
    /// Подписывает узел на запоминание свёрнутости. Раскрытие меняется и мышью
    /// через привязку контейнера, и командами «развернуть все» / «свернуть все»,
    /// поэтому отслеживается само свойство, а не места его изменения.
    /// </summary>
    private void SubscribeExpandedTracking(GroupNodeViewModel node)
    {
        node.PropertyChanged -= OnNodeExpandedChanged;
        node.PropertyChanged += OnNodeExpandedChanged;
        foreach (var child in node.Children)
            SubscribeExpandedTracking(child);
    }

    private void OnNodeExpandedChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(GroupNodeViewModel.IsExpanded) || sender is not GroupNodeViewModel node)
            return;

        var key = PersistableNodeKey(node);
        if (key is null)
            return;

        var changed = node.IsExpanded ? _collapsedGroups.Remove(key) : _collapsedGroups.Add(key);
        if (!changed || _deferCollapsedSave)
            return;

        MarkListStateDirty();
        PersistCollapsedGroups();
    }

    private void PersistCollapsedGroups()
    {
        _settings.CollapsedGroups = _collapsedGroups.ToList();
        SaveSettingsSilently();
    }

    /// <summary>
    /// Запускает периодическое автосохранение состояния списка (раскрытых и
    /// свёрнутых групп). Таймер работает, только когда автосохранение включено
    /// в настройках; по тику сохраняет на диск группы, если они менялись с
    /// прошлого сохранения. При выключенной настройке таймер останавливается.
    /// </summary>
    private void StartListStateAutoSave()
    {
        if (_settings.AutoSaveListState)
        {
            if (_listStateAutoSaveTimer is not null)
                return;
            _listStateAutoSaveTimer = new Avalonia.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(Math.Max(1, _settings.ListStateAutoSaveIntervalSeconds))
            };
            _listStateAutoSaveTimer.Tick += OnListStateAutoSaveTick;
            _listStateAutoSaveTimer.Start();
        }
        else if (_listStateAutoSaveTimer is not null)
        {
            _listStateAutoSaveTimer.Stop();
            _listStateAutoSaveTimer.Tick -= OnListStateAutoSaveTick;
            _listStateAutoSaveTimer = null;
        }
    }

    private void OnListStateAutoSaveTick(object? sender, System.EventArgs e)
        => SaveListStateIfDirty();

    /// <summary>Сохраняет свёрнутые группы, только если они менялись с последнего сохранения.</summary>
    private void SaveListStateIfDirty()
    {
        if (!_listStateDirty)
            return;
        _listStateDirty = false;
        PersistCollapsedGroups();
    }

    /// <summary>Помечает состояние списка изменившимся: его сохранит следующий тик таймера автосохранения.</summary>
    private void MarkListStateDirty()
    {
        _listStateDirty = true;
    }

    /// <summary>Сохраняет группы, возвращая признак успеха: ошибка идёт в журнал.</summary>
    private bool SaveGroupsSilently() => SaveGroupList(_groups);

    /// <summary>
    /// Окно-владелец для модальных окон. Спрятанное в трей окно владельцем
    /// быть не может: показ поверх невидимого окна роняет приложение.
    /// </summary>
    private static Avalonia.Controls.Window? OwnerWindow()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime
            is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            return null;

        foreach (var window in desktop.Windows)
        {
            if (window.IsActive && window.IsVisible)
                return window;
        }

        return desktop.MainWindow is { IsVisible: true } main ? main : null;
    }

    /// <summary>
    /// Открывает диалог редактирования конкретной группы (кнопка в колонке
    /// «Действия» строки группы). Сохраняет изменения в существующем объекте,
    /// чтобы иерархия по ParentId и все привязки остались валидными.
    /// </summary>
    private void EditGroup(Group group)
    {
        var dialog = new Workspace1C.GroupEditWindow(_groups, group.ParentId, group);
        if (!dialog.ShowDialogSync(OwnerWindow()))
            return;

        // Старые полные пути группы и её потомков фиксируются ДО применения изменений:
        // по ним пересчитываются пути баз (issue #171). Иначе после переименования базы
        // остаются на старом пути, уезжают в «Без группы», а сама группа становится
        // пустой и скрывается из дерева.
        var oldPathsById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var subtreeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { group.Id };
        CollectGroupDescendants(group.Id, subtreeIds);
        foreach (var id in subtreeIds)
        {
            var g = _groups.FirstOrDefault(x =>
                string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (g is not null)
                oldPathsById[id] = GroupHierarchyHelper.GetFullPath(g, _groups);
        }
        var oldRootPath = oldPathsById.TryGetValue(group.Id, out var orp) ? orp : string.Empty;

        group.Name = dialog.Result.Name;
        group.Description = dialog.Result.Description;
        group.Color = dialog.Result.Color;
        group.IconColor = dialog.Result.IconColor ?? string.Empty;
        group.Icon = dialog.Result.Icon ?? string.Empty;
        group.ParentId = dialog.Result.ParentId;

        var newRootPath = GroupHierarchyHelper.GetFullPath(group, _groups);

        // Пересчитываем Infobase.Group у всех баз подветки на новый полный путь группы,
        // чтобы группа осталась видимой вместе со своими базами после переименования.
        RemapSubtreeInfobasePaths(oldPathsById, oldRootPath, newRootPath);

        // Записываются оба файла; экспорт идёт только когда удались оба: иначе
        // пути баз и дерево групп разъедутся, и базы уедут в «Без группы».
        var saved = SaveSilently();
        saved &= SaveGroupsSilently();
        if (saved)
            ExportToIbasesAfterLocalChange();
        RebuildTree();

        // Узлы групп пересоздаются при пересборке; восстанавливаем выделение отредактированной
        // группы на новом узле (по идентификатору). Нужно и для правки из кнопки «Действия»
        // строки группы, где SelectedGroupNode мог быть не выставлен до открытия диалога.
        if (!string.IsNullOrEmpty(group.Id)
            && FindNode(n => string.Equals(n.Group?.Id, group.Id, StringComparison.OrdinalIgnoreCase)) is { } editedNode)
            SelectedGroupNode = editedNode;
    }

    /// <summary>
    /// Редактирует оформление служебного узла «Без группы» (цвет и иконку) по аналогии
    /// с обычной группой (issue #240). Изменения сохраняются в настройках приложения
    /// и применяются к узлу при пересборке дерева.
    /// </summary>
    private void EditNoGroupNode()
    {
        Workspace1C.GroupEditWindow dialog;
        try
        {
            dialog = new Workspace1C.GroupEditWindow(
                _groups,
                _settings.NoGroupColor,
                _settings.NoGroupIconColor,
                _settings.NoGroupIcon ?? string.Empty);
        }
        catch (Exception ex)
        {
            _logger.Error($"Не удалось открыть окно оформления узла «Без группы»: {ex.Message}", ex);
            return;
        }

        if (!dialog.ShowDialogSync(OwnerWindow()))
            return;

        _settings.NoGroupColor = string.IsNullOrWhiteSpace(dialog.Result.Color) ? "#6B7280" : dialog.Result.Color;
        _settings.NoGroupIconColor = string.IsNullOrWhiteSpace(dialog.Result.IconColor) ? "#FFFFFF" : dialog.Result.IconColor;
        _settings.NoGroupIcon = dialog.Result.Icon ?? string.Empty;

        RebuildTree();
        SaveSettingsSilently();
    }

    /// <summary>
    /// Редактирует оформление служебного узла «Закреплённые» (цвет и иконку) по аналогии
    /// с узлом «Без группы». Изменения сохраняются в настройках приложения.
    /// </summary>
    private void EditPinnedNode()
    {
        Workspace1C.GroupEditWindow dialog;
        try
        {
            dialog = new Workspace1C.GroupEditWindow(
                _groups,
                _settings.PinnedColor,
                _settings.PinnedIconColor,
                _settings.PinnedIcon ?? string.Empty);
        }
        catch (Exception ex)
        {
            _logger.Error($"Не удалось открыть окно оформления узла «Закреплённые»: {ex.Message}", ex);
            return;
        }

        if (!dialog.ShowDialogSync(OwnerWindow()))
            return;

        _settings.PinnedColor = string.IsNullOrWhiteSpace(dialog.Result.Color) ? "#8B5CF6" : dialog.Result.Color;
        _settings.PinnedIconColor = string.IsNullOrWhiteSpace(dialog.Result.IconColor) ? "#FFFFFF" : dialog.Result.IconColor;
        _settings.PinnedIcon = dialog.Result.Icon ?? string.Empty;

        RebuildTree();
        SaveSettingsSilently();
    }

    /// <summary>
    /// Возвращает группу из параметра команды (кнопка в колонке «Действия» строки группы):
    /// параметром служит либо сам узел группы, либо модель группы.
    /// </summary>
    private static Group? ResolveGroup(object? parameter) =>
        parameter is Group g ? g : (parameter as GroupNodeViewModel)?.Group;

    /// <summary>
    /// Удаляет группу. Группа с подгруппами или базами не удаляется: сначала
    /// её надо освободить, как и в WPF-версии.
    /// </summary>
    private void DeleteGroup(Group group)
    {
        var subgroupCount = _groups.Count(g =>
            string.Equals(g.ParentId, group.Id, StringComparison.OrdinalIgnoreCase));

        var groupPaths = CollectGroupPaths(group.Id);
        var infobaseCount = _allInfobases.Count(ib =>
            !string.IsNullOrWhiteSpace(ib.Group) && groupPaths.Contains(ib.Group.Trim()));

        if (subgroupCount > 0 || infobaseCount > 0)
        {
            var reasons = new List<string>();
            if (subgroupCount > 0)
                reasons.Add(string.Format(LocalizationManager.T("Main.SubgroupsCount"), subgroupCount));
            if (infobaseCount > 0)
                reasons.Add(string.Format(LocalizationManager.T("Main.InfobasesCount"), infobaseCount));

            _dialog.ShowWarning(
                string.Format(LocalizationManager.T("Main.DeleteGroupImpossible"), group.Name) + "\n\n" +
                LocalizationManager.T("Main.DeleteGroupContains") + "\n" +
                string.Join("\n", reasons.Select(r => "• " + r)) + ".\n\n" +
                LocalizationManager.T("Main.DeleteGroupFirstMove"));
            return;
        }

        if (!_dialog.Confirm(string.Format(LocalizationManager.T("Main.DeleteGroupConfirm"), group.Name)))
            return;

        // Полный путь удаляемой пустой группы запоминаем ДО удаления из коллекции:
        // после _groups.Remove путь уже не построить. Список защищает группу от
        // возвращения при синхронизации с ibases.v8i (issue #327).
        var deletedGroupPath = GroupHierarchyHelper.GetFullPath(group, _groups);

        _groups.Remove(group);
        if (!string.IsNullOrWhiteSpace(deletedGroupPath))
        {
            try { _deletedGroupPaths.Add(deletedGroupPath); }
            catch { /* хранение не должно ломать удаление группы */ }
        }
        SelectedGroupNode = null;
        SaveGroupsSilently();
        RebuildTree();
    }

    /// <summary>Группы для окна: путь узла считается по этому же списку.</summary>
    public IReadOnlyList<Group> Groups => _groups;

    /// <summary>
    /// Перемещает базу в указанную группу (полный путь).
    /// <paramref name="insertBefore"/> — база, перед которой вставить (null = в конец группы).
    /// </summary>
    public void MoveInfobaseToGroup(Infobase infobase, string groupFullPath, Infobase? insertBefore = null)
    {
        var targetPath = groupFullPath ?? string.Empty;
        var targetNorm = NormalizeGroupPath(targetPath);

        // Диагностика issue #112: перенос в «Без группы» журналируется со стеком
        // вызова — по diagnostics-ZIP видно, какой механизм записал Group = ""
        // (DnD-ghost, стабилизация выделения, пакетная операция и т.п.).
        if (string.IsNullOrEmpty(targetNorm))
        {
            _logger.Warn($"[move] «{infobase.Name}» (Id={infobase.Id}) → «Без группы»; " +
                         $"была в: «{infobase.Group}»;\n{Environment.StackTrace}");
        }
        else
        {
            _logger.Info($"[move] «{infobase.Name}» → «{targetNorm}» (была в «{infobase.Group}»)");
        }

        infobase.Group = string.IsNullOrEmpty(targetNorm) ? targetPath : targetNorm;

        var siblings = _allInfobases
            .Where(i => !ReferenceEquals(i, infobase)
                        && string.Equals(NormalizeGroupPath(i.Group), targetNorm,
                            StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (insertBefore is not null
            && siblings.Any(s => ReferenceEquals(s, insertBefore)
                                 || string.Equals(s.Id, insertBefore.Id, StringComparison.OrdinalIgnoreCase)
                                    && !string.IsNullOrEmpty(insertBefore.Id)))
        {
            var index = siblings.FindIndex(s =>
                ReferenceEquals(s, insertBefore)
                || (string.Equals(s.Id, insertBefore.Id, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(insertBefore.Id)));
            siblings.Insert(Math.Max(0, index), infobase);
        }
        else
        {
            siblings.Add(infobase);
        }

        for (var i = 0; i < siblings.Count; i++)
            siblings[i].SortOrder = (i + 1) * 10;

        // Экспорт только после удачной записи: иначе ibases.v8i получит новую
        // группу, а свой файл останется со старой, и перезапуск их разведёт.
        if (SaveSilently())
            ExportToIbasesAfterLocalChange();
        RebuildTree();

        // Выбор не менялся, а группа базы изменилась: подзаголовок правой панели
        // считается от неё и сам об этом не узнает.
        OnPropertyChanged(nameof(RightPanelSubtitle));
    }

    /// <summary>
    /// Перемещает группу под другую группу (или в корень при пустом newParentId)
    /// вместе со всеми вложенными подгруппами и информационными базами.
    /// Обновляет ParentId и полные пути Infobase.Group у всей подветки.
    /// </summary>
    public void MoveGroupUnder(Group group, string newParentId)
    {
        newParentId ??= string.Empty;
        if (string.Equals(group.Id, newParentId, StringComparison.OrdinalIgnoreCase))
            return;

        // Родитель тот же: сброс группы на её текущего родителя не должен
        // переписывать три файла ради нулевого изменения.
        if (string.Equals(group.ParentId, newParentId, StringComparison.OrdinalIgnoreCase))
            return;

        // Нельзя сделать родителем потомка этой группы (иначе цикл в иерархии).
        if (!string.IsNullOrEmpty(newParentId)
            && GroupHierarchyHelper.IsAncestorOrSelf(newParentId, group.Id, _groups))
            return;

        // Старые полные пути: сама группа + все потомки (до смены ParentId).
        var oldPathsById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var subtreeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { group.Id };
        CollectGroupDescendants(group.Id, subtreeIds);
        foreach (var id in subtreeIds)
        {
            var g = _groups.FirstOrDefault(x =>
                string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (g is not null)
                oldPathsById[id] = GroupHierarchyHelper.GetFullPath(g, _groups);
        }

        var oldRootPath = oldPathsById.TryGetValue(group.Id, out var orp) ? orp : string.Empty;
        var oldRootNorm = NormalizeGroupPath(oldRootPath);

        // Меняем родителя только у перемещаемой группы; вложенные группы
        // остаются её потомками через свои ParentId и переезжают вместе с ней.
        group.ParentId = newParentId;

        var newRootPath = GroupHierarchyHelper.GetFullPath(group, _groups);

        // pathRemap: старый путь (и нормализованный) → новый канонический.
        var pathRemap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(oldRootPath) && !string.IsNullOrEmpty(newRootPath))
        {
            pathRemap[oldRootPath] = newRootPath;
            pathRemap[oldRootNorm] = newRootPath;
        }

        foreach (var id in subtreeIds)
        {
            var g = _groups.FirstOrDefault(x =>
                string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (g is null || !oldPathsById.TryGetValue(id, out var oldPath))
                continue;
            var newPath = GroupHierarchyHelper.GetFullPath(g, _groups);
            if (string.IsNullOrEmpty(oldPath) || string.IsNullOrEmpty(newPath))
                continue;
            pathRemap[oldPath] = newPath;
            pathRemap[NormalizeGroupPath(oldPath)] = newPath;
        }

        if (pathRemap.Count > 0)
        {
            // Длинные пути первыми — чтобы «A / B» не переписывался как префикс «A».
            var remapByLength = pathRemap
                .OrderByDescending(kv => kv.Key.Length)
                .ToList();

            foreach (var ib in _allInfobases)
            {
                var current = ib.Group?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(current))
                    continue;

                var currentNorm = NormalizeGroupPath(current);
                if (pathRemap.TryGetValue(current, out var mapped)
                    || pathRemap.TryGetValue(currentNorm, out mapped))
                {
                    ib.Group = mapped;
                    continue;
                }

                // Префикс: база во вложенном пути, которого не было в pathRemap.
                // Путь считается по нормализованному ключу, иначе база не найдёт
                // свой узел при перестройке дерева и уедет в «Без группы».
                foreach (var (oldKey, newKey) in remapByLength)
                {
                    var oldKeyNorm = NormalizeGroupPath(oldKey);
                    if (string.IsNullOrEmpty(oldKeyNorm))
                        continue;
                    var prefix = oldKeyNorm + GroupHierarchyHelper.PathSeparator;
                    if (!currentNorm.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    ib.Group = newKey + currentNorm.Substring(oldKeyNorm.Length);
                    break;
                }

                // Фолбэк на случай расхождений в формате пути: путь пересчитывается
                // по старому корневому пути подветки.
                if (!string.IsNullOrEmpty(oldRootNorm)
                    && !string.IsNullOrEmpty(newRootPath)
                    && (string.Equals(currentNorm, oldRootNorm, StringComparison.OrdinalIgnoreCase)
                        || currentNorm.StartsWith(oldRootNorm + GroupHierarchyHelper.PathSeparator,
                            StringComparison.OrdinalIgnoreCase)))
                {
                    var suffix = currentNorm.Length > oldRootNorm.Length
                        ? currentNorm.Substring(oldRootNorm.Length)
                        : string.Empty;
                    ib.Group = newRootPath + suffix;
                }
            }

            if (_collapsedGroups.Count > 0)
            {
                var updated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var key in _collapsedGroups)
                {
                    if (pathRemap.TryGetValue(key, out var mapped)
                        || pathRemap.TryGetValue(NormalizeGroupPath(key), out mapped))
                        updated.Add(mapped);
                    else if (!string.IsNullOrEmpty(oldRootNorm)
                             && NormalizeGroupPath(key).StartsWith(oldRootNorm + GroupHierarchyHelper.PathSeparator,
                                 StringComparison.OrdinalIgnoreCase)
                             && pathRemap.TryGetValue(oldRootPath, out var newRoot))
                        // Совпадение ищется по нормализованному пути, значит и суффикс
                        // режется от него же: иначе длины разойдутся и ключ станет битым.
                        updated.Add(newRoot + NormalizeGroupPath(key).Substring(oldRootNorm.Length));
                    else
                        updated.Add(key);
                }
                _collapsedGroups.Clear();
                foreach (var k in updated)
                    _collapsedGroups.Add(k);

                // В WPF свёрнутость после переноса остаётся только в памяти:
                // ключи переложены, а настройки не сохраняются.
                MarkListStateDirty();
                PersistCollapsedGroups();
            }
        }

        // Записываются оба файла, экспорт идёт только когда удались оба: иначе
        // пути баз и дерево групп разъедутся, и базы уедут в «Без группы».
        var saved = SaveSilently();
        saved &= SaveGroupsSilently();
        if (saved)
            ExportToIbasesAfterLocalChange();
        RebuildTree();

        // Группа выбранной базы могла измениться вместе с путём подветки,
        // а подзаголовок правой панели считается от базы и об этом не узнает.
        OnPropertyChanged(nameof(RightPanelSubtitle));
    }

    /// <summary>Полные пути группы и всех её потомков: по ним ищутся базы внутри.</summary>
    private HashSet<string> CollectGroupPaths(string groupId)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { groupId };
        CollectGroupDescendants(groupId, ids);

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            var group = _groups.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));
            if (group is not null)
                paths.Add(GroupHierarchyHelper.GetFullPath(group, _groups));
        }
        return paths;
    }

    private void CollectGroupDescendants(string parentId, ISet<string> result)
    {
        foreach (var child in _groups.Where(g => string.Equals(g.ParentId, parentId, StringComparison.OrdinalIgnoreCase)))
        {
            if (result.Add(child.Id))
                CollectGroupDescendants(child.Id, result);
        }
    }

    /// <summary>
    /// Пересчитывает полные пути <see cref="Infobase.Group"/> у всех баз подветки группы
    /// после её переименования или перемещения. Старые пути собраны в
    /// <paramref name="oldPathsById"/> ДО применения изменений, а <paramref name="oldRootPath"/>
    /// и <paramref name="newRootPath"/> — пути самой группы до и после.
    /// Предотвращает «исчезновение» группы (issue #171): иначе базы остаются со старым путём,
    /// попадают в «Без группы», а сама группа становится пустой и скрывается из дерева.
    /// </summary>
    private void RemapSubtreeInfobasePaths(
        IReadOnlyDictionary<string, string> oldPathsById,
        string oldRootPath,
        string newRootPath)
    {
        var oldRootNorm = NormalizeGroupPath(oldRootPath);
        var newRootPathNorm = NormalizeGroupPath(newRootPath);

        // pathRemap: старый путь (и нормализованный) → новый канонический.
        var pathRemap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(oldRootPath) && !string.IsNullOrEmpty(newRootPath))
        {
            pathRemap[oldRootPath] = newRootPath;
            pathRemap[oldRootNorm] = newRootPath;
        }

        foreach (var (id, oldPath) in oldPathsById)
        {
            if (string.IsNullOrEmpty(oldPath))
                continue;
            var g = _groups.FirstOrDefault(x =>
                string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (g is null)
                continue;
            var newPath = GroupHierarchyHelper.GetFullPath(g, _groups);
            if (string.IsNullOrEmpty(newPath))
                continue;
            pathRemap[oldPath] = newPath;
            var norm = NormalizeGroupPath(oldPath);
            if (!string.IsNullOrEmpty(norm))
                pathRemap[norm] = newPath;
        }

        if (pathRemap.Count == 0)
            return;

        // Длинные пути первыми — чтобы «A / B» не переписывался как префикс «A».
        var remapByLength = pathRemap
            .OrderByDescending(kv => kv.Key.Length)
            .ToList();

        foreach (var ib in _allInfobases)
        {
            var current = ib.Group?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(current))
                continue;

            var currentNorm = NormalizeGroupPath(current);
            if (pathRemap.TryGetValue(current, out var mapped)
                || pathRemap.TryGetValue(currentNorm, out mapped))
            {
                ib.Group = mapped;
                continue;
            }

            // Префикс: база во вложенном пути, которого не было в pathRemap.
            // Путь считается по нормализованному ключу, иначе база не найдёт
            // свой узел при перестройке дерева и уедет в «Без группы».
            foreach (var (oldKey, newKey) in remapByLength)
            {
                var oldKeyNorm = NormalizeGroupPath(oldKey);
                if (string.IsNullOrEmpty(oldKeyNorm))
                    continue;
                var prefix = oldKeyNorm + GroupHierarchyHelper.PathSeparator;
                if (!currentNorm.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                ib.Group = newKey + currentNorm.Substring(oldKeyNorm.Length);
                break;
            }

            // Фолбэк на случай расхождений в формате пути: путь пересчитывается
            // по старому корневому пути подветки.
            if (!string.IsNullOrEmpty(oldRootNorm)
                && !string.IsNullOrEmpty(newRootPathNorm)
                && (string.Equals(currentNorm, oldRootNorm, StringComparison.OrdinalIgnoreCase)
                    || currentNorm.StartsWith(oldRootNorm + GroupHierarchyHelper.PathSeparator,
                        StringComparison.OrdinalIgnoreCase)))
            {
                var suffix = currentNorm.Length > oldRootNorm.Length
                    ? currentNorm.Substring(oldRootNorm.Length)
                    : string.Empty;
                ib.Group = newRootPathNorm + suffix;
            }
        }

        if (_collapsedGroups.Count > 0)
        {
            var updated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in _collapsedGroups)
            {
                if (pathRemap.TryGetValue(key, out var mapped)
                    || pathRemap.TryGetValue(NormalizeGroupPath(key), out mapped))
                    updated.Add(mapped);
                else if (!string.IsNullOrEmpty(oldRootNorm)
                         && NormalizeGroupPath(key).StartsWith(oldRootNorm + GroupHierarchyHelper.PathSeparator,
                             StringComparison.OrdinalIgnoreCase)
                         && pathRemap.TryGetValue(oldRootPath, out var newRoot))
                    updated.Add(newRoot + NormalizeGroupPath(key).Substring(oldRootNorm.Length));
                else
                    updated.Add(key);
            }
            _collapsedGroups.Clear();
            foreach (var k in updated)
                _collapsedGroups.Add(k);
            MarkListStateDirty();
            PersistCollapsedGroups();
        }
    }

    // ======================= Сохранение =======================

    /// <summary>
    /// Применяет выбранный язык интерфейса и сохраняет его в настройках.
    /// Локализация применяется сразу (обновляются окна с привязками Loc) и
    /// восстанавливается при следующем запуске.
    /// </summary>
    /// <param name="code">Код языка, например "ru", "en" или загруженного внешнего.</param>
    public void ApplyLanguage(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return;

        Console.Error.WriteLine("[l10n-debug] MainViewModel.ApplyLanguage(" + code + ")");
        _settings.Language = code;
        SaveSettingsSilently();

        try
        {
            Workspace1C.Localization.LocalizationManager.Instance.SetLanguage(code);
        }
        catch (Exception ex)
        {
            _logger.Error("Не удалось применить язык интерфейса", ex);
        }

        // Вычисляемые локализованные свойства (например, LongOperationAlarmTooltip
        // у колокольчика, issue #131) не откликаются на смену языка сами: пустое имя
        // свойства означает «изменились все» — так же делает WPF-версия
        // (MainViewModel.Theme.cs, HandleLanguageChanged). Подсказку уведомляем и
        // явно — не полагаемся на обработку пустого имени в привязках Avalonia.
        OnPropertyChanged(nameof(LongOperationAlarmTooltip));
        OnPropertyChanged(string.Empty);
        // Строка состояния собрана из локализованных частей и хранится готовой,
        // поэтому её надо пересобрать: сама она на смену языка не откликается.
        UpdateStatus();
    }

    /// <summary>
    /// Доля цвета группы в фоне строки-папки, проценты 0–100 (issue #145).
    /// 0 — цвет не подмешивается, 100 — чистый цвет группы. Изменение применяется
    /// сразу, без перезапуска: пересчитываются кисти уже построенных строк.
    /// </summary>
    public int GroupColorTintPercent
    {
        get => AppSettings.NormalizeGroupColorTintPercent(_settings.GroupColorTintPercent);
        set
        {
            var clamped = AppSettings.NormalizeGroupColorTintPercent(value);
            if (_settings.GroupColorTintPercent == clamped) return;
            _settings.GroupColorTintPercent = clamped;
            // Применяем сразу; запись в settings.json выполняет окно настроек
            // по «ОК», поэтому «Отмена» не сохраняет изменения.
            Themes.ThemeManager.ConfigureGroupRowTint(
                GroupColorTintPercent, GroupColorHoverTintPercent);
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Доля цвета группы в фоне строки-папки при наведении, проценты 0–100 (issue #145).
    /// 0 — цвет не подмешивается, 100 — чистый цвет группы.
    /// </summary>
    public int GroupColorHoverTintPercent
    {
        get => AppSettings.NormalizeGroupColorTintPercent(_settings.GroupColorHoverTintPercent);
        set
        {
            var clamped = AppSettings.NormalizeGroupColorTintPercent(value);
            if (_settings.GroupColorHoverTintPercent == clamped) return;
            _settings.GroupColorHoverTintPercent = clamped;
            // Применяем сразу; сохранение — по «ОК» окна настроек.
            Themes.ThemeManager.ConfigureGroupRowTint(
                GroupColorTintPercent, GroupColorHoverTintPercent);
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Сохраняет текущие настройки (включая язык интерфейса) на диск.
    /// Вызывается при закрытии окна в трей и при полном выходе, чтобы
    /// выбранный язык не терялся между запусками.
    /// </summary>
    public void PersistSettings()
    {
        _settings.Language = Workspace1C.Localization.LocalizationManager.Instance.CurrentLanguage;
        Console.Error.WriteLine("[l10n-debug] PersistSettings language=" + _settings.Language);
        // issue #182: при закрытии сбрасываем и отложенное сохранение выбранной строки.
        FlushPendingSettingsSave();
    }

    private void ExitApplication()
    {
        // Гарантируем сохранение выбранного языка при завершении программы:
        // если язык определился автоматически (по системе) и не сохранялся через
        // ApplyLanguage, записываем текущий код, чтобы он не потерялся между запусками.
        PersistSettings();
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    /// <summary>Сохраняет список баз, возвращая признак успеха: ошибка идёт в журнал.</summary>
    private bool SaveSilently() => SaveList(_allInfobases);

    /// <summary>Сохраняет настройки и сообщает, удалось ли.</summary>
    private bool SaveSettingsSafe()
    {
        try { _repository.SaveSettings(_settings); return true; }
        catch (Exception ex) { _logger.Error("Не удалось сохранить настройки", ex); return false; }
    }

    private void SaveSettingsSilently()
    {
        try
        {
            // Issue #146: любое сохранение настроек фиксирует явное решение по правке
            // структуры меню «Утилиты» (автовключение при наличии файла больше не сработает).
            _settings.UtilitiesMenuEditingEnabledInitialized = true;
            // issue #71 (запоминание размеров окон настроек): размеры окон «Настройки»
            // и «Настройка информационной базы» окна пишут напрямую в файл настроек
            // (репозиторий) — кэш главного VM их не видит. Подхватываем сохранённые
            // значения в кэш, чтобы очередное сохранение кэша не затирало запомненные
            // пользователем размеры (единый источник — файл настроек).
            SyncSettingsWindowSizesFromStore();
            _repository.SaveSettings(_settings);
        }
        catch (Exception ex) { _logger.Error("Не удалось сохранить настройки", ex); }
    }

    /// <summary>
    /// Синхронизирует сохранённые размеры окон настроек из файла в кэш
    /// <see cref="_settings"/> (issue #71): окна пишут размеры через репозиторий
    /// (своего кэша MainViewModel у них нет), а сохранение кэша целиком иначе
    /// возвращало бы старые (стартовые/нулевые) значения.
    /// </summary>
    private void SyncSettingsWindowSizesFromStore()
    {
        try
        {
            var stored = _repository.LoadSettings();
            if (stored is null)
                return;
            _settings.SettingsWindowWidth = stored.SettingsWindowWidth;
            _settings.SettingsWindowHeight = stored.SettingsWindowHeight;
            _settings.ConnectionSettingsWindowWidth = stored.ConnectionSettingsWindowWidth;
            _settings.ConnectionSettingsWindowHeight = stored.ConnectionSettingsWindowHeight;
        }
        catch (Exception)
        {
            // Размеры окон не критичны для сохранения остальных настроек: сбой чтения
            // файла не должен ронять сохранение.
        }
    }
}
#endif

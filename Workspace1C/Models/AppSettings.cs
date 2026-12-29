namespace Workspace1C.Models;

/// <summary>
/// Настройки интерфейса приложения, сохраняемые между запусками.
/// </summary>
public class AppSettings
{
    /// <summary>
    /// Версия схемы файла <c>settings.json</c> (см. <see cref="Workspace1C.Services.InfobaseRepository.ConfigSchemaVersion"/>).
    /// Используется для обратной совместимости и безопасной миграции: если файл создан более
    /// новой версией приложения, чем текущая, он откладывается в резервную копию, а приложение
    /// стартует с чистыми настройками вместо того, чтобы зависнуть на незнакомых данных.
    /// Значение 0 означает легаси-файл, созданный до введения версии схемы.
    /// </summary>
    public int SchemaVersion { get; set; }

    /// <summary>Показывать только избранные базы.</summary>
    public bool ShowFavoritesOnly { get; set; }

    /// <summary>Показывать только запущенные базы (issue #339).</summary>
    public bool ShowRunningOnly { get; set; }

    /// <summary>
    /// Единый режим списка главного окна (issue #52): "All" / "Favorites" / "Recent" / "Running".
    /// Канонические значения — <see cref="ListViewModes"/>. Пустое значение означает «Все базы»
    /// (обратная совместимость со старыми файлами, где режим задавался флагами
    /// <see cref="ShowFavoritesOnly"/>/<see cref="ShowRunningOnly"/>; миграция — в
    /// <see cref="NormalizeListMode"/>).
    /// </summary>
    public string ListMode { get; set; } = "";

    /// <summary>Группировать базы по группам.</summary>
    public bool GroupByGroup { get; set; } = true;

    /// <summary>Показывать пустые группы (без информационных баз) в дереве.</summary>
    public bool ShowEmptyGroups { get; set; } = false;

    /// <summary>
    /// Цвет фона заголовка узла «Без группы» (в формате #RRGGBB).
    /// По умолчанию серый, чтобы отличаться от обычных групп (синий #2D6CDF).
    /// </summary>
    public string NoGroupColor { get; set; } = "#6B7280";

    /// <summary>Цвет иконки узла «Без группы» (в формате #RRGGBB).</summary>
    public string NoGroupIconColor { get; set; } = "#FFFFFF";

    /// <summary>Ключ иконки узла «Без группы» (имя Geometry из Icons.xaml, пусто — по умолчанию).</summary>
    public string NoGroupIcon { get; set; } = string.Empty;

    /// <summary>
    /// Цвет фона заголовка узла «Закреплённые» (в формате #RRGGBB).
    /// По умолчанию фиолетовый, чтобы отличаться от обычных групп (синий #2D6CDF).
    /// </summary>
    public string PinnedColor { get; set; } = "#8B5CF6";

    /// <summary>Цвет иконки узла «Закреплённые» (в формате #RRGGBB).</summary>
    public string PinnedIconColor { get; set; } = "#FFFFFF";

    /// <summary>Ключ иконки узла «Закреплённые» (имя Geometry из Icons.xaml, пусто — по умолчанию).</summary>
    public string PinnedIcon { get; set; } = string.Empty;

    /// <summary>
    /// Доля цвета группы в фоне строки-папки (issue #145), проценты 0–100.
    /// 0 — цвет группы не подмешивается в фон строки (обычный фон строки),
    /// 100 — строка окрашена чистым цветом группы. Значение по умолчанию 30
    /// сохраняет прежнее поведение, поэтому старые файлы настроек читаются без миграции.
    /// </summary>
    public int GroupColorTintPercent { get; set; } = 30;

    /// <summary>
    /// Доля цвета группы в фоне строки-папки при наведении (issue #145), проценты 0–100.
    /// 0 — цвет не подмешивается, 100 — чистый цвет группы. Значение по умолчанию 45
    /// сохраняет прежнее поведение.
    /// </summary>
    public int GroupColorHoverTintPercent { get; set; } = 45;

    /// <summary>Название выбранной темы оформления.</summary>
    public string Theme { get; set; } = string.Empty;

    /// <summary>
    /// Тема приложения следует за режимом ОС (issue #108): при смене тёмного/светлого
    /// режима в Windows переключать светлый/тёмный вариант темы приложения. По умолчанию
    /// ЛОЖЬ — ручной выбор сохраняется. Действует только на Windows (см. OsThemeWatcher).
    /// </summary>
    public bool ThemeFollowsOs { get; set; }

    /// <summary>
    /// Идентификатор полноценной темы (см. <see cref="Themes.ThemeCatalog"/>): "light",
    /// "dark", "blue", "green" или пусто. Пусто — используется устаревшее поле
    /// <see cref="Theme"/> (обратная совместимость, см. <see cref="NormalizeThemeSelection"/>).
    /// </summary>
    public string FullTheme { get; set; } = string.Empty;

    /// <summary>
    /// Переопределение набора иконок темы (блок «Темы», 0.3.12.62): "Fluent", "Outline",
    /// "Material", "MacOS", "WindowsXp", "Glass" или пусто — набор задаёт тема.
    /// Старые файлы настроек без поля читаются как «по теме».
    /// </summary>
    public string IconSetOverride { get; set; } = string.Empty;

    /// <summary>
    /// Переопределение стиля кнопок управления окном (блок «Темы», 0.3.12.62): "Fluent",
    /// "Minimal", "Classic", "Material", "MacOS", "WindowsXp", "Glass" или пусто — стиль
    /// задаёт тема.
    /// </summary>
    public string WindowButtonStyleOverride { get; set; } = string.Empty;

    /// <summary>
    /// Код языка интерфейса, например "ru", "en", "de". Пусто — язык определяется
    /// автоматически (по языку операционной системы, если он доступен, иначе русский).
    /// </summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>
    /// Активная цветовая схема (тема оформления): именованный набор из двух палитр —
    /// для светлого и тёмного режима. Если задана — применяется при запуске (палитра по
    /// свойству <see cref="Theme"/>). Если отсутствует — используется встроенная схема.
    /// </summary>
    public ColorScheme? ActiveColorScheme { get; set; }

    /// <summary>
    /// Устаревшее поле для обратной совместимости: пользовательская схема светлой базовой темы
    /// из старых версий. Читается только для миграции в единую схему <see cref="ActiveColorScheme"/>
    /// (в новые файлы не записывается).
    /// </summary>
    public ColorScheme? LightColorScheme { get; set; }

    /// <summary>
    /// Устаревшее поле для обратной совместимости: пользовательская схема тёмной базовой темы
    /// из старых версий. Читается только для миграции в единую схему <see cref="ActiveColorScheme"/>
    /// (в новые файлы не записывается).
    /// </summary>
    public ColorScheme? DarkColorScheme { get; set; }

    /// <summary>Имена групп, свёрнутых в списке баз.</summary>
    public List<string> CollapsedGroups { get; set; } = new();

    /// <summary>
    /// Имена групп служб, свёрнутых в окне «Управление службами» (issue #11, пункт 4):
    /// состояние сворачивания групп запоминается между сеансами, как у списка баз
    /// (<see cref="CollapsedGroups"/>). Группы из набора открываются свёрнутыми,
    /// остальные — развёрнутыми.
    /// </summary>
    public List<string> CollapsedServiceGroups { get; set; } = new();

    /// <summary>
    /// Состояние сворачивания групп служб хотя бы раз сохранено (issue #11, пункт 4):
    /// false — первый запуск, все группы свёрнуты по умолчанию (C1); true — при открытии
    /// окна восстанавливается <see cref="CollapsedServiceGroups"/>. Флаг отличает
    /// «пользователь развернул все группы» (пустой список) от «состояние ещё не сохранялось».
    /// </summary>
    public bool ServiceGroupsStateInitialized { get; set; }

    /// <summary>
    /// Автосохранять состояние списка баз (раскрытые группы) по таймеру (Этап 13,
    /// функция №15 StartManager). false — состояние сохраняется только штатно
    /// (при завершении работы и по событиям изменения раскрытия).
    /// </summary>
    public bool AutoSaveListState { get; set; } = true;

    /// <summary>
    /// Периодичность автосохранения состояния списка (раскрытые группы) в секундах.
    /// По умолчанию — 10. Применяется, когда включено <see cref="AutoSaveListState"/>.
    /// </summary>
    public int ListStateAutoSaveIntervalSeconds { get; set; } = 10;

    /// <summary>Список установленных версий платформы 1С.</summary>
    public List<string> InstalledPlatformVersions { get; set; } = new();

    /// <summary>
    /// Пользовательские параметры запуска, добавленные в справочник параметров
    /// (issue #141). Дополняют встроенный список ключей командной строки 1С
    /// в окне «Конфигуратор параметров запуска».
    /// </summary>
    public List<string> CustomLaunchParameters { get; set; } = new();

    /// <summary>
    /// Дополнительные пути к каталогам установки платформы 1С
    /// (помимо стандартных Program Files и Program Files (x86)).
    /// Пользователь может указать нестандартные/портативные установки.
    /// </summary>
    public List<string> AdditionalPlatformSearchPaths { get; set; } = new();

    /// <summary>
    /// Последняя успешно использованная версия платформы при создании файловой ИБ.
    /// Подставляется по умолчанию в поле «Версия» окна создания (если версия ещё установлена).
    /// </summary>
    public string LastFileCreatePlatformVersion { get; set; } = "";

    /// <summary>
    /// Последняя успешно использованная версия платформы при создании клиент-серверной ИБ.
    /// Для клиент-серверной базы версия должна совпадать с версией сервера 1С,
    /// поэтому сохраняется отдельно от файловых баз.
    /// </summary>
    public string LastClientServerCreatePlatformVersion { get; set; } = "";

    /// <summary>
    /// Последний успешно использованный сервер СУБД при создании клиент-серверной ИБ
    /// (issue #305). Подставляется по умолчанию в поле «Сервер СУБД» окна создания.
    /// </summary>
    public string LastCreateDbServer { get; set; } = "";

    /// <summary>
    /// Последний успешно использованный порт сервера СУБД при создании клиент-серверной ИБ
    /// (issue #305). Подставляется по умолчанию в поле «Порт» окна создания.
    /// </summary>
    public string LastCreateDbPort { get; set; } = "";

    /// <summary>
    /// Последний использованный тип базы при создании ИБ (issue #305): "File" или "ClientServer".
    /// Подставляется по умолчанию при открытии окна создания. Пустое/неизвестное значение
    /// трактуется как "File" (обратная совместимость со старыми файлами настроек).
    /// </summary>
    public string LastCreateDbType { get; set; } = "File";

    /// <summary>
    /// Настраиваемый шаблон имени COM-коннектора 1С (issue #175).
    /// Пустая строка — использовать стандартные ProgID (<c>V85/V83/V82/V81.COMConnector</c>).
    /// Если шаблон задан, он разворачивается по версии платформы каждой базы и пробуется
    /// первым в переборе ProgID. Плейсхолдеры:
    /// <list type="bullet">
    /// <item><c>%V12%</c> — первые две цифры версии (например <c>83</c> для 8.3.x);</item>
    /// <item><c>%V3%</c> — третья цифра версии (например <c>27</c> для 8.3.27.x);</item>
    /// <item><c>%V4%</c> — четвёртая цифра версии (например <c>1644</c> для 8.3.27.1644).</item>
    /// </list>
    /// Пример: <c>V%V12%.ComConnector</c>.
    /// </summary>
    public string ComConnectorNameTemplate { get; set; } = "";

    /// <summary>
    /// Таймаут определения свойств конфигурации через COM-коннектор (issue #174), миллисекунды.
    /// Первое COM-подключение к клиент-серверной базе (особенно localhost с холодным стартом
    /// сервера, обращением к лицензиям HASP и первичным созданием сеанса) часто превышает 8 секунд.
    /// Значение по умолчанию 30000 мс — чтение выполняется только по явной команде, поэтому
    /// длинный таймаут не мешает старту. Минимально допустимое значение — 1000.
    /// </summary>
    public int ComDetectTimeoutMs { get; set; } = 30000;

    /// <summary>
    /// Диагностика резервного копирования средствами СУБД (issue #143, 1.0.1.125):
    /// включает подробный журнал <c>dbms-backup-debug.log</c> из окна
    /// «Настройки → Логирование». Эквивалент переменной окружения
    /// <c>CM_DEBUG_DBMS=1</c>; применяется без перезапуска через
    /// <see cref="Services.DbmsBackupTrace.ApplySettings"/>.
    /// </summary>
    public bool DbmsBackupDiagnosticsEnabled { get; set; }

    /// <summary>
    /// Подробное логирование создания информационной базы (issue #197): включает журнал
    /// <c>create-infobase-debug.log</c> из окна «Настройки → Логирование». В журнал пишутся
    /// команда <c>CREATEINFOBASE</c> (пароль СУБД маскируется), код возврата, stdout/stderr
    /// и этап операции — чтобы понять, на каком шаге и при какой команде произошёл сбой.
    /// Применяется без перезапуска через <see cref="Services.CreateInfobaseTrace.ApplySettings"/>.
    /// </summary>
    public bool CreateInfobaseVerboseLogging { get; set; }

    /// <summary>
    /// Быстрая TCP-проверка порта кластера перед COM-подключением в общей проверке
    /// доступности клиент-серверных баз (функция 12, цикл 0.3.9.229–0.3.9.233).
    /// По умолчанию ВЫКЛЮЧЕН (консервативно, поведение проверки не меняется); при
    /// включении закрытый порт даёт мгновенное «недоступно» без ожидания длинного
    /// COM-таймаута, а открытый порт — только продолжает COM-проверку (ложных
    /// результатов нет).
    /// </summary>
    public bool AvailabilityTcpPrecheckEnabled { get; set; }

    /// <summary>
    /// Глобальная настройка глубины истории запусков (issue #246): максимальное количество
    /// записей истории запусков, которое запоминается для одной информационной базы. При
    /// превышении этого количества из конца списка удаляются самые старые записи.
    /// По умолчанию — 30 (как было зашито жёстко до версии 0.3.7.34).
    /// </summary>
    public int MaxLaunchHistoryPerBase { get; set; } = 30;

    /// <summary>
    /// Подтверждать выполнение пользовательских действий контекстного меню (функция 7,
    /// цикл 0.3.9.193–0.3.9.199): глобальный переключатель, по умолчанию ВКЛЮЧЕН — действия
    /// выполняют произвольные команды в системном shell. Индивидуально снимается флагом
    /// «Выполнять без подтверждения» у действия (<see cref="CustomAction.RunWithoutConfirm"/>).
    /// UI-флажок в окне настроек добавляется на этапе 0.3.9.197.
    /// </summary>
    public bool ConfirmCustomActions { get; set; } = true;

    /// <summary>
    /// Разрешить правку структуры меню «Утилиты» (issue #374): при включении меню
    /// строится по пользовательской компоновке из файла <c>utilities_menu_layout.json</c>
    /// (порядок, видимость, группировка, иконки), а новые пункты программы попадают
    /// в подменю «Новинки программы». При выключении (по умолчанию) меню строится
    /// по стандартной компоновке — поведение не меняется (обратная совместимость).
    /// </summary>
    public bool UtilitiesMenuEditingEnabled { get; set; }

    /// <summary>
    /// Флаг «настройка правки меню «Утилиты» уже инициализирована» (issue #146).
    /// Нужен, чтобы отличить «пользователь ещё не сохранял этот флаг» от «пользователь
    /// явно выключил правку»: при первом запуске новой версии, если рядом лежит
    /// пользовательская компоновка <c>utilities_menu_layout.json</c>, правка включается
    /// автоматически и флаг сохраняется; после этого явное выключение уважается.
    /// </summary>
    public bool UtilitiesMenuEditingEnabledInitialized { get; set; }

    /// <summary>
    /// Разрешить правку структуры меню трея (issue #62): при включении меню трея
    /// строится по пользовательской компоновке из файла <c>tray_menu_layout.json</c>
    /// (порядок, видимость и стиль блоков «Избранные»/«Недавние»/«Службы» и
    /// пользовательских групп). При выключении (по умолчанию) меню строится
    /// по стандартной компоновке — поведение не меняется (обратная совместимость).
    /// </summary>
    public bool TrayMenuEditingEnabled { get; set; }

    /// <summary>
    /// Разрешить правку структуры контекстного меню базы (issue #56): при включении
    /// контекстное меню строится по пользовательской компоновке из файла
    /// <c>context_menu_layout.json</c> (порядок, видимость, группировка пунктов),
    /// а новые пункты программы попадают в подменю «Новинки программы». При выключении
    /// (по умолчанию) меню строится по стандартной компоновке — поведение не меняется
    /// (обратная совместимость).
    /// </summary>
    public bool ContextMenuEditingEnabled { get; set; }

    /// <summary>
    /// Режим отображения группы «Мои программы» на панели запуска (issue #91):
    /// «List» — вертикальный список кнопок «иконка + подпись» (как родной стартер 1С),
    /// «Icons» — кнопки-иконки в строку с переносом. Пустое/неизвестное значение
    /// (старые профили) трактуется как «List» — см.
    /// <see cref="CustomProgramsViewModes.Normalize"/>.
    /// </summary>
    public string CustomProgramsViewMode { get; set; } = CustomProgramsViewModes.Default;

    /// <summary>
    /// Режим отображения списка информационных баз: «table» (таблица/дерево, по умолчанию)
    /// или «cards» (сетка карточек). Нормализуется через <see cref="Services.BaseListViewModes.Normalize"/>.
    /// </summary>
    public string BaseListViewMode { get; set; } = Services.BaseListViewModes.Default;

    /// <summary>Показывать компактную полосу статуса (мини-дашборд) в главном окне.</summary>
    public bool ShowDashboardStrip { get; set; } = true;

    /// <summary>Показывать цветные значки баз в списке (issue #227).</summary>
    public bool ShowBaseIcons { get; set; } = true;

    /// <summary>
    /// Пользовательские правила сопоставления названия конфигурации (подстроки) со значком и цветом базы (issue #231).
    /// </summary>
    public List<Services.ConfigurationIconRule> ConfigurationIconRules { get; set; } = new();

    /// <summary>
    /// Автоперенос «1С:Стартер» в группу «Мои программы» выполнен (issue #91):
    /// при первом запуске с пустым списком <c>custom_programs.json</c> программа
    /// «1С:Стартер» с путём к родному стартеру добавляется автоматически.
    /// Флаг ставится, только если список уже был непустым или запись создана;
    /// при ненайденном стартере он остаётся снятым, и попытка повторится при
    /// следующем запуске.
    /// </summary>
    public bool CustomProgramsStarterMigrated { get; set; }

    /// <summary>
    /// Общая авторизация для всех ИБ (issue #57): если у базы не задана
    /// собственная (для режима или базы), при запуске подставляются эти
    /// учётные данные. Значения по умолчанию (IsDefault) — авторизация не задана.
    /// Поле остаётся legacy: применяется для обоих режимов при незаданной
    /// раздельной общей авторизации (<see cref="CommonEnterpriseAuth"/> /
    /// <see cref="CommonConfiguratorAuth"/>), сохраняется без изменений.
    /// </summary>
    public InfobaseAuthSettings? CommonAuthorization { get; set; }

    /// <summary>
    /// Раздельная общая авторизация для «1С:Предприятия» (issue #57): применяется
    /// для запусков в режиме Enterprise всех ИБ, у которых не задана собственная
    /// авторизация (для режима или базы). При незаданной (null или IsDefault)
    /// используется прежняя общая авторизация <see cref="CommonAuthorization"/>
    /// (обратная совместимость).
    /// </summary>
    public InfobaseAuthSettings? CommonEnterpriseAuth { get; set; }

    /// <summary>
    /// Раздельная общая авторизация для «Конфигуратора» (issue #57): применяется
    /// для запусков в режиме Configurator всех ИБ, у которых не задана собственная
    /// авторизация (для режима или базы). При незаданной (null или IsDefault)
    /// используется прежняя общая авторизация <see cref="CommonAuthorization"/>
    /// (обратная совместимость).
    /// </summary>
    public InfobaseAuthSettings? CommonConfiguratorAuth { get; set; }

    /// <summary>
    /// Глобальная настройка действия по двойному щелчку на информационной базе
    /// (функция №28 StartManager). Каноническое строковое значение из
    /// <see cref="DoubleClickAction"/>: "Enterprise" (по умолчанию), "Configurator"
    /// или "None". Индивидуальное значение конкретной ИБ (Infobase.DoubleClickAction)
    /// переопределяет эту настройку.
    /// </summary>
    public string DefaultDoubleClickAction { get; set; } = DoubleClickAction.GlobalDefault;

    /// <summary>Режим синхронизации с файлом ibases.v8i.</summary>
    public IbasesSyncMode IbasesSyncMode { get; set; } = IbasesSyncMode.None;

    /// <summary>Путь к файлу ibases.v8i для синхронизации (пусто — стандартный путь).</summary>
    public string IbasesSyncFilePath { get; set; } = string.Empty;

    /// <summary>Момент запуска автоматической синхронизации (по умолчанию — при запуске).</summary>
    public IbasesSyncTrigger IbasesSyncTrigger { get; set; } = IbasesSyncTrigger.OnStartup;

    /// <summary>Интервал автоматической синхронизации в минутах (для режима Interval).</summary>
    public int IbasesSyncIntervalMinutes { get; set; } = 30;

    /// <summary>Время автоматической синхронизации по расписанию в формате "HH:mm" (для режима Schedule).</summary>
    public string IbasesSyncScheduleTime { get; set; } = "09:00";

    /// <summary>
    /// «Сохранять после правки» (issue #269): записывать изменения свойств базы в ibases.v8i
    /// сразу после правки, если режим синхронизации подразумевает сохранение (Export/Both).
    /// Опция доступна только при Export/Both и не влияет на «Момент синхронизации».
    /// </summary>
    public bool IbasesSaveAfterEdit { get; set; } = true;

    /// <summary>
    /// Создавать резервную копию файла ibases.v8i перед синхронизацией (экспортом/записью).
    /// </summary>
    public bool IbasesBackupEnabled { get; set; } = true;

    /// <summary>
    /// Сколько последних резервных копий ibases.v8i хранить (старые удаляются).
    /// </summary>
    public int IbasesBackupKeepCount { get; set; } = 5;

    /// <summary>
    /// Момент последней успешной выгрузки приложения в ibases.v8i (UTC, issue #278).
    /// В двустороннем режиме синхронизации (Both) по этой метке определяется внешнее
    /// изменение файла: если файл менялся позже нашей последней выгрузки (например,
    /// ручное восстановление), сначала выполняется загрузка из файла, затем выгрузка.
    /// По умолчанию default(DateTime) — выгрузка ещё не выполнялась (первый запуск).
    /// </summary>
    public DateTime IbasesLastSyncExportUtc { get; set; }

    /// <summary>Ширина колонки «Название» в списке баз (0 — по умолчанию).</summary>
    public double NameColumnWidth { get; set; }

    /// <summary>Ширина колонки «Версия платформы» в списке баз (0 — по умолчанию).</summary>
    public double VersionColumnWidth { get; set; }

    /// <summary>Ширина колонки «Режим запуска» в списке баз (0 — по умолчанию).</summary>
    public double LaunchModeColumnWidth { get; set; }

    /// <summary>Ширина колонки «Сервер/База» в списке баз (0 — по умолчанию).</summary>
    public double ServerColumnWidth { get; set; }

    /// <summary>Ширина колонки «Последний запуск» в списке баз (0 — по умолчанию).</summary>
    public double LastLaunchColumnWidth { get; set; }

    /// <summary>Показывать колонку-кнопку «Избранное» (★) в списке баз.</summary>
    public bool ShowFavoritesButton { get; set; } = true;

    /// <summary>Показывать колонку-кнопку «Закрепить» (📌) в списке баз.</summary>
    public bool ShowPinnedButton { get; set; } = true;

    /// <summary>Показывать теги баз в списке.</summary>
    public bool ShowTags { get; set; } = true;

    /// <summary>Показывать панель быстрого отбора по тегам над списком баз.</summary>
    public bool ShowTagFilterPanel { get; set; } = true;

    /// <summary>
    /// Разрешить запуск нескольких экземпляров приложения.
    /// false — при повторном запуске активируется уже открытое окно.
    /// </summary>
    public bool AllowMultipleInstances { get; set; }

    /// <summary>
    /// Проверять наличие обновлений приложения при запуске (GitHub Releases).
    /// Устаревший флаг (issue #116): оставлен для совместимости со старыми файлами
    /// настроек и откатом на прежнюю версию, синхронизируется с <see cref="UpdateMode"/>.
    /// </summary>
    public bool CheckForUpdatesOnStartup { get; set; } = true;

    /// <summary>
    /// Автоматически устанавливать новые версии без подтверждения (self-update при запуске).
    /// Устаревший флаг (issue #116): оставлен для совместимости со старыми файлами
    /// настроек и откатом на прежнюю версию, синхронизируется с <see cref="UpdateMode"/>.
    /// </summary>
    public bool AutoUpdateEnabled { get; set; } = true;

    /// <summary>
    /// Режим обновления приложения (issue #116): «обновлять при запуске», «загружать
    /// с предложением установки», «только уведомлять» или «проверять вручную».
    /// Хранится канонической строкой <see cref="AppUpdateModeHelper.ToStringValue"/>;
    /// пустое значение означает «не задано» и мигрирует из устаревших флагов
    /// (см. <see cref="NormalizeUpdateMode"/>).
    /// </summary>
    public string UpdateMode { get; set; } = string.Empty;

    /// <summary>
    /// Желаемый вариант сборки при обновлении: <c>Auto</c> (как текущая сборка),
    /// <c>Full</c> (полная автономная) или <c>Lite</c> (облегчённая, требует .NET 10 Runtime).
    /// Позволяет перейти с полной версии на Lite (и обратно) при очередном обновлении.
    /// </summary>
    public string PreferredUpdateVariant { get; set; } = "Auto";

    /// <summary>
    /// Периодичность фоновой проверки обновлений в минутах (issue #116 п.2, v1.0.1.49):
    /// 0 — проверка только при запуске и вручную (значение по умолчанию); прочие —
    /// период фоновой проверки. Начиная с v1.0.1.54 (issue #116) интервал задаётся
    /// в настройках парой «значение + единица» (см. <see cref="DecomposeUpdateInterval"/> /
    /// <see cref="ComposeUpdateInterval"/>), в файле настроек хранится в минутах —
    /// старые значения (60/360/1440) остаются валидными, миграция не требуется.
    /// Отрицательные значения сбрасываются в 0, слишком большие клампятся
    /// (<see cref="NormalizeUpdateInterval"/>, вызывается при загрузке настроек).
    /// </summary>
    public int UpdateCheckIntervalMinutes { get; set; } = 0;

    /// <summary>
    /// Версия приложения, пропущенная пользователем кнопкой «Пропустить эту версию»
    /// в диалоге обновления (issue #116). Пусто — ничего не пропущено. Пропуск
    /// сам перестаёт действовать, когда выйдет более новая версия (сравнение по
    /// компаратору версий, см. <see cref="Services.GitHubReleaseService.IsNewerThan"/>).
    /// </summary>
    public string SkippedUpdateVersion { get; set; } = string.Empty;

    /// <summary>
    /// Диалог «Что нового» после обновления (v100112, F3): показывать при старте
    /// сводку изменений релиза, если версия приложения изменилась с прошлого запуска.
    /// </summary>
    public bool ShowWhatsNewOnStart { get; set; } = true;

    /// <summary>
    /// Версия приложения, для которой диалог «Что нового» уже показывался
    /// (пустая строка — ещё не показывался ни разу).
    /// </summary>
    public string LastWhatsNewVersion { get; set; } = string.Empty;

    /// <summary>Показывать колонку «Версия платформы» в списке баз.</summary>
    public bool ShowVersionColumn { get; set; } = true;

    /// <summary>Показывать колонку «Конфигурация» (только название) в списке баз.</summary>
    public bool ShowConfigurationColumn { get; set; } = true;

    /// <summary>Ширина колонки «Конфигурация» (0 — по умолчанию).</summary>
    public double ConfigurationColumnWidth { get; set; }

    /// <summary>Показывать колонку «№ релиза» (версия конфигурации) в списке баз.</summary>
    public bool ShowConfigurationVersionColumn { get; set; } = true;

    /// <summary>Ширина колонки «№ релиза» (0 — по умолчанию).</summary>
    public double ConfigurationVersionColumnWidth { get; set; }

    /// <summary>Показывать колонку «Действия» (кнопки запуска/конфигуратора/очистки кеша) в списке баз.</summary>
    public bool ShowActionsColumn { get; set; } = true;

    /// <summary>Ширина колонки «Действия» в списке баз (0 — по умолчанию).</summary>
    public double ActionsColumnWidth { get; set; }

    /// <summary>
    /// «Действия только при наведении» (issue #128): при включении кнопки колонки
    /// «Действия» в строке базы видны только когда курсор над строкой либо когда
    /// у базы запущен Конфигуратор/Предприятие (чип-индикатор запуска остаётся
    /// видимым без наведения, пока процесс работает). По умолчанию выключено —
    /// кнопки отображаются всегда, как раньше.
    /// </summary>
    public bool ActionsHoverOnly { get; set; }

    /// <summary>
    /// «Выводить линии — по горизонтали» (issue #130): рисовать тонкие линии между
    /// строками списка баз. По умолчанию выключено — вид списка не меняется.
    /// Чересстрочное выделение («зебра») по обсуждению issue не включается.
    /// </summary>
    public bool ShowHorizontalGridLines { get; set; }

    /// <summary>
    /// «Выводить линии — по вертикали» (issue #130): рисовать тонкие линии между
    /// столбцами списка баз, включая область заголовка. По умолчанию выключено —
    /// вид списка не меняется.
    /// </summary>
    public bool ShowVerticalGridLines { get; set; }

    /// <summary>
    /// «Фиксировать заголовки групп при прокрутке» (issue #243): закреплять наверху списка
    /// иерархию родительских групп для текущей видимой строки при вертикальной прокрутке.
    /// По умолчанию выключено.
    /// </summary>
    public bool StickyGroupHeaders { get; set; }

    /// <summary>
    /// Минимальная ширина видимой колонки «Действия» (issue #121, v1.0.1.54): под три
    /// круглые кнопки-чипа по 22 px (66) с отступами панелей и разделителя. Раньше
    /// 120 не давали колонке сузиться — «много пустого места ради максимум трёх
    /// иконок». Константа в модели, потому что минимум нужен и WPF-версии, и
    /// Avalonia-версии (общий partial MainViewModel разделён по платформам).
    /// </summary>
    public const double ActionsColumnMinWidth = 80;

    /// <summary>Показывать колонку «Режим запуска» в списке баз.</summary>
    public bool ShowLaunchModeColumn { get; set; } = true;

    /// <summary>Показывать колонку «Сервер/База» в списке баз.</summary>
    public bool ShowServerColumn { get; set; } = true;

    /// <summary>Показывать колонку «Последний запуск» в списке баз.</summary>
    public bool ShowLastLaunchColumn { get; set; } = true;

    /// <summary>Показывать колонку «Размер» (файловые ИБ) в списке баз.</summary>
    public bool ShowSizeColumn { get; set; } = true;

    /// <summary>Ширина колонки «Размер» (0 — по умолчанию).</summary>
    public double SizeColumnWidth { get; set; }

    /// <summary>Показывать колонку «Дата изменений» файла ИБ в списке баз (Этап 13).</summary>
    public bool ShowModifiedColumn { get; set; } = true;

    /// <summary>Ширина колонки «Дата изменений» (0 — по умолчанию).</summary>
    public double ModifiedColumnWidth { get; set; }

    /// <summary>Показывать колонку «Последняя копия» (дата резервной копии) в списке баз (0.3.9.86).</summary>
    public bool ShowLastBackupColumn { get; set; } = true;

    /// <summary>Ширина колонки «Последняя копия» (0 — по умолчанию).</summary>
    public double LastBackupColumnWidth { get; set; }

    /// <summary>
    /// Показывать отдельную колонку номера закладки (1–9) в списке баз (issue #228).
    /// По умолчанию выключено — отображается компактный индикатор на звёздочке.
    /// </summary>
    public bool ShowFavoriteSlotColumn { get; set; }

    /// <summary>Ширина колонки «Закладка» (1–9) в списке баз (0 — по умолчанию 42).</summary>
    public double FavoriteSlotColumnWidth { get; set; } = 42;

    /// <summary>
    /// «Дополнить заголовок программы» (issue #28): при включении к заголовку окна
    /// после названия программы и её версии добавляется строка, собранная из шаблона
    /// <see cref="TitleSuffixTemplate"/>. Заголовок обновляется при запуске приложения
    /// и при изменении настроек.
    /// </summary>
    public bool TitleSuffixEnabled { get; set; }

    /// <summary>
    /// Шаблон дополнения заголовка окна (issue #28). Поддерживаются переменные:
    /// %computer_name%, %user_name%, %user_domain%, %computer_ip%, %display_server%
    /// (x11/wayland на Linux, «windows» на Windows). По умолчанию — имя компьютера.
    /// </summary>
    public string TitleSuffixTemplate { get; set; } = "%computer_name%";

    /// <summary>
    /// Порядок колонок списка баз слева направо (кроме фиксированных колонок
    /// «Название» и «Действия»). Пустой список — порядок по умолчанию
    /// (колонка «Конфигурация» в самом конце).
    /// </summary>
    public List<string> ColumnOrder { get; set; } = new();

    /// <summary>Ширина колонки «База» в окне «Очистка кэша» (0 — растягивается).</summary>
    public double CacheCleanBaseColumnWidth { get; set; }

    /// <summary>Ширина колонки «Программный» в окне «Очистка кэша» (0 — по умолчанию).</summary>
    public double CacheCleanProgramColumnWidth { get; set; }

    /// <summary>Ширина колонки «Пользовательский» в окне «Очистка кэша» (0 — по умолчанию).</summary>
    public double CacheCleanUserColumnWidth { get; set; }

    /// <summary>
    /// Дополнительные корни кеша 1С (issue #109): каталоги, где пользователь хранит кеш
    /// платформы в нестандартном расположении (перенос копированием, junction на уровне
    /// родителя). Очистка и подсчёт размера выполняются дополнительно к штатным корням
    /// платформы и легаси-корням 1Cv82. По умолчанию пусто.
    /// </summary>
    public List<string> AdditionalCacheRoots { get; set; } = new();

    /// <summary>
    /// Скрытые колонки окна «Инспектор процессов 1С» (issue #134): имена членов
    /// перечисления <c>ProcessInspectorColumn</c>. Пустой список — все колонки видимы.
    /// </summary>
    public List<string> ProcessInspectorHiddenColumns { get; set; } = new();

    /// <summary>Сохранённая ширина окна приложения (0 — по умолчанию).</summary>
    public double WindowWidth { get; set; }

    /// <summary>Сохранённая высота окна приложения (0 — по умолчанию).</summary>
    public double WindowHeight { get; set; }

    /// <summary>
    /// Сохранённая ширина окна «Настройки» (issue #71, последний комментарий
    /// RizvanShikhammatov «нельзя ли запоминать размеры этого окна?»; 0 — не задано:
    /// при открытии используется стартовый размер из разметки).
    /// </summary>
    public double SettingsWindowWidth { get; set; }

    /// <summary>Сохранённая высота окна «Настройки» (0 — не задано).</summary>
    public double SettingsWindowHeight { get; set; }

    /// <summary>
    /// Сохранённая ширина окна «Настройка информационной базы» (issue #71;
    /// 0 — не задано).
    /// </summary>
    public double ConnectionSettingsWindowWidth { get; set; }

    /// <summary>Сохранённая высота окна «Настройка информационной базы» (0 — не задано).</summary>
    public double ConnectionSettingsWindowHeight { get; set; }

    /// <summary>Сохранённая позиция окна по горизонтали (0 — по центру экрана).</summary>
    public double WindowLeft { get; set; }

    /// <summary>Сохранённая позиция окна по вертикали (0 — по центру экрана).</summary>
    public double WindowTop { get; set; }

    /// <summary>Состояние окна приложения (Normal, Maximized, Minimized).</summary>
    public string WindowState { get; set; } = string.Empty;

    /// <summary>
    /// Окно «Серверы 1С» было максимизировано при закрытии (issue #3, комментарий 7OH
    /// от 2026-10-17: «запоминать его состояние (Максимизировано или нет)»). Показывается
    /// при повторном открытии окна.
    /// </summary>
    public bool ServerMonitorMaximized { get; set; }

    /// <summary>
    /// Сохранённая ширина окна «Серверы 1С» (issue #217, 217.B). 0 — «не задано»: окно
    /// откроется со стартовым размером из разметки. Позиция окна не сохраняется —
    /// политика приложения (<see cref="Services.WindowSizeStore"/>).
    /// </summary>
    public double ServerMonitorWindowWidth { get; set; }

    /// <summary>
    /// Сохранённая высота окна «Серверы 1С» (issue #217, 217.B). 0 — «не задано».
    /// </summary>
    public double ServerMonitorWindowHeight { get; set; }

    /// <summary>
    /// Переключатель автообновления окна «Серверы 1С» (issue #217, 217.B): сохраняется при
    /// закрытии окна и восстанавливается при открытии. Значение по умолчанию — <c>true</c>,
    /// как у <see cref="ViewModels.ServerMonitorViewModel.IsAutoRefreshEnabled"/> (первый
    /// запуск и легаси-файл без поля не выключают автообновление).
    /// </summary>
    public bool ServerMonitorAutoRefreshEnabled { get; set; } = true;

    /// <summary>
    /// Интервал автообновления окна «Серверы 1С», секунды (issue #217, 217.B). Хранится
    /// значение из набора ComboBox {5,10,15,30,60}. 0/отрицательное — «не задано»:
    /// нормализуется к значению по умолчанию 5 (см. <c>NormalizeForLoad</c>).
    /// </summary>
    public int ServerMonitorAutoRefreshIntervalSeconds { get; set; }

    /// <summary>
    /// Сохранённые ширины колонок вкладок окна «Серверы 1С» (issue #75): ключ — вкладка
    /// (<c>Sessions</c>/<c>Connections</c>/<c>Locks</c>/<c>Processes</c>), значение —
    /// фактические ширины колонок слева направо (0 — колонка не сохранялась, применяется
    /// дефолтный/минимальный размер). Хранится словарём, чтобы вкладки не зависели друг
    /// от друга и добавление новой вкладки не ломало старые конфиги.
    /// </summary>
    public Dictionary<string, double[]> ServerMonitorColumnWidths { get; set; } = new();

    /// <summary>
    /// Показывать стандартный системный заголовок окна (с кнопками закрытия/сворачивания).
    /// Linux/Avalonia: false (по умолчанию) — собственная безрамковая шапка, true —
    /// системная рамка (issue #152). Windows/WPF (issue #183): значение применяется
    /// так же — true — стандартная системная рамка, false — собственная тематизируемая
    /// шапка. Действующее значение на Windows с учётом «настройка ещё не задавалась»
    /// вычисляет <see cref="Themes.SystemTitleBarPolicy.ResolveEffective"/>: по
    /// умолчанию там системная рамка, чтобы внешний вид у существующих пользователей
    /// не менялся.
    /// </summary>
    public bool UseSystemTitleBar { get; set; }

    /// <summary>
    /// Пользователь явно задавал настройку <see cref="UseSystemTitleBar"/> (issue #183).
    /// Нужен, чтобы отличить «не задано» (старые файлы и новые профили) от осознанного
    /// выбора: на Windows при «не задано» действует системная рамка по умолчанию, а
    /// значение <c>false</c> в старых файлах не должно внезапно включать собственную
    /// шапку у всех после обновления.
    /// </summary>
    public bool SystemTitleBarConfigured { get; set; }

    /// <summary>
    /// Запоминать размер, позицию, состояние окна и монитор, на котором оно было
    /// закрыто, и восстанавливать их при следующем запуске.
    /// </summary>
    public bool RememberWindowLayout { get; set; } = true;

    /// <summary>
    /// При закрытии окна сворачивать приложение в системный трей вместо выхода.
    /// </summary>
    public bool CloseToTray { get; set; }

    /// <summary>
    /// Действие после успешного запуска информационной базы или конфигуратора 1С:
    /// "None" (ничего), "Minimize" (просто свернуть), "MinimizeToTray" (свернуть в трей)
    /// или "Close" (закрыть/увести в трей). Хранится строкой для обратной совместимости.
    /// </summary>
    public string AfterLaunchAction { get; set; } = "None";

    /// <summary>Показывать значок приложения в системном трее.</summary>
    public bool ShowTrayIcon { get; set; } = true;

    /// <summary>
    /// Системные уведомления ОС о завершении фоновых операций (функция №4):
    /// резервная копия, задание по расписанию, найденное обновление приложения.
    /// false — все уведомления подавляются (Windows: balloon-tip трея, Linux: notify-send).
    /// </summary>
    public bool ShowSystemNotifications { get; set; } = true;

    /// <summary>
    /// Уведомления о длительных операциях (issue #131): галочка «Уведомлять»,
    /// канал (системные уведомления/Telegram), отдельная группа Telegram,
    /// порог простоя и мониторинг Предприятий/Конфигураторов. Читается
    /// монитором запущенных баз на каждом опросе — применяется без перезапуска.
    /// </summary>
    public LongOperationNotificationsSettings LongOperationNotifications { get; set; } = new();

    /// <summary>
    /// Догоняющее выполнение пропущенных заданий по расписанию при старте (функция №7).
    /// Если компьютер был выключен в плановый момент, при следующем запуске приложение
    /// выполняет задание сразу — один раз, только для свежих пропусков (не старше 7 суток,
    /// см. <see cref="Services.ScheduleCatchUpCalculator.DefaultMaxAge"/>). Не применяется
    /// к обновлению самого приложения. По умолчанию включено.
    /// </summary>
    public bool CatchUpMissedTasks { get; set; } = true;

    /// <summary>
    /// Порог предупреждения «Свободно на диске» в Центре обслуживания (0.3.9.96),
    /// ГБ. Если свободное место на диске файловой базы меньше порога, строка
    /// считается проблемной (фильтр «Только проблемы», подсветка ячейки).
    /// 0 — не предупреждать (колонка показывается, но база за диск не ругается).
    /// </summary>
    public int MaintenanceFreeSpaceWarningGb { get; set; }
        = Workspace1C.Services.DiskFreeSpaceHelper.DefaultWarningGb;

    /// <summary>Горячая клавиша запуска «1С:Предприятие» (например F3). Пусто — не назначена.</summary>
    public string HotkeyEnterprise { get; set; } = "F3";

    /// <summary>Горячая клавиша запуска «Конфигуратор» (например F4).</summary>
    public string HotkeyConfigurator { get; set; } = "F4";

    /// <summary>Горячая клавиша «Избранное» (например F8).</summary>
    public string HotkeyFavorite { get; set; } = "F8";

    /// <summary>Горячая клавиша «Изменить» (например F2).</summary>
    public string HotkeyEdit { get; set; } = "F2";

    /// <summary>Горячая клавиша «Удалить» (например Delete).</summary>
    public string HotkeyDelete { get; set; } = "Delete";

    /// <summary>Горячая клавиша «Очистить кэш».</summary>
    public string HotkeyClearCache { get; set; } = "";

    /// <summary>Горячая клавиша «Добавить базу» (например Insert).</summary>
    public string HotkeyAdd { get; set; } = "Insert";

    /// <summary>Горячая клавиша «Закрепить».</summary>
    public string HotkeyPin { get; set; } = "";

    /// <summary>Горячая клавиша показа вкладки «Все базы». Пусто — не назначена.</summary>
    public string HotkeyShowAll { get; set; } = "";

    /// <summary>Горячая клавиша отбора «Только запущенные» (issue #339). Пусто — не назначена.</summary>
    public string HotkeyShowRunning { get; set; } = "";

    /// <summary>Горячая клавиша показа вкладки «Избранное». Пусто — не назначена.</summary>
    public string HotkeyShowFavorites { get; set; } = "";

    /// <summary>
    /// Горячая клавиша меню закладок (issue #356). По умолчанию Ctrl+B; ранее
    /// сочетание было зашито в коде, и назначение Ctrl+B другому действию
    /// (например, «Показать избранное») молча не работало.
    /// </summary>
    public string HotkeyBookmarksMenu { get; set; } = "Ctrl+B";

    /// <summary>Горячая клавиша показа вкладки «Недавние». Пусто — не назначена.</summary>
    public string HotkeyShowRecent { get; set; } = "";

    /// <summary>Горячая клавиша очистки строки поиска. Пусто — не назначена (issue #160).</summary>
    public string HotkeyClearSearch { get; set; } = "Ctrl+Shift+C";

    /// <summary>Горячая клавиша сброса фильтра по тегам. Пусто — не назначена (issue #160).</summary>
    public string HotkeyClearTags { get; set; } = "Ctrl+Shift+T";

    /// <summary>Горячая клавиша переключения подробностей правой панели информации (issue #172). Пусто — не назначена.</summary>
    public string HotkeyRightPanelDetails { get; set; } = "Ctrl+D";

    /// <summary>Горячая клавиша «Найти в списке» — переход к базе в общем списке (issue #285). По умолчанию Ctrl+T.</summary>
    public string HotkeyFindInList { get; set; } = "Ctrl+T";

    /// <summary>Горячая клавиша «Командная палитра» (быстрый поиск баз и команд). По умолчанию Ctrl+K.</summary>
    public string HotkeyCommandPalette { get; set; } = "Ctrl+K";

    /// <summary>
    /// Глобальная горячая клавиша «показать главное окно» (issue #82): работает независимо
    /// от фокуса — из трея, свёрнутого или находящегося на заднем плане окна. По умолчанию
    /// Ctrl+Alt+W (как у Start Manager); пусто — глобальная клавиша не назначена.
    /// Регистрируется платформенной реализацией <see cref="Workspace1C.Services.IGlobalHotkeyService"/>
    /// (RegisterHotKey на Windows, X11-GrabKey на Linux).
    /// </summary>
    public string GlobalShowWindowHotkey { get; set; } = "Ctrl+Alt+W";

    /// <summary>Горячая клавиша «Смена пользователя» (issue #200). Пусто — не назначена.</summary>
    public string HotkeySwitchUser { get; set; } = "";

    /// <summary>
    /// Горячая клавиша «Собрать диагностику» (issue #99, v1.0.1.23): запуск сбора ZIP
    /// диагностики из главного окна (тот же сбор, что пункт «Утилиты» → «Информация»).
    /// По умолчанию ПУСТО — не назначена (решение 7OH: «можно не ставить ничего по
    /// умолчанию»).
    /// </summary>
    public string HotkeyCollectDiagnostics { get; set; } = "";

    /// <summary>
    /// Поле сортировки списка баз: Name (по умолчанию), LastLaunchDate, SortOrder.
    /// </summary>
    public string SortField { get; set; } = "Name";

    /// <summary>Направление сортировки: true — по возрастанию, false — по убыванию.</summary>
    public bool SortAscending { get; set; } = true;

    /// <summary>
    /// Идентификатор последней выбранной информационной базы (восстанавливается при запуске).
    /// Пусто — база не была выбрана.
    /// </summary>
    public string LastSelectedInfobaseId { get; set; } = string.Empty;

    /// <summary>
    /// Полный путь последней выбранной группы (восстанавливается при запуске).
    /// Пусто — группа не была выбрана.
    /// </summary>
    public string LastSelectedGroupPath { get; set; } = string.Empty;

    /// <summary>
    /// Секция списка, в которой пользователь выделил последнюю базу (issue #187):
    /// <c>Pinned</c> — копия в узле «Закреплённые», <c>Home</c> — строка в физической
    /// группе («Все базы», «Без группы»). Пусто — автоопределение: поведение прежних
    /// версий (приоритет «Закреплённых») и обратная совместимость старых settings.json.
    /// </summary>
    public string LastSelectionScope { get; set; } = string.Empty;

    /// <summary>
    /// Упорядоченный список идентификаторов избранных баз для горячих клавиш Alt+1…Alt+9.
    /// Индекс 0 → Alt+1, индекс 1 → Alt+2 и т.д. (максимум 9).
    /// </summary>
    public List<string> FavoriteHotkeyIds { get; set; } = new();

    /// <summary>
    /// Показывать подробности в правой панели (имя, подключение, теги).
    /// false — компактный режим: только кнопки действий.
    /// </summary>
    public bool ShowRightPanelDetails { get; set; } = true;

    /// <summary>
    /// Показывать блок «Текущая сессия» (режим клиента и разрядность) в правой панели.
    /// Работает и в полном, и в компактном режиме панели.
    /// </summary>
    public bool ShowSessionLaunchPanel { get; set; } = true;

    /// <summary>
    /// УСТАРЕЛО (issue #156): сохранённый режим клиента «текущей сессии»
    /// (Auto / Ordinary / Thick / Thin). Поле оставлено только для обратной
    /// совместимости чтения старых <c>settings.json</c>: при загрузке значение
    /// игнорируется (всегда «Авто»), при сохранении больше не записывается —
    /// «Текущая сессия» разовая и не переживает перезапуск (S4).
    /// </summary>
    public string SessionClientMode { get; set; } = "Auto";

    /// <summary>
    /// УСТАРЕЛО (issue #156): сохранённая разрядность «текущей сессии»
    /// (Auto / X86 / X64). Поле оставлено только для обратной совместимости
    /// чтения старых <c>settings.json</c>: при загрузке игнорируется (всегда
    /// «Авто»), при сохранении больше не записывается (S4).
    /// </summary>
    public string SessionArchitecture { get; set; } = "Auto";

    /// <summary>
    /// Режим глобальной «Разрядности по умолчанию»: "X86" — всегда 32-бит,
    /// "X64" — всегда 64-бит, либо "Priority" («Использовать приоритет базы») —
    /// брать явную настройку разрядности информационной базы (вкладка «Разрядность»).
    /// Используется при запуске, когда у базы не задана собственная разрядность.
    /// </summary>
    public string DefaultArchitecture { get; set; } = "X64";

    /// <summary>
    /// Каталоги шаблонов конфигураций (как в стартере 1С).
    /// Пустой список — использовать пути, настроенные в 1С / по умолчанию.
    /// </summary>
    public List<string> TemplateCatalogPaths { get; set; } = new();

    /// <summary>
    /// При Esc сворачивать главное окно в трей (нужен включённый значок в трее).
    /// </summary>
    public bool EscapeToTray { get; set; } = true;

    /// <summary>В нижней панели показывать путь / строку подключения.</summary>
    public bool StatusShowConnectionPath { get; set; } = true;

    /// <summary>В нижней панели показывать разрядность (32/64).</summary>
    public bool StatusShowArchitecture { get; set; } = true;

    /// <summary>В нижней панели показывать режим запуска.</summary>
    public bool StatusShowLaunchMode { get; set; } = true;

    /// <summary>В нижней панели показывать порт сервера.</summary>
    public bool StatusShowPort { get; set; } = true;

    /// <summary>В нижней панели показывать версию платформы.</summary>
    public bool StatusShowPlatformVersion { get; set; } = true;

    /// <summary>В нижней панели показывать тип клиента.</summary>
    public bool StatusShowClientType { get; set; }

    /// <summary>В нижней панели показывать тип подключения.</summary>
    public bool StatusShowConnectionType { get; set; }

    /// <summary>В нижней панели показывать имя пользователя подключения.</summary>
    public bool StatusShowUser { get; set; }

    /// <summary>В нижней панели показывать ID информационной базы.</summary>
    public bool StatusShowId { get; set; }

    /// <summary>
    /// Добавлять дату-время к имени файла при выгрузке (экспорт списка баз в JSON,
    /// выгрузка ИБ в .dt, выгрузка конфигурации в .cf). По умолчанию — включено.
    /// </summary>
    public bool AddTimestampToExportFileName { get; set; } = true;

    /// <summary>
    /// Шаблон (формат) отметки даты и времени для имени файла при выгрузке.
    /// По умолчанию — «yyyyMMdd_HHmmss» (например «20260819_074312»).
    /// Применяется только когда <see cref="AddTimestampToExportFileName"/> включён.
    /// </summary>
    public string ExportTimestampFormat { get; set; } = "yyyyMMdd_HHmmss";

    /// <summary>
    /// Шаблон имени файла массовой выгрузки в DT/CF «Для выделенных…» (issue #92):
    /// токены {Имя} и {Дата}. По умолчанию — «{Имя}_{Дата}».
    /// </summary>
    // v100114 (issue #92): пример даты виден сразу — значение по умолчанию единое
    // с шаблоном окна массовой выгрузки (BatchOperationsService.DefaultDumpTemplate).
    public string BatchDumpTemplate { get; set; } = Workspace1C.Services.BatchOperationsService.DefaultDumpTemplate;

    /// <summary>Каталог назначения массовой выгрузки в DT/CF (issue #92); пусто — не задан.</summary>
    public string BatchDumpDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Вид последней массовой выгрузки (issue #92): «DT» или «CF»;
    /// пусто/«DT» — выгрузка в .dt.
    /// </summary>
    public string BatchDumpKind { get; set; } = "DT";

    /// <summary>
    /// Движок массовой выгрузки DT/CF (issue #92, v1.0.1.28): «Ibcmd» (по умолчанию)
    /// или «Designer» (Конфигуратор — не требует пароля СУБД). Разбор —
    /// <see cref="Workspace1C.Services.BatchOperationsService.ParseDumpEngine"/>.
    /// </summary>
    public string BatchDumpEngine { get; set; } = "Ibcmd";

    /// <summary>
    /// Опция «Перед операцией» массовых операций (issue #92, v1.0.1.21, пожелание
    /// aepkugesi): завершать сеансы пользователей перед выгрузкой/загрузкой.
    /// </summary>
    public bool BatchOpsTerminateSessions { get; set; }

    /// <summary>Опция «Перед операцией»: устанавливать блокировку начала сеансов
    /// (после операции снимается автоматически). Код разрешения в настройках
    /// НЕ сохраняется — секретоподобное значение, только в памяти сессии.</summary>
    public bool BatchOpsDenyNewSessions { get; set; }

    /// <summary>Опция «Перед операцией»: блокировать регламентные задания
    /// (после операции снимается автоматически).</summary>
    public bool BatchOpsDenyScheduledJobs { get; set; }

    /// <summary>
    /// Файл .cf последней массовой загрузки конфигурации через Конфигуратор
    /// (issue #106); пусто — не задан.
    /// </summary>
    public string BatchLoadCfPath { get; set; } = string.Empty;

    /// <summary>Опция «Выгрузить базу в .dt перед загрузкой» массовой загрузки cf
    /// через Конфигуратор (issue #106). Каталог и шаблон .dt-файла — общие с
    /// массовой выгрузкой (<see cref="BatchDumpDirectory"/>/<see cref="BatchDumpTemplate"/>).</summary>
    public bool BatchLoadCfDumpDt { get; set; }

    /// <summary>Источник обновления в массовом окне (issue #85, v1.0.1.43):
    /// «CfFile» — файл поставки .cf (issue #106), «Repository» — хранилище
    /// конфигурации базы. Разбор — <see cref="Workspace1C.Services.MassLoadCfSource"/>.</summary>
    public string BatchLoadCfSource { get; set; } = "CfFile";

    /// <summary>Опция «Запустить Предприятие монопольно (/M) после успешного
    /// обновления» (issue #85, v1.0.1.43).</summary>
    public bool BatchLoadCfMonopol { get; set; }

    /// <summary>
    /// Общий тип СУБД по умолчанию (issue #106, v1.0.1.73): «PostgreSQL», «MsSql»
    /// или пусто — «не задан». Используется как fallback для профиля резервных копий
    /// СУБД и других мест, где тип СУБД подставляется по умолчанию. Сохранённый профиль
    /// базы и данные кластера rac приоритетнее. Разбор/запись — <see cref="Workspace1C.Services.DbmsDefaults"/>;
    /// старые файлы без поля читаются как «не задан» (тип не подставляется).
    /// </summary>
    public string DefaultDbmsKind { get; set; } = string.Empty;

    /// <summary>
    /// Семейство шрифта интерфейса. По умолчанию — платформенный шрифт
    /// (Windows: Segoe UI, Linux: Inter/Noto/DejaVu, macOS: SF Pro Text).
    /// Пустое значение при загрузке заменяется платформенным, а не «Segoe UI».
    /// </summary>
    public string FontFamily { get; set; } = Workspace1C.Themes.ThemeManager.DefaultFontFamily;

    /// <summary>Размер шрифта интерфейса (в логических единицах WPF, по умолчанию 13).</summary>
    public double FontSize { get; set; } = 13;

    /// <summary>Начертание шрифта интерфейса: «Normal» или «Bold».</summary>
    public string FontWeight { get; set; } = "Normal";

    /// <summary>Стиль шрифта интерфейса: «Normal» или «Italic».</summary>
    public string FontStyle { get; set; } = "Normal";

    /// <summary>
    /// Компактный режим интерфейса: уменьшает размеры иконок, шрифтов, отступов и
    /// расстояний между элементами, убирая лишнее пустое пространство.
    /// </summary>
    public bool CompactMode { get; set; }

    /// <summary>
    /// Индивидуальные настройки шрифта для отдельных областей интерфейса
    /// (список баз, заголовки, правая панель, строка состояния, вкладки, кнопки, поля ввода).
    /// Ключи — из <see cref="Themes.ThemeManager.FontDefault"/>, <see cref="Themes.ThemeManager.FontList"/> и т.д.
    /// </summary>
    public Dictionary<string, ElementFontSettings> ElementFonts { get; set; } = new();

    /// <summary>
    /// Каталог резервного копирования «профиля» приложения: сюда сохраняются настройки,
    /// список баз (включая пользователей и пароли запуска), группы и файл ibases.v8i.
    /// Пусто — резервное копирование не настроено. После переустановки системы достаточно
    /// указать этот каталог, чтобы восстановить привычное состояние приложения.
    /// </summary>
    public string ProfileBackupDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Восстанавливать профиль из каталога <see cref="ProfileBackupDirectory"/> при каждом
    /// запуске приложения. Включается после переустановки системы, чтобы сразу получить
    /// привычно настроенное приложение без ручных действий.
    /// </summary>
    public bool ProfileRestoreOnStartup { get; set; }

    /// <summary>
    /// Кеш размеров файловых ИБ (ключ — нормализованный путь в верхнем регистре,
    /// значение — размер и время последней записи). Используется при запуске, чтобы
    /// не сканировать диски заново для каждой файловой базы при большом списке
    /// (<see cref="Workspace1C.ViewModels.MainViewModel"/>.
    /// </summary>
    public Dictionary<string, FileSizeCacheEntry> FileSizeCache { get; set; } = new();

    /// <summary>
    /// Глубина истории размеров баз по дням (п.7 «История размеров баз и прогноз диска»,
    /// 1.0.0.89): сколько дневных снимков <c>size_history.json</c> хранить. 0 или меньше —
    /// значение по умолчанию (365 дней).
    /// </summary>
    public int SizeHistoryMaxDays { get; set; }

    /// <summary>
    /// Пользовательские типовые конфигурации 1С для проверки обновлений (функции №21/№22).
    /// Дополняются предопределённым набором <c>Services.BuiltInConfigTypes</c> при показе.
    /// </summary>
    public List<OneCConfigType> CustomConfigTypes { get; set; } = new();

    /// <summary>Горячая клавиша «Проверить обновления» для выбранной ИБ (по умолчанию F9).</summary>
    public string HotkeyCheckUpdate { get; set; } = "F9";

    /// <summary>Горячая клавиша окна «Актуальные релизы» (по умолчанию Alt+F9).</summary>
    public string HotkeyActualReleases { get; set; } = "Alt+F9";

    /// <summary>Горячая клавиша окна «Обновление платформы 1С» (по умолчанию Ctrl+F9, функция 9).</summary>
    public string HotkeyPlatformUpdate { get; set; } = "Ctrl+F9";

    /// <summary>
    /// Устаревшее поле для обратной совместимости: логин учётной записи сайта 1С (HTTP Basic Auth)
    /// при проверке обновлений конфигураций. С версии 0.3.9.247 (issue #333) учётные данные живут
    /// в справочнике <c>its_accounts.json</c> (<see cref="Workspace1C.Services.ItsAccountsStore"/>);
    /// это поле читается только для однократной миграции в запись «Основная» (в новые файлы не
    /// записывается).
    /// </summary>
    public string UpdatesLogin { get; set; } = "";

    /// <summary>
    /// Устаревшее поле для обратной совместимости: пароль учётной записи сайта 1С (HTTP Basic Auth)
    /// при проверке обновлений конфигураций. С версии 0.3.9.247 (issue #333) учётные данные живут
    /// в справочнике <c>its_accounts.json</c>; поле читается только для однократной миграции.
    /// </summary>
    public string UpdatesPassword { get; set; } = "";

    /// <summary>
    /// Идентификатор выбранной учётной записи ИТС из справочника <c>its_accounts.json</c>
    /// (issue #333). Пусто — для запросов к сайту 1С используется «Основная» запись справочника.
    /// Старые поля <see cref="UpdatesLogin"/>/<see cref="UpdatesPassword"/> в новом коде не читаются.
    /// </summary>
    public string ItsAccountId { get; set; } = "";

    /// <summary>
    /// Папка последнего сохранения цепочки обновлений (issue #352.2): запоминается после
    /// успешного выбора каталога в окне «Проверка обновлений» и предлагается следующим
    /// диалогом (и видна над таблицей цепочки). Пусто — папка ещё не выбиралась.
    /// </summary>
    public string UpdateChainFolder { get; set; } = "";

    /// <summary>
    /// Папка последнего сохранения одиночного дистрибутива обновления (issue #352, 0.3.12.6):
    /// запоминается после выбора каталога при «Скачать» и предлагается следующим диалогом.
    /// Раздельна с <see cref="UpdateChainFolder"/> — «что для полной версии, что для цепочки»
    /// (как у скачивания платформы). Пусто — папка ещё не выбиралась.
    /// </summary>
    public string UpdateDistributionFolder { get; set; } = "";

    /// <summary>Горячая клавиша «Выполнить сценарий резервирования» для выбранной ИБ (по умолчанию Ctrl+Shift+F5).</summary>
    public string HotkeyRunBackup { get; set; } = "Ctrl+Shift+F5";

    /// <summary>Горячая клавиша окна «Список выгрузок» (по умолчанию Ctrl+Shift+F7).</summary>
    public string HotkeyExportsList { get; set; } = "Ctrl+Shift+F7";

    /// <summary>Горячая клавиша «Блокировка сеансов ИБ» (функция №20, по умолчанию Ctrl+Alt+L).</summary>
    public string HotkeySessionLock { get; set; } = "Ctrl+Alt+L";

    /// <summary>Горячая клавиша «Временная блокировка приложения паролем» (функция №19, по умолчанию не задана).</summary>
    public string HotkeyLockApp { get; set; } = "";

    /// <summary>
    /// Горячая клавиша «Проверка целостности файловой ИБ (chdbfl)» (функция №29,
    /// по умолчанию Ctrl+Alt+Q).
    /// </summary>
    public string HotkeyCheckIntegrity { get; set; } = "Ctrl+Alt+Q";

    /// <summary>
    /// Горячая клавиша «Серверы 1С» / «Консоль администрирования серверов» (Этап 6,
    /// по умолчанию Ctrl+Alt+S). Хоткей передан встроенному монитору серверов
    /// (0.3.9.124), внешняя оснастка осталась пунктом «(внешняя)» без хоткея.
    /// </summary>
    public string HotkeyServerConsole { get; set; } = "Ctrl+Alt+S";

    /// <summary>
    /// Горячая клавиша открытия окна «Инспектор процессов 1С» (issue #134,
    /// доработка ArtyoZ, по умолчанию Ctrl+Alt+I). Настраивается в
    /// «Настройки → Клавиши».
    /// </summary>
    public string HotkeyProcessInspector { get; set; } = "Ctrl+Alt+I";

    /// <summary>
    /// Выбранная версия платформы для внешней консоли администрирования серверов
    /// (issue #135), формат варианта «8.3.27.1688 (64)». Пусто — новейшая установленная
    /// версия, в каталоге bin которой есть оснастка 1CV8Servers.msc.
    /// </summary>
    public string ServerConsolePlatformVersion { get; set; } = "";

    /// <summary>
    /// Горячая клавиша «Управление службами» (issue #11, по умолчанию Ctrl+Shift+S).
    /// Настраивается в «Настройки → Клавиши».
    /// </summary>
    public string HotkeyServices { get; set; } = "Ctrl+Shift+S";

    /// <summary>
    /// Горячая клавиша «Меню служб» (issue #11, пункт 6 комментария 7OH): показывает
    /// подменю служб у курсора (как меню закладок по Ctrl+B). По умолчанию
    /// Ctrl+Shift+Alt+S. Настраивается в «Настройки → Клавиши».
    /// </summary>
    public string HotkeyServicesMenu { get; set; } = "Ctrl+Shift+Alt+S";

    // ===================== Встроенный монитор серверов 1С (0.3.9.124) =====================
    // Адрес/порт/логин администратора кластера сохраняются как обычные настройки
    // интерфейса. Пароль НЕ сохраняется (решение планирования, раздел 5 плана
    // 0.3.9.123–126): rac требует открытый пароль (--password), PBKDF2-хэш необратим;
    // пароль живёт только в памяти окна (PasswordBox) и вводится при каждом открытии.

    /// <summary>Адрес сервера 1С для встроенного монитора (по умолчанию localhost).</summary>
    public string RacServerAddress { get; set; } = "";

    /// <summary>Порт агента сервера 1С (ragent) для встроенного монитора (по умолчанию 1540; RAS — 1545).</summary>
    public int RacServerPort { get; set; } = 1540;

    /// <summary>Логин администратора кластера для встроенного монитора (пустая строка — без аутентификации).</summary>
    public string RacUserName { get; set; } = "";

    /// <summary>Горячая клавиша увеличения масштаба строк списка (issue #303, по умолчанию Ctrl++).</summary>
    public string HotkeyZoomIn { get; set; } = "Ctrl+OemPlus";

    /// <summary>Горячая клавиша уменьшения масштаба строк списка (issue #303, по умолчанию Ctrl+-).</summary>
    public string HotkeyZoomOut { get; set; } = "Ctrl+OemMinus";

    /// <summary>Горячая клавиша сброса масштаба строк списка (issue #303, по умолчанию Ctrl+0).</summary>
    public string HotkeyZoomReset { get; set; } = "Ctrl+D0";

    /// <summary>
    /// Масштаб строк списка баз (issue #303): 1.0 — обычный размер, допустимо 0.5–3.0.
    /// Меняется Ctrl+колесом мыши над списком и горячими клавишами; сохраняется между
    /// запусками. Значение при загрузке ограничивается вью-моделью.
    /// </summary>
    public double ListZoomFactor { get; set; } = 1.0;

    /// <summary>Пароль временной блокировки приложения (функция №19) в виде PBKDF2-хэша.</summary>
    public string AppLockPasswordHash { get; set; } = "";

    /// <summary>
    /// Приложение заблокировано (функция №19, issue #294): состояние сохраняется,
    /// чтобы блокировка пережила закрытие из трея и перезапуск приложения. При
    /// запуске с этим флагом окно открывается заблокированным с запросом пароля;
    /// снимается только вводом верного пароля.
    /// </summary>
    public bool AppLockActive { get; set; }

    /// <summary>Путь к исполняемому файлу внешнего архиватора RAR (winrar.exe/rar), если он не найден в PATH.</summary>
    public string RarExecutablePath { get; set; } = "";

    /// <summary>
    /// Интеграция с проводником Windows (функция №12 дорожной карты): регистрация
    /// ассоциации <c>.1CD</c> и команд контекстного меню «Зарегистрировать в списке баз» /
    /// «Запустить 1С:Предприятие» / «Запустить Конфигуратор». На Linux не применяется
    /// (функция недоступна — пункт настройки скрыт/заблокирован).
    /// </summary>
    public bool ExplorerIntegrationEnabled { get; set; }

    /// <summary>
    /// Автозапуск при старте ОС (функция №31 StartManager). На Windows — ключ реестра
    /// <c>HKCU\...\Run</c>; на Linux — файл автозапуска десктоп-окружения
    /// (<c>~/.config/autostart/*.desktop</c>).
    /// </summary>
    public bool AutoStartEnabled { get; set; }

    /// <summary>
    /// «Сворачивать после запуска» (issue #198): при старте приложения главное окно
    /// не показывается на переднем плане, а уводится в системный трей (или сворачивается
    /// в панель задач, если трей недоступен). Удобно вместе с <see cref="AutoStartEnabled"/>.
    /// По умолчанию выключено; старые файлы настроек без поля читаются как <c>false</c>.
    /// </summary>
    public bool MinimizeOnStartup { get; set; }

    /// <summary>
    /// Горячая клавиша сохранения копии экрана (функция №30 StartManager).
    /// По умолчанию <c>Ctrl+F12</c>. Пусто — не назначена.
    /// </summary>
    public string ScreenshotHotkey { get; set; } = "Ctrl+F12";

    /// <summary>
    /// Каталог сохранения копий экрана (функция №30 StartManager). Пусто — каталог
    /// «Изображения» по умолчанию.
    /// </summary>
    public string ScreenshotSaveDirectory { get; set; } = "";

    /// <summary>
    /// Каталог сохранения дистрибутивов платформы 1С для окна «Скачивание версии платформы»
    /// (issue #330). Пусто — каталог «Загрузки/1CPlatform» по умолчанию.
    /// </summary>
    public string PlatformDownloadDirectory { get; set; } = "";

    /// <summary>
    /// Учитывать тестовые (предрелизные) сборки платформы 1С (issue #364): общая опция
    /// для окон «Обновление платформы 1С» и «Скачивание версии платформы 1С».
    /// По умолчанию выключена — видны только релизные версии. При включении тестовые
    /// сборки появляются в списке с явной пометкой и никогда не предлагаются как
    /// обязательное обновление для установленной релизной версии.
    /// </summary>
    public bool PlatformIncludeTestVersions { get; set; }

    /// <summary>
    /// Окно «Скачивание версии платформы 1С»: фильтровать список файлов по разрядности
    /// x64/x86 (issue #167). По умолчанию выключено — с 1.0.1.127 показываются файлы
    /// обеих разрядностей, а разделы уже фильтруются по разрядности. Значение
    /// запоминается между сессиями.
    /// </summary>
    public bool PlatformDownloadFilterByArchitecture { get; set; }

    /// <summary>
    /// Окно «Скачивание версии платформы 1С»: последняя выбранная разрядность
    /// (<c>true</c> — x64, <c>false</c> — x86; issue #167, 1.0.1.128). <c>null</c> —
    /// значение ещё не задавалось, используется разрядность текущей ОС. Значение
    /// запоминается между сессиями (в 1.0.1.127 сохранялась только галочка).
    /// </summary>
    public bool? PlatformDownloadIs64Bit { get; set; }

    /// <summary>
    /// Окно «Скачивание версии платформы 1С»: фильтровать список файлов по выбранному
    /// разделу страницы загрузок (issue #167). По умолчанию включено; запоминается
    /// между сессиями.
    /// </summary>
    public bool PlatformDownloadFilterBySection { get; set; } = true;

    /// <summary>
    /// Последний выбранный раздел страницы загрузок в окне «Скачивание версии платформы»
    /// (issue #167). Пусто — раздел не выбран (или на странице нет разделов).
    /// </summary>
    public string PlatformDownloadSelectedSection { get; set; } = "";

    /// <summary>
    /// Последний выбранный тип дистрибутива в окне «Скачивание версии платформы»
    /// (issue #167): каноническое имя <c>PlatformDownloadType</c> («Auto», «Client», …).
    /// Пусто/неизвестное — «Auto».
    /// </summary>
    public string PlatformDownloadType { get; set; } = "Auto";

    /// <summary>Дополнительные каталоги, сканируемые «Списком выгрузок» наряду с каталогами сценариев.</summary>
    public List<string> BackupTargetDirectories { get; set; } = new();

    /// <summary>
    /// Режим функциональности приложения (Этап 10 дорожной карты StartManager):
    /// «Пользователь» / «Специалист» / «Разработчик». Хранится канонической строкой
    /// <see cref="FunctionalModes"/> (не зависит от локали). В режиме «Пользователь»
    /// системное меню (редактирование/удаление баз, выгрузки, администрирование) скрыто.
    /// По умолчанию — «Специалист».
    /// </summary>
    public string FunctionalMode { get; set; } = Models.FunctionalModes.Default;

    /// <summary>
    /// Параметры по умолчанию для запуска 1С из файла <c>1CLaunch.cfg</c> (Этап 10):
    /// значения ключей <c>configpath</c>/<c>configdir</c>/<c>appmode</c>/<c>selectmodeoff</c>,
    /// считанные при последнем запуске. Используются как начальные значения в окне
    /// «Параметры» и лаунчером, если не переопределены командной строкой/параметрами базы.
    /// Пустой объект — файл не найден или не содержит настроек.
    /// </summary>
    public LaunchConfigDefaults LaunchConfigDefaults { get; set; } = new();

    /// <summary>
    /// Кеш последних результатов проверки обновлений по коду конфигурации (необязательно,
    /// заполняется сервисом проверки для быстрого отображения предыдущего результата).
    /// </summary>
    public Dictionary<string, ConfigUpdateCheckResult> UpdateCheckCache { get; set; } = new();

    /// <summary>
    /// Приводит выбор темы к актуальному виду (миграция старых настроек):
    /// если <see cref="FullTheme"/> пуст, а устаревшее поле <see cref="Theme"/>
    /// равно "Light"/"Dark" — заполняет <see cref="FullTheme"/> значениями
    /// "light"/"dark". Пустой выбор темы трактуется как светлая тема по умолчанию.
    /// Возвращает итоговый идентификатор полноценной темы.
    /// </summary>
    public string NormalizeThemeSelection()
    {
        if (string.IsNullOrWhiteSpace(FullTheme))
        {
            FullTheme = string.Equals(Theme, "Dark", StringComparison.OrdinalIgnoreCase)
                ? "dark"
                : "light";
        }
        return FullTheme;
    }

    /// <summary>
    /// Приводит выбор режима списка к актуальному виду (миграция старых настроек, issue #52):
    /// если <see cref="ListMode"/> пуст — выводит его из устаревших флагов
    /// <see cref="ShowRunningOnly"/>/<see cref="ShowFavoritesOnly"/> (приоритет «Запущенные»,
    /// затем «Избранное», иначе «Все базы»). Неизвестные значения заменяются на «Все базы».
    /// Возвращает итоговую каноническую строку режима.
    /// </summary>
    public string NormalizeListMode()
    {
        if (string.IsNullOrWhiteSpace(ListMode))
        {
            ListMode = ShowRunningOnly
                ? ListViewModes.Running
                : ShowFavoritesOnly ? ListViewModes.Favorites : ListViewModes.All;
        }
        else
        {
            ListMode = ListViewModes.Normalize(ListMode);
        }
        return ListMode;
    }

    /// <summary>
    /// Возвращает текущий режим обновления (issue #116) из <see cref="UpdateMode"/>;
    /// пустое/неизвестное значение трактуется как режим по умолчанию
    /// (<see cref="AppUpdateModeHelper.Default"/>).
    /// </summary>
    public AppUpdateMode GetUpdateMode() => AppUpdateModeHelper.Parse(UpdateMode);

    /// <summary>
    /// Устанавливает режим обновления (issue #116) и синхронизирует устаревшие флаги
    /// <see cref="CheckForUpdatesOnStartup"/>/<see cref="AutoUpdateEnabled"/> через
    /// <see cref="ApplyLegacyUpdateFlags"/>, чтобы старые версии приложения и старый
    /// код чтения настроек продолжали корректно работать.
    /// </summary>
    public void SetUpdateMode(AppUpdateMode mode)
    {
        UpdateMode = AppUpdateModeHelper.ToStringValue(mode);
        ApplyLegacyUpdateFlags();
    }

    /// <summary>
    /// Обратная синхронизация устаревших флагов из режима (issue #116):
    /// <c>AutoUpdateEnabled</c> = только «обновлять при запуске»;
    /// <c>CheckForUpdatesOnStartup</c> = всё, кроме «проверять вручную».
    /// </summary>
    public void ApplyLegacyUpdateFlags()
    {
        var (check, auto) = AppUpdateModeHelper.ToLegacyFlags(GetUpdateMode());
        CheckForUpdatesOnStartup = check;
        AutoUpdateEnabled = auto;
    }

    /// <summary>
    /// Нормализует режим обновления после загрузки файла настроек (issue #116):
    /// пустое значение мигрирует из устаревших флагов
    /// <see cref="CheckForUpdatesOnStartup"/>/<see cref="AutoUpdateEnabled"/>
    /// (у выключивших автообновление режим НЕ становится «обновлять при запуске»),
    /// затем устаревшие флаги синхронизируются обратно с итоговым режимом.
    /// Возвращает итоговый режим.
    /// </summary>
    public AppUpdateMode NormalizeUpdateMode()
    {
        if (string.IsNullOrWhiteSpace(UpdateMode))
        {
            // Миграция: старый файл настроек без поля UpdateMode.
            UpdateMode = AppUpdateModeHelper.ToStringValue(
                AppUpdateModeHelper.MigrateFromLegacyFlags(CheckForUpdatesOnStartup, AutoUpdateEnabled));
        }
        else
        {
            // Приводим к канонической строке (устойчивость к опечаткам в JSON).
            UpdateMode = AppUpdateModeHelper.ToStringValue(AppUpdateModeHelper.Parse(UpdateMode));
        }
        ApplyLegacyUpdateFlags();
        return GetUpdateMode();
    }

    /// <summary>
    /// Приводит настройки, загруженные из файла, к безопасному состоянию (issue #64).
    /// В легаси-файлах, созданных более ранними версиями приложения, поля-коллекции
    /// могли отсутствовать либо явно содержать <c>null</c>. Десериализация в таком случае
    /// перезаписывает инициализированные значения по умолчанию на <c>null</c>, а потребители
    /// настроек (конструктор <see cref="Workspace1C.ViewModels.MainViewModel"/>
    /// и его Avalonia-версия) итерируют эти коллекции без проверки — это вызывало
    /// <c>NullReferenceException</c> при старте поверх старых конфигов и «зависание»
    /// (процесс запущен, но главное окно не появляется).
    /// </summary>
    public void NormalizeForLoad()
    {
        // Восстанавливаем непустые коллекции, которые могли прийти как null.
        CollapsedGroups ??= new List<string>();
        CollapsedServiceGroups ??= new List<string>();
        InstalledPlatformVersions ??= new List<string>();
        AdditionalPlatformSearchPaths ??= new List<string>();
        ColumnOrder ??= new List<string>();
        FavoriteHotkeyIds ??= new List<string>();
        TemplateCatalogPaths ??= new List<string>();
        // issue #134: скрытые колонки «Инспектора процессов 1С» — легаси-файл без
        // поля получает пустой список (все колонки видимы).
        ProcessInspectorHiddenColumns ??= new List<string>();
        ElementFonts ??= new Dictionary<string, ElementFontSettings>();
        FileSizeCache ??= new Dictionary<string, FileSizeCacheEntry>();
        // Глубина истории размеров (п.7, 1.0.0.89): 0/отрицательное — 365 дней по умолчанию,
        // верхняя граница — защита от опечаток (10 лет).
        if (SizeHistoryMaxDays <= 0 || SizeHistoryMaxDays > 3650)
            SizeHistoryMaxDays = 365;
        CustomConfigTypes ??= new List<OneCConfigType>();
        UpdateCheckCache ??= new Dictionary<string, ConfigUpdateCheckResult>();
        BackupTargetDirectories ??= new List<string>();
        LaunchConfigDefaults ??= new LaunchConfigDefaults();
        // issue #131: секция уведомлений о длительных операциях — легаси-файл
        // без поля инициализируется значениями по умолчанию, строковые поля
        // приводятся к каноническому виду.
        LongOperationNotifications ??= new LongOperationNotificationsSettings();
        LongOperationNotifications.Normalize();
        // issue #91: режим отображения группы «Мои программы» — старые профили
        // без поля получают «Списком», неизвестные значения нормализуются.
        CustomProgramsViewMode = CustomProgramsViewModes.Normalize(CustomProgramsViewMode);
        // issue #75: ширины колонок вкладок окна «Серверы 1С» — легаси-файл без поля
        // инициализируется пустым словарём (обращение по ключу вкладки безопасно).
        ServerMonitorColumnWidths ??= new Dictionary<string, double[]>();
        // issue #217 (217.B): интервал автообновления окна «Серверы 1С» (секунды) —
        // легаси-файл без поля (0) и иные неположительные значения приводятся к значению
        // по умолчанию (5 с = ServerMonitorViewModel.AutoRefreshIntervalMs / 1000).
        if (ServerMonitorAutoRefreshIntervalSeconds <= 0)
            ServerMonitorAutoRefreshIntervalSeconds = 5;

        // Шрифт интерфейса (аудит UI P2a): пустое/пробельное значение — это
        // «не задано», а не сигнал сбросить пользовательский выбор. Подставляем
        // платформенный шрифт по умолчанию, сохранённый выбор не трогаем.
        FontFamily = string.IsNullOrWhiteSpace(FontFamily)
            ? Workspace1C.Themes.ThemeManager.DefaultFontFamily
            : FontFamily;
        foreach (var elementFont in ElementFonts.Values)
            elementFont.NormalizeForLoad();

        // Нормализуем строковые поля, чтобы избежать null-значений у потребителей.
        NoGroupIcon ??= string.Empty;
        PinnedIcon ??= string.Empty;
        UpdatesLogin ??= string.Empty;
        UpdatesPassword ??= string.Empty;
        ItsAccountId ??= string.Empty;
        SkippedUpdateVersion ??= string.Empty;
        PlatformDownloadDirectory ??= string.Empty;
        // issue #167 (1.0.1.127): последний выбор в окне «Скачивание версии платформы».
        PlatformDownloadSelectedSection ??= string.Empty;
        if (string.IsNullOrWhiteSpace(PlatformDownloadType))
            PlatformDownloadType = "Auto";
        UpdateChainFolder ??= string.Empty;
        UpdateDistributionFolder ??= string.Empty;
        AfterLaunchAction = string.IsNullOrWhiteSpace(AfterLaunchAction) ? "None" : AfterLaunchAction;
        FunctionalMode = string.IsNullOrWhiteSpace(FunctionalMode)
            ? Models.FunctionalModes.Default
            : FunctionalMode;
        // Единый режим списка (issue #52): старые файлы с флагами ShowFavoritesOnly/
        // ShowRunningOnly мигрируются в ListMode, чтобы обе платформы читали один источник.
        NormalizeListMode();

        // issue #116: режим обновления — миграция из устаревших флагов
        // CheckForUpdatesOnStartup/AutoUpdateEnabled при отсутствии поля.
        NormalizeUpdateMode();

        // issue #116 п.2 (v1.0.1.49): периодичность фоновой проверки обновлений —
        // некорректное значение (не из списка интервалов) сбрасывается в 0.
        UpdateCheckIntervalMinutes = NormalizeUpdateInterval(UpdateCheckIntervalMinutes);

        // issue #145: доли цвета строки-папки — старые файлы без полей получают
        // значения по умолчанию (30/45), некорректные значения клампятся в 0–100.
        GroupColorTintPercent = NormalizeGroupColorTintPercent(GroupColorTintPercent);
        GroupColorHoverTintPercent = NormalizeGroupColorTintPercent(GroupColorHoverTintPercent);
    }

    /// <summary>
    /// Нормализует долю цвета группы (issue #145) к диапазону 0–100 процентов.
    /// Используется при загрузке настроек, при сохранении и в UI настроек,
    /// чтобы любое значение (отрицательное, больше 100) не ломало расчёт фона.
    /// </summary>
    public static int NormalizeGroupColorTintPercent(int percent)
        => Math.Clamp(percent, 0, 100);

    /// <summary>Допустимые интервалы фоновой проверки обновлений в минутах
    /// (issue #116 п.2, v1.0.1.49): только при запуске (0), час, 6 часов, сутки.
    /// Устаревший список (issue #116 v1.0.1.54): интервал теперь произвольный
    /// «значение + единица» (см. <see cref="DecomposeUpdateInterval"/> /
    /// <see cref="ComposeUpdateInterval"/>); массив оставлен для совместимости
    /// со старыми файлами настроек и откатом на прежнюю версию.</summary>
    public static readonly int[] UpdateCheckIntervals = { 0, 60, 360, 1440 };

    /// <summary>Верхний предел интервала проверки обновлений в минутах
    /// (issue #116, v1.0.1.54): 30 суток. Большие значения клампятся.</summary>
    public const int MaxUpdateCheckIntervalMinutes = 30 * 24 * 60;

    /// <summary>
    /// Приводит интервал проверки обновлений (в минутах) к допустимому значению:
    /// отрицательные → 0 (только при запуске), значения выше
    /// <see cref="MaxUpdateCheckIntervalMinutes"/> клампятся к пределу,
    /// остальные проходят как есть. Раньше (v1.0.1.49–v1.0.1.53) допустимы были
    /// только значения из <see cref="UpdateCheckIntervals"/> — старые настройки
    /// (0/60/360/1440) остаются валидными, миграция значений не требуется.
    /// </summary>
    public static int NormalizeUpdateInterval(int minutes) =>
        minutes <= 0 ? 0
            : minutes > MaxUpdateCheckIntervalMinutes ? MaxUpdateCheckIntervalMinutes
            : minutes;

    /// <summary>
    /// Раскладывает интервал проверки обновлений (в минутах) на «значение + единица»
    /// для поля «Интервал» с выбором периодичности (issue #116, v1.0.1.54, как
    /// в планировщике заданий): кратные суткам → Дни, кратные часам → Часы,
    /// остальные → Минуты; 0 → «0 Минуты» (проверка только при запуске и вручную).
    /// Обратная операция — <see cref="ComposeUpdateInterval"/>.
    /// </summary>
    public static void DecomposeUpdateInterval(int minutes, out int value, out UpdateCheckIntervalUnit unit)
    {
        if (minutes <= 0)
        {
            value = 0;
            unit = UpdateCheckIntervalUnit.Minutes;
            return;
        }
        if (minutes % (24 * 60) == 0)
        {
            value = minutes / (24 * 60);
            unit = UpdateCheckIntervalUnit.Days;
        }
        else if (minutes % 60 == 0)
        {
            value = minutes / 60;
            unit = UpdateCheckIntervalUnit.Hours;
        }
        else
        {
            value = minutes;
            unit = UpdateCheckIntervalUnit.Minutes;
        }
    }

    /// <summary>
    /// Собирает интервал проверки обновлений (в минутах) из «значения + единицы»
    /// поля «Интервал» (issue #116, v1.0.1.54). Значение ≤ 0 → 0 (только при
    /// запуске); результат клампится к <see cref="MaxUpdateCheckIntervalMinutes"/>.
    /// </summary>
    public static int ComposeUpdateInterval(int value, UpdateCheckIntervalUnit unit)
    {
        if (value <= 0)
            return 0;
        var minutes = unit switch
        {
            UpdateCheckIntervalUnit.Hours => value * 60,
            UpdateCheckIntervalUnit.Days => value * 24 * 60,
            _ => value
        };
        return Math.Min(minutes, MaxUpdateCheckIntervalMinutes);
    }

}

/// <summary>
/// Единица измерения периода проверки обновлений (issue #116, v1.0.1.54):
/// поле «Интервал» + выбор периодичности — как в планировщике заданий
/// (<see cref="ScheduledTaskRepeatUnit"/>, упрощено до минут/часов/дней).
/// </summary>
public enum UpdateCheckIntervalUnit
{
    /// <summary>Минуты.</summary>
    Minutes,

    /// <summary>Часы.</summary>
    Hours,

    /// <summary>Дни.</summary>
    Days
}

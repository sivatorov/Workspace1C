using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Localization;

namespace Workspace1C.Services;

/// <summary>
/// Одна запись каталога поиска по настройкам (issue #201). Описывает настройку
/// независимо от платформы: ключ локализации заголовка, раздел (под-вкладку),
/// ключ целевой под-вкладки для навигации и набор ключевых слов-синонимов на
/// русском и английском.
/// </summary>
/// <param name="Id">Стабильный идентификатор и одновременно имя контрола (<c>x:Name</c>),
/// к которому выполняется переход и подсветка/фокус.</param>
/// <param name="TitleKey">Ключ локализации заголовка настройки.</param>
/// <param name="SectionKey">Ключ локализации раздела (под-вкладки), в котором живёт настройка.</param>
/// <param name="TargetTabKey">Ключ целевой под-вкладки (см. <see cref="SettingsSearchIndex.Targets"/>).</param>
/// <param name="Keywords">Ключевые слова-синонимы (RU/EN) для поиска.</param>
public sealed class SettingsSearchEntry
{
    public SettingsSearchEntry(
        string id,
        string titleKey,
        string sectionKey,
        string targetTabKey,
        params string[] keywords)
    {
        Id = id ?? string.Empty;
        TitleKey = titleKey ?? string.Empty;
        SectionKey = sectionKey ?? string.Empty;
        TargetTabKey = targetTabKey ?? string.Empty;
        Keywords = keywords ?? Array.Empty<string>();
    }

    /// <summary>Идентификатор и имя целевого контрола.</summary>
    public string Id { get; }

    /// <summary>Ключ локализации заголовка настройки.</summary>
    public string TitleKey { get; }

    /// <summary>Ключ локализации раздела (под-вкладки).</summary>
    public string SectionKey { get; }

    /// <summary>Ключ целевой под-вкладки для навигации.</summary>
    public string TargetTabKey { get; }

    /// <summary>Ключевые слова-синонимы (RU/EN).</summary>
    public IReadOnlyList<string> Keywords { get; }
}

/// <summary>
/// Куда ведёт навигация для записи каталога: полный путь из до трёх уровней
/// вкладок (issue #201): левая вкладка → под-вкладка → вложенная под-вкладка.
/// Для каждого присутствующего уровня хранится имя контрола/вкладки
/// (<c>x:Name</c>/<c>Name</c>) и ключ локализации заголовка; отсутствующие
/// уровни — <c>null</c> (имя/ключ) и <c>-1</c> (индекс).
/// </summary>
/// <param name="TopTabName">Имя верхней (левой) вкладки.</param>
/// <param name="TopTabTitleKey">Ключ локализации заголовка верхней вкладки.</param>
/// <param name="SubTabControlName">Имя контрола под-вкладок или null.</param>
/// <param name="SubTabIndex">Индекс под-вкладки или -1, если под-вкладок нет.</param>
/// <param name="SubTabTitleKey">Ключ локализации заголовка под-вкладки или null.</param>
/// <param name="NestedSubTabControlName">Имя контрола вложенных под-вкладок (например,
/// <c>BehaviorSubTabs</c>) или null.</param>
/// <param name="NestedSubTabIndex">Индекс вложенной под-вкладки или -1, если её нет.</param>
/// <param name="NestedSubTabTitleKey">Ключ локализации заголовка вложенной под-вкладки или null.</param>
public sealed record SettingsSearchTarget(
    string TopTabName,
    string TopTabTitleKey,
    string? SubTabControlName,
    int SubTabIndex,
    string? SubTabTitleKey,
    string? NestedSubTabControlName,
    int NestedSubTabIndex,
    string? NestedSubTabTitleKey);

/// <summary>
/// Готовый к отображению результат поиска: заголовок настройки и её ПОЛНЫЙ путь
/// на текущем языке (левая вкладка → под-вкладка → вложенная через « — ») плюс
/// исходная запись (для навигации по <see cref="SettingsSearchEntry.TargetTabKey"/>
/// и фокуса по <see cref="SettingsSearchEntry.Id"/>).
/// </summary>
public sealed class SettingsSearchResult
{
    public SettingsSearchResult(SettingsSearchEntry entry, string title, string path)
    {
        Entry = entry;
        Title = title;
        Path = path;
    }

    public SettingsSearchEntry Entry { get; }

    /// <summary>Заголовок настройки на текущем языке интерфейса.</summary>
    public string Title { get; }

    /// <summary>Полный путь настройки на текущем языке интерфейса
    /// (левая вкладка → под-вкладка → вложенная под-вкладка через « — »).</summary>
    public string Path { get; }

    /// <summary>Совместимый алиас <see cref="Path"/> (issue #201): прежние привязки
    /// к «разделу» продолжают работать и показывают полный путь.</summary>
    public string Section => Path;

    /// <summary>Ключ целевой под-вкладки (для навигации).</summary>
    public string TargetTabKey => Entry.TargetTabKey;

    /// <summary>Имя контрола для подсветки/фокуса.</summary>
    public string ControlName => Entry.Id;
}

/// <summary>
/// Статический каталог настроек приложения и чистый фильтр поиска (issue #201).
///
/// Поиск работает как навигатор поверх существующей раскладки вкладок: каталог
/// только описывает, где живёт настройка (полный путь из левой вкладки,
/// под-вкладки и, при наличии, вложенной под-вкладки + целевой контрол), а
/// платформенный UI (WPF и Avalonia) сам выполняет переход.
/// </summary>
public static class SettingsSearchIndex
{
    /// <summary>Разделитель уровней пути в подсказке результата поиска (issue #201).</summary>
    public const string PathSeparator = " — ";

    // ===================== Разделы (под-вкладки) =====================
    // Ключи заголовков под-вкладок используются как «путь-раздел» в результатах.

    private const string SecBehavior = "Settings.General.Subtab.Behavior";
    private const string SecBehaviorApp = "Settings.General.Behavior";
    private const string SecStartup = "Settings.General.Subtab.Startup";
    private const string SecFunctionality = "Settings.General.Subtab.Functionality";
    private const string SecComConnector = "Settings.General.Subtab.ComConnector";
    private const string SecCommonAuth = "Settings.General.Subtab.CommonAuth";
    private const string SecIcons = "Settings.Subtab.Icons";
    private const string SecColumns = "Settings.Subtab.Columns";
    private const string SecPanels = "Settings.Subtab.Panels";
    private const string SecStatus = "Settings.Subtab.Status";
    private const string SecFont = "Settings.Subtab.Font";
    private const string SecThemes = "Settings.TabThemes";
    private const string SecAppearance = "Settings.TabAppearance";
    private const string SecHotkeys = "Settings.TabHotkeys";
    private const string SecUtilitiesMenu = "Settings.TabUtilitiesMenu";
    private const string SecPlatforms = "Settings.TabPlatforms";
    private const string SecIbases = "Settings.TabIbases";
    private const string SecBasesList = "Settings.Bases.Subtab.List";
    private const string SecBasesTemplates = "Settings.Bases.Subtab.Templates";
    private const string SecBasesMaintenance = "Settings.Bases.Subtab.Maintenance";
    private const string SecLogging = "Settings.TabLogging";
    private const string SecAbout = "Settings.TabAbout";

    // ===================== Верхние (левые) вкладки и их заголовки =====================

    private const string TopGeneral = "TabGeneralItem";
    private const string TopDisplay = "TabDisplayItem";
    private const string TopThemes = "TabThemesItem";
    private const string TopAppearance = "TabAppearanceItem";
    private const string TopHotkeys = "TabHotkeysItem";
    private const string TopUtilitiesMenu = "TabUtilitiesMenuItem";
    private const string TopPlatforms = "TabPlatformsItem";
    private const string TopIbases = "TabIbasesItem";
    private const string TopBases = "TabBasesItem";
    private const string TopLogging = "TabLoggingItem";
    private const string TopAbout = "TabAboutItem";

    private const string TitleGeneral = "Settings.TabGeneral";
    private const string TitleDisplay = "Settings.TabDisplay";
    private const string TitleThemes = "Settings.TabThemes";
    private const string TitleAppearance = "Settings.TabAppearance";
    private const string TitleHotkeys = "Settings.TabHotkeys";
    private const string TitleUtilitiesMenu = "Settings.TabUtilitiesMenu";
    private const string TitlePlatforms = "Settings.TabPlatforms";
    private const string TitleIbases = "Settings.TabIbases";
    private const string TitleBases = "Settings.TabBases";
    private const string TitleLogging = "Settings.TabLogging";
    private const string TitleAbout = "Settings.TabAbout";

    // ===================== Контролы под-вкладок =====================

    private const string GeneralSubTabs = "GeneralSubTabs";
    private const string DisplaySubTabs = "DisplaySubTabs";
    private const string BasesSubTabs = "BasesSubTabs";
    private const string BehaviorSubTabs = "BehaviorSubTabs";

    // ===================== Фабрики целей навигации =====================

    private static SettingsSearchTarget TopTab(string name, string titleKey) =>
        new(name, titleKey, null, -1, null, null, -1, null);

    private static SettingsSearchTarget SubTab(
        string topName, string topTitleKey,
        string subControlName, int subIndex, string subTitleKey) =>
        new(topName, topTitleKey, subControlName, subIndex, subTitleKey, null, -1, null);

    private static SettingsSearchTarget NestedTab(
        string topName, string topTitleKey,
        string subControlName, int subIndex, string subTitleKey,
        string nestedControlName, int nestedIndex, string nestedTitleKey) =>
        new(topName, topTitleKey, subControlName, subIndex, subTitleKey,
            nestedControlName, nestedIndex, nestedTitleKey);

    /// <summary>
    /// Карта «ключ целевой под-вкладки → полный путь навигации». Имена верхних
    /// вкладок совпадают с <c>x:Name</c> (WPF) и <c>Name</c> (Avalonia) — обе
    /// оболочки используют один и тот же ключ.
    /// </summary>
    public static IReadOnlyDictionary<string, SettingsSearchTarget> Targets { get; } =
        new Dictionary<string, SettingsSearchTarget>(StringComparer.Ordinal)
        {
            // Настройки → Поведение и язык (язык — уровень 2, без вложенной вкладки).
            ["General.Behavior"] = SubTab(TopGeneral, TitleGeneral, GeneralSubTabs, 0, SecBehavior),
            // Настройки → Поведение и язык → Поведение приложения (вложенная вкладка).
            ["General.Behavior.App"] = NestedTab(
                TopGeneral, TitleGeneral, GeneralSubTabs, 0, SecBehavior,
                BehaviorSubTabs, 0, SecBehaviorApp),
            // Настройки → Поведение и язык → Запуск и трей (вложенная вкладка).
            ["General.Behavior.Startup"] = NestedTab(
                TopGeneral, TitleGeneral, GeneralSubTabs, 0, SecBehavior,
                BehaviorSubTabs, 1, SecStartup),
            ["General.Functionality"] = SubTab(TopGeneral, TitleGeneral, GeneralSubTabs, 1, SecFunctionality),
            ["General.ComConnector"] = SubTab(TopGeneral, TitleGeneral, GeneralSubTabs, 2, SecComConnector),
            ["General.CommonAuth"] = SubTab(TopGeneral, TitleGeneral, GeneralSubTabs, 3, SecCommonAuth),

            ["Display.Icons"] = SubTab(TopDisplay, TitleDisplay, DisplaySubTabs, 0, SecIcons),
            ["Display.Columns"] = SubTab(TopDisplay, TitleDisplay, DisplaySubTabs, 1, SecColumns),
            ["Display.Panels"] = SubTab(TopDisplay, TitleDisplay, DisplaySubTabs, 2, SecPanels),
            ["Display.Status"] = SubTab(TopDisplay, TitleDisplay, DisplaySubTabs, 3, SecStatus),
            ["Display.Font"] = SubTab(TopDisplay, TitleDisplay, DisplaySubTabs, 4, SecFont),

            ["Themes"] = TopTab(TopThemes, TitleThemes),
            ["Appearance"] = TopTab(TopAppearance, TitleAppearance),
            ["Hotkeys"] = TopTab(TopHotkeys, TitleHotkeys),
            ["UtilitiesMenu"] = TopTab(TopUtilitiesMenu, TitleUtilitiesMenu),
            ["Platforms"] = TopTab(TopPlatforms, TitlePlatforms),
            ["Ibases"] = TopTab(TopIbases, TitleIbases),

            ["Bases.List"] = SubTab(TopBases, TitleBases, BasesSubTabs, 0, SecBasesList),
            ["Bases.Templates"] = SubTab(TopBases, TitleBases, BasesSubTabs, 1, SecBasesTemplates),
            ["Bases.Maintenance"] = SubTab(TopBases, TitleBases, BasesSubTabs, 2, SecBasesMaintenance),

            ["Logging"] = TopTab(TopLogging, TitleLogging),
            ["About"] = TopTab(TopAbout, TitleAbout),
        };

    /// <summary>
    /// Статический каталог настроек. Порядок записей не влияет на поиск
    /// (результаты сортируются по релевантности), но задаёт детерминированный
    /// порядок при равных баллах.
    /// </summary>
    public static IReadOnlyList<SettingsSearchEntry> Entries { get; } = BuildCatalog();

    private static List<SettingsSearchEntry> BuildCatalog() => new()
    {
        // ---------- Настройки → Поведение и язык (уровень 2: язык) ----------
        new("LanguageComboBox", "Settings.Language", SecBehavior,
            "General.Behavior", "язык", "language", "русский", "english", "locale"),

        // ---------- Настройки → Поведение и язык → Поведение приложения ----------
        new("UpdateModeComboBox", "Settings.General.UpdateMode", SecBehaviorApp,
            "General.Behavior.App", "обновление", "режим", "update", "mode"),
        new("UpdateIntervalValueBox", "Settings.General.UpdateInterval", SecBehaviorApp,
            "General.Behavior.App", "периодичность", "интервал", "частота", "interval", "frequency"),
        new("UpdateIntervalUnitCombo", "Settings.General.UpdateInterval", SecBehaviorApp,
            "General.Behavior.App", "периодичность", "интервал", "единица", "минуты", "часы", "дни",
            "interval", "unit", "minutes", "hours", "days"),
        new("ThemeFollowsOsCheck", "Settings.ThemeFollowsOs", SecBehaviorApp,
            "General.Behavior.App", "тема", "theme", "ос", "os", "тёмная", "dark"),
        new("ShowSystemNotificationsCheck", "Settings.General.ShowSystemNotifications", SecBehaviorApp,
            "General.Behavior.App", "уведомления", "notifications", "системные"),
        new("CatchUpMissedTasksCheck", "Settings.General.CatchUpMissedTasks", SecBehaviorApp,
            "General.Behavior.App", "расписание", "schedule", "пропущенные", "задания", "tasks"),
        new("AfterLaunchActionCombo", "Settings.General.AfterLaunchAction", SecBehaviorApp,
            "General.Behavior.App", "после запуска", "after launch", "свернуть", "действие", "action"),
        new("RememberWindowLayoutCheck", "Settings.General.RememberWindowLayout", SecBehaviorApp,
            "General.Behavior.App", "расположение", "окно", "layout", "размер", "монитор", "window"),
        new("CompactModeCheck", "Settings.CompactMode", SecBehaviorApp,
            "General.Behavior.App", "компактный", "масштаб", "compact", "scale"),
        new("ScreenshotDirectoryBox", "Settings.Screenshot.DirectoryLabel", SecBehaviorApp,
            "General.Behavior.App", "копия экрана", "скриншот", "screenshot", "directory"),

        // ---------- Настройки → Поведение и язык → Запуск и трей ----------
        new("AllowMultipleInstancesCheck", "Settings.General.AllowMultipleInstances", SecStartup,
            "General.Behavior.Startup", "экземпляр", "несколько", "одновременно", "instance", "multiple"),
        new("ShowTrayIconCheck", "Settings.General.ShowTrayIcon", SecStartup,
            "General.Behavior.Startup", "трей", "tray", "уведомлений", "значок", "icon"),
        new("CloseToTrayCheck", "Settings.General.CloseToTray", SecStartup,
            "General.Behavior.Startup", "трей", "tray", "закрытие", "close"),
        new("EscapeToTrayCheck", "Settings.General.EscapeToTray", SecStartup,
            "General.Behavior.Startup", "esc", "escape", "трей", "tray", "клавиша"),
        new("AutoStartCheck", "Settings.AutoStartEnable", SecStartup,
            "General.Behavior.Startup", "автозапуск", "старт ос", "autostart", "startup"),
        new("MinimizeOnStartupCheck", "Settings.MinimizeOnStartupEnable", SecStartup,
            "General.Behavior.Startup", "сворачивать", "запуск", "minimize", "startup"),

        // ---------- Настройки → Функциональность ----------
        new("FunctionalModeComboBox", "FunctionalMode.Label", SecFunctionality,
            "General.Functionality", "режим", "функциональность", "mode", "пользователь", "специалист", "разработчик"),
        new("LongOperationNotificationsCheck", "LongOperation.Settings.Enabled", SecFunctionality,
            "General.Functionality", "долгие операции", "уведомления", "long operation", "telegram"),
        new("LongOperationChannelCombo", "LongOperation.Settings.ChannelLabel", SecFunctionality,
            "General.Functionality", "долгие операции", "канал", "уведомления", "long operation", "channel", "telegram"),
        new("LongOperationTelegramTargetBox", "LongOperation.Settings.TelegramTargetHint", SecFunctionality,
            "General.Functionality", "telegram", "телеграм", "получатель", "target", "чат", "chat"),
        new("LongOperationThresholdBox", "LongOperation.Settings.ThresholdLabel", SecFunctionality,
            "General.Functionality", "порог", "длительность", "простой", "threshold", "duration", "long operation"),
        new("LongOperationThresholdUnitCombo", "LongOperation.Settings.ThresholdLabel", SecFunctionality,
            "General.Functionality", "единица", "секунды", "минуты", "часы", "unit", "seconds", "minutes", "hours"),
        new("ItsAccountsCombo", "ItsAccounts.AccountLabel", SecFunctionality,
            "General.Functionality", "итс", "учётная запись", "учётные данные", "аккаунт", "its", "account"),

        // ---------- Настройки → COM-Коннектор ----------
        new("ComConnectorNameTemplateBox", "Settings.General.ComConnectorTemplate", SecComConnector,
            "General.ComConnector", "com", "коннектор", "connector", "имя", "шаблон", "template"),
        new("ComDetectTimeoutMsBox", "Settings.General.ComDetectTimeout", SecComConnector,
            "General.ComConnector", "таймаут", "timeout", "com", "определение", "свойства"),
        new("AvailabilityTcpPrecheckCheckBox", "Settings.General.AvailabilityTcpPrecheck", SecComConnector,
            "General.ComConnector", "tcp", "порт", "проверка", "precheck", "доступность"),

        // ---------- Настройки → Общая авторизация ----------
        new("CommonEnterprisePromptRadio", "Settings.CommonAuth.GroupTitle", SecCommonAuth,
            "General.CommonAuth", "авторизация", "логин", "пароль", "auth", "учётные", "credentials"),

        // ---------- Отображение → Значки и кнопки ----------
        new("ShowFavoritesButtonCheck", "Settings.Icons.FavoritesButton", SecIcons,
            "Display.Icons", "избранное", "значок", "кнопка", "favorites", "icon"),
        new("ShowPinnedButtonCheck", "Settings.Icons.PinButton", SecIcons,
            "Display.Icons", "закрепить", "значок", "кнопка", "pin", "icon"),
        new("ShowTagsCheck", "Settings.Icons.Tags", SecIcons,
            "Display.Icons", "теги", "значок", "tags", "icon"),
        new("ShowTagFilterPanelCheck", "Settings.Icons.TagFilterPanel", SecIcons,
            "Display.Icons", "фильтр", "теги", "панель", "filter", "tags"),

        // ---------- Отображение → Колонки ----------
        new("ActionsHoverOnlyCheck", "Settings.Columns.ActionsHoverOnly", SecColumns,
            "Display.Columns", "действия", "наведение", "колонка", "actions", "hover", "column"),
        new("ShowHorizontalGridLinesCheck", "Settings.Columns.ShowHorizontalGridLines", SecColumns,
            "Display.Columns", "сетка", "линии", "горизонтальные", "grid", "lines", "horizontal"),
        new("ShowVerticalGridLinesCheck", "Settings.Columns.ShowVerticalGridLines", SecColumns,
            "Display.Columns", "сетка", "линии", "вертикальные", "grid", "lines", "vertical"),

        // ---------- Отображение → Панели ----------
        new("ShowRightPanelDetailsCheck", "Settings.Panels.RightPanelDetails", SecPanels,
            "Display.Panels", "правая панель", "информация", "details", "panel"),
        new("ShowSessionLaunchPanelCheck", "Settings.Panels.SessionLaunchPanel", SecPanels,
            "Display.Panels", "панель", "сеанс", "запуск", "session", "launch", "panel"),
        new("GroupByGroupCheck", "Settings.Panels.GroupByGroups", SecPanels,
            "Display.Panels", "группировка", "группы", "group", "grouping"),
        new("ShowFavoritesOnlyCheck", "Settings.Panels.ShowFavoritesOnly", SecPanels,
            "Display.Panels", "избранное", "только", "favorites", "only"),
        new("ShowEmptyGroupsCheck", "Settings.Panels.ShowEmptyGroups", SecPanels,
            "Display.Panels", "пустые", "группы", "empty", "groups"),
        new("SystemTitleBarCheck", "Settings.SystemTitleBar", SecPanels,
            "Display.Panels", "заголовок", "системный", "title", "system", "titlebar"),
        new("TitleSuffixEnabledCheck", "Settings.Display.TitleSuffixEnabled", SecPanels,
            "Display.Panels", "заголовок окна", "суффикс", "шаблон заголовка", "title suffix", "window title"),
        new("TitleSuffixTemplateBox", "Settings.Display.TitleSuffixTemplate", SecPanels,
            "Display.Panels", "заголовок окна", "шаблон", "суффикс", "переменные", "title template", "title suffix"),

        // ---------- Отображение → Статус ----------
        new("StatusShowConnectionPathCheck", "Settings.Status.ConnectionPath", SecStatus,
            "Display.Status", "строка состояния", "путь", "status", "path"),
        new("StatusShowPortCheck", "Settings.Status.Port", SecStatus,
            "Display.Status", "строка состояния", "порт", "status", "port"),
        new("StatusShowArchitectureCheck", "Settings.Status.Architecture", SecStatus,
            "Display.Status", "строка состояния", "разрядность", "status", "architecture"),
        new("StatusShowUserCheck", "Settings.Status.User", SecStatus,
            "Display.Status", "строка состояния", "пользователь", "status", "user"),
        new("StatusShowIdCheck", "Settings.Status.Id", SecStatus,
            "Display.Status", "строка состояния", "ид", "идентификатор", "status", "id"),
        new("StatusShowPlatformVersionCheck", "Column.Version", SecStatus,
            "Display.Status", "строка состояния", "версия платформы", "version", "platform", "status"),
        new("StatusShowLaunchModeCheck", "Column.LaunchMode", SecStatus,
            "Display.Status", "строка состояния", "режим запуска", "launch mode", "status"),
        new("StatusShowClientTypeCheck", "Settings.Status.ClientType", SecStatus,
            "Display.Status", "строка состояния", "тип клиента", "client type", "status"),
        new("StatusShowConnectionTypeCheck", "Settings.Status.ConnectionType", SecStatus,
            "Display.Status", "строка состояния", "тип соединения", "connection type", "status"),

        // ---------- Отображение → Шрифт ----------
        new("FontFamilyComboBox", "Settings.Font.Family", SecFont,
            "Display.Font", "шрифт", "семейство", "font", "family"),
        new("FontSizeComboBox", "Settings.Font.Size", SecFont,
            "Display.Font", "шрифт", "размер", "кегль", "font", "size"),
        new("FontStyleComboBox", "Settings.Font.Style", SecFont,
            "Display.Font", "шрифт", "начертание", "стиль", "font", "style"),

        // ---------- Темы ----------
        new("IconSetOverrideComboBox", "Settings.IconSetOverride", SecThemes,
            "Themes", "набор иконок", "иконки", "icon set", "theme", "тема"),
        new("WindowButtonStyleOverrideComboBox", "Settings.WindowButtonStyleOverride", SecThemes,
            "Themes", "кнопки окна", "стиль", "window buttons", "theme"),

        // ---------- Цветовое оформление ----------
        new("SchemeComboBox", "Settings.ThemeLabel", SecAppearance,
            "Appearance", "схема", "цвет", "тема", "scheme", "color", "theme"),
        new("GroupColorTintSlider", "Settings.GroupColorTint", SecAppearance,
            "Appearance", "цвет папки", "доля", "folder color", "tint"),
        new("GroupColorHoverTintSlider", "Settings.GroupColorHoverTint", SecAppearance,
            "Appearance", "цвет папки", "наведение", "hover", "tint", "folder"),

        // ---------- Клавиши ----------
        new("GlobalShowWindowHotkeyBox", "Settings.Hotkeys.ShowWindow", SecHotkeys,
            "Hotkeys", "горячая клавиша", "показать окно", "hotkey", "show window"),
        new("HotkeySessionLockBox", "Settings.Hotkeys.SessionLock", SecHotkeys,
            "Hotkeys", "горячая клавиша", "блокировка", "сеансы", "hotkey", "session lock"),
        new("HotkeyLockAppBox", "Settings.Hotkeys.LockApp", SecHotkeys,
            "Hotkeys", "горячая клавиша", "блокировка приложения", "hotkey", "lock app"),
        new("HotkeyProcessInspectorBox", "Settings.Hotkeys.ProcessInspector", SecHotkeys,
            "Hotkeys", "горячая клавиша", "инспектор процессов", "hotkey", "process inspector"),
        new("HotkeyEnterpriseBox", "Settings.Hotkeys.Enterprise", SecHotkeys,
            "Hotkeys", "горячая клавиша", "предприятие", "hotkey", "enterprise"),
        new("HotkeyConfiguratorBox", "Settings.Hotkeys.Configurator", SecHotkeys,
            "Hotkeys", "горячая клавиша", "конфигуратор", "hotkey", "configurator"),
        new("HotkeyFavoriteBox", "Settings.Hotkeys.Favorites", SecHotkeys,
            "Hotkeys", "горячая клавиша", "избранное", "hotkey", "favorites"),
        new("HotkeyEditBox", "Settings.Hotkeys.Edit", SecHotkeys,
            "Hotkeys", "горячая клавиша", "изменить", "hotkey", "edit"),
        new("HotkeyDeleteBox", "Settings.Hotkeys.Delete", SecHotkeys,
            "Hotkeys", "горячая клавиша", "удалить", "hotkey", "delete"),
        new("HotkeyClearCacheBox", "Settings.Hotkeys.ClearCache", SecHotkeys,
            "Hotkeys", "горячая клавиша", "очистить кеш", "hotkey", "clear cache"),
        new("HotkeyAddBox", "Settings.Hotkeys.AddBase", SecHotkeys,
            "Hotkeys", "горячая клавиша", "добавить базу", "hotkey", "add"),
        new("HotkeyPinBox", "Settings.Hotkeys.Pin", SecHotkeys,
            "Hotkeys", "горячая клавиша", "закрепить", "hotkey", "pin"),
        new("HotkeyShowAllBox", "Settings.Hotkeys.ShowAll", SecHotkeys,
            "Hotkeys", "горячая клавиша", "показать все", "hotkey", "show all"),
        new("HotkeyShowFavoritesBox", "Settings.Hotkeys.ShowFavorites", SecHotkeys,
            "Hotkeys", "горячая клавиша", "показать избранное", "hotkey", "show favorites"),
        new("HotkeyShowRecentBox", "Settings.Hotkeys.ShowRecent", SecHotkeys,
            "Hotkeys", "горячая клавиша", "недавние", "hotkey", "recent"),
        new("HotkeyClearSearchBox", "Settings.Hotkeys.ClearSearch", SecHotkeys,
            "Hotkeys", "горячая клавиша", "очистить поиск", "hotkey", "clear search"),
        new("HotkeyClearTagsBox", "Settings.Hotkeys.ClearTags", SecHotkeys,
            "Hotkeys", "горячая клавиша", "очистить теги", "hotkey", "clear tags"),
        new("HotkeyRightPanelDetailsBox", "Settings.Hotkeys.RightPanelDetails", SecHotkeys,
            "Hotkeys", "горячая клавиша", "панель информации", "hotkey", "right panel"),
        new("HotkeySwitchUserBox", "Settings.Hotkeys.SwitchUser", SecHotkeys,
            "Hotkeys", "горячая клавиша", "сменить пользователя", "hotkey", "switch user"),
        new("HotkeyCheckIntegrityBox", "Settings.Hotkeys.CheckIntegrity", SecHotkeys,
            "Hotkeys", "горячая клавиша", "проверка целостности", "hotkey", "check integrity"),
        new("HotkeyServerConsoleBox", "Settings.Hotkeys.ServerConsole", SecHotkeys,
            "Hotkeys", "горячая клавиша", "консоль серверов", "hotkey", "server console"),
        new("HotkeyServicesBox", "Settings.Hotkeys.Services", SecHotkeys,
            "Hotkeys", "горячая клавиша", "службы", "hotkey", "services"),
        new("HotkeyServicesMenuBox", "Settings.Hotkeys.ServicesMenu", SecHotkeys,
            "Hotkeys", "горячая клавиша", "меню служб", "hotkey", "services menu"),
        new("HotkeyCollectDiagnosticsBox", "Settings.Hotkeys.CollectDiagnostics", SecHotkeys,
            "Hotkeys", "горячая клавиша", "собрать диагностику", "hotkey", "collect diagnostics"),
        new("HotkeyScreenshotBox", "Settings.Hotkeys.Screenshot", SecHotkeys,
            "Hotkeys", "горячая клавиша", "скриншот", "hotkey", "screenshot"),
        new("HotkeyFindInListBox", "Settings.Hotkeys.FindInList", SecHotkeys,
            "Hotkeys", "горячая клавиша", "найти в списке", "hotkey", "find in list"),
        new("HotkeyZoomInBox", "Settings.Hotkeys.ZoomIn", SecHotkeys,
            "Hotkeys", "горячая клавиша", "увеличить", "масштаб", "hotkey", "zoom in"),
        new("HotkeyZoomOutBox", "Settings.Hotkeys.ZoomOut", SecHotkeys,
            "Hotkeys", "горячая клавиша", "уменьшить", "масштаб", "hotkey", "zoom out"),
        new("HotkeyZoomResetBox", "Settings.Hotkeys.ZoomReset", SecHotkeys,
            "Hotkeys", "горячая клавиша", "сбросить масштаб", "hotkey", "zoom reset"),
        new("HotkeyCommandPaletteBox", "Settings.Hotkeys.CommandPalette", SecHotkeys,
            "Hotkeys", "горячая клавиша", "командная палитра", "hotkey", "command palette"),
        new("HotkeyPlatformUpdateBox", "Settings.Hotkeys.PlatformUpdate", SecHotkeys,
            "Hotkeys", "горячая клавиша", "обновление платформы", "hotkey", "platform update"),
        new("HotkeyShowRunningBox", "Settings.Hotkeys.ShowRunning", SecHotkeys,
            "Hotkeys", "горячая клавиша", "только запущенные", "hotkey", "show running"),
        new("HotkeyBookmarksMenuBox", "Settings.Hotkeys.BookmarksMenu", SecHotkeys,
            "Hotkeys", "горячая клавиша", "меню закладок", "hotkey", "bookmarks menu"),

        // ---------- Правка меню ----------
        new("UtilitiesMenuEditingCheck", "Settings.UtilitiesMenu.EditingEnabled", SecUtilitiesMenu,
            "UtilitiesMenu", "меню", "утилиты", "правка", "utilities", "menu"),
        new("TrayMenuEditingCheck", "Settings.TrayMenu.GroupTitle", SecUtilitiesMenu,
            "UtilitiesMenu", "меню трея", "трей", "правка", "tray menu"),
        new("ContextMenuEditingCheck", "Settings.ContextMenu.GroupTitle", SecUtilitiesMenu,
            "UtilitiesMenu", "контекстное меню", "правка", "context menu"),

        // ---------- Платформы ----------
        new("DefaultArchComboBox", "Settings.DefaultArch", SecPlatforms,
            "Platforms", "разрядность", "архитектура", "platform", "architecture"),
        new("AdditionalCacheRootsBox", "Settings.CacheRoots", SecPlatforms,
            "Platforms", "кеш", "каталоги", "cache", "roots"),

        // ---------- ibases.v8i ----------
        new("SyncModeComboBox", "Settings.Ibases.SyncMode", SecIbases,
            "Ibases", "синхронизация", "ibases", "sync", "mode"),
        new("SyncFilePathTextBox", "Settings.Ibases.File", SecIbases,
            "Ibases", "файл", "ibases", "file", "path"),
        new("SyncTriggerComboBox", "Settings.Ibases.SyncTrigger", SecIbases,
            "Ibases", "синхронизация", "условие", "запуск", "триггер", "sync", "trigger"),
        new("SyncIntervalTextBox", "Settings.Ibases.Interval", SecIbases,
            "Ibases", "синхронизация", "интервал", "периодичность", "sync", "interval"),
        new("SyncScheduleTimePicker", "Settings.Ibases.ScheduleTime", SecIbases,
            "Ibases", "синхронизация", "расписание", "время", "schedule", "time"),
        new("IbasesSaveAfterEditCheck", "Settings.Ibases.SaveAfterEdit", SecIbases,
            "Ibases", "сохранять", "правка", "изменения", "ibases", "save", "after edit"),
        new("IbasesBackupEnabledCheck", "Settings.BackupBeforeSync", SecIbases,
            "Ibases", "резервная копия", "бэкап", "перед синхронизацией", "backup", "ibases"),
        new("IbasesBackupKeepCountBox", "Settings.Ibases.BackupKeepCount", SecIbases,
            "Ibases", "резервные копии", "количество", "хранить", "backup", "keep", "count"),

        // ---------- Базы → Список баз ----------
        new("MaxLaunchHistoryDepthBox", "Settings.Bases.HistoryDepth", SecBasesList,
            "Bases.List", "история", "запусков", "history", "depth"),
        new("DoubleClickActionGlobalCombo", "Settings.DblClickActionLabel", SecBasesList,
            "Bases.List", "двойной щелчок", "действие", "double click", "action"),
        new("ConfirmCustomActionsCheck", "Settings.Bases.ConfirmCustomActions", SecBasesList,
            "Bases.List", "подтверждение", "действия", "confirm", "custom actions"),
        new("AddTimestampToExportFileNameCheck", "Settings.AddTimestamp", SecBasesList,
            "Bases.List", "отметка", "дата", "имя файла", "timestamp", "export"),
        new("ExportTimestampFormatComboBox", "Settings.Bases.TimestampFormat", SecBasesList,
            "Bases.List", "шаблон даты", "формат даты", "дата и время", "date", "date-time", "timestamp", "format"),

        // ---------- Базы → Каталоги шаблонов ----------
        new("TemplatePathsList", "Settings.TemplateDirs", SecBasesTemplates,
            "Bases.Templates", "шаблоны", "каталоги", "templates", "directories"),

        // ---------- Базы → Обслуживание ----------
        new("MaintenanceFreeSpaceWarningGbBox", "Settings.Bases.FreeSpaceWarningGb", SecBasesMaintenance,
            "Bases.Maintenance", "свободное место", "диск", "free space", "disk"),
        new("ExplorerIntegrationCheck", "Settings.ExplorerIntegrationEnable", SecBasesMaintenance,
            "Bases.Maintenance", "проводник", "интеграция", "explorer", "integration"),
        new("DefaultDbmsCombo", "Settings.DefaultDbms", SecBasesMaintenance,
            "Bases.Maintenance", "субд", "dbms", "по умолчанию", "default", "postgres", "mssql"),

        // ---------- Логирование ----------
        new("LoggingMasterOnCheck", "Settings.Logging.MasterOn", SecLogging,
            "Logging", "логирование", "журнал", "logging", "log", "cm_on"),
        new("DbmsBackupDiagnosticsCheck", "Settings.Logging.DbmsDiagnostics", SecLogging,
            "Logging", "диагностика", "резервное копирование", "субд", "diagnostics", "dbms"),
        new("CreateInfobaseVerboseLoggingCheck", "Settings.Logging.CreateInfobaseVerbose", SecLogging,
            "Logging", "логирование", "создание иб", "verbose", "create infobase"),

        // ---------- О программе ----------
        new("AboutLicenseBlock", "Settings.About.LicenseHeader", SecAbout,
            "About", "лицензия", "редакция", "ключ", "license", "edition", "pro"),
    };

    /// <summary>
    /// Разрешает заголовок записи на текущем языке интерфейса.
    /// </summary>
    public static string TitleOf(SettingsSearchEntry entry) =>
        LocalizationManager.T(entry.TitleKey);

    /// <summary>
    /// Разрешает раздел записи (уровень 2) на текущем языке интерфейса.
    /// </summary>
    public static string SectionOf(SettingsSearchEntry entry) =>
        LocalizationManager.T(entry.SectionKey);

    /// <summary>
    /// Чистая функция формирования ПОЛНОГО пути навигации (issue #201): склеивает
    /// локализованные заголовки присутствующих уровней (левая вкладка →
    /// под-вкладка → вложенная под-вкладка) через <see cref="PathSeparator"/>.
    /// Резолвер заголовков — параметр, поэтому функция полностью тестируема и не
    /// зависит от текущего языка интерфейса.
    /// </summary>
    /// <param name="target">Цель навигации (может быть null → пустая строка).</param>
    /// <param name="titleResolver">Функция перевода ключа локализации в заголовок.</param>
    /// <returns>Например, <c>«Базы — Каталоги шаблонов»</c> или <c>«Темы»</c>.</returns>
    public static string BuildPath(SettingsSearchTarget? target, Func<string, string> titleResolver)
    {
        if (target is null || titleResolver is null)
            return string.Empty;

        var parts = new List<string>(3);
        AppendPathPart(parts, target.TopTabTitleKey, titleResolver);
        AppendPathPart(parts, target.SubTabTitleKey, titleResolver);
        AppendPathPart(parts, target.NestedSubTabTitleKey, titleResolver);
        return string.Join(PathSeparator, parts);
    }

    /// <summary>
    /// Разрешает ПОЛНЫЙ путь настройки на текущем языке интерфейса. Если для
    /// записи нет цели навигации, откатывается к её разделу.
    /// </summary>
    public static string PathOf(SettingsSearchEntry entry)
    {
        if (entry is null)
            return string.Empty;

        if (Targets.TryGetValue(entry.TargetTabKey, out var target))
            return BuildPath(target, LocalizationManager.T);

        return SectionOf(entry);
    }

    /// <summary>
    /// Преобразует записи каталога в готовые к отображению результаты на текущем языке.
    /// </summary>
    public static IReadOnlyList<SettingsSearchResult> ToResults(IEnumerable<SettingsSearchEntry> entries)
    {
        var list = new List<SettingsSearchResult>();
        foreach (var entry in entries)
            list.Add(new SettingsSearchResult(entry, TitleOf(entry), PathOf(entry)));
        return list;
    }

    private static void AppendPathPart(List<string> parts, string? key, Func<string, string> resolver)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        var title = resolver(key);
        if (!string.IsNullOrWhiteSpace(title))
            parts.Add(title.Trim());
    }
}

/// <summary>
/// Чистый фильтр поиска по настройкам (issue #201): регистронезависимый поиск
/// по RU/EN заголовкам и ключевым словам-синонимам с ранжированием по
/// релевантности. Пустой запрос даёт пустой результат. Зависимость от
/// локализации вынесена в делегат <c>titleVariants</c>, поэтому ядро чистое и
/// полностью тестируемо.
/// </summary>
public static class SettingsSearchFilter
{
    /// <summary>
    /// Ищет записи, релевантные запросу. Регистронезависимо; поддерживает
    /// несколько слов (все слова запроса должны найтись — логика «И»).
    /// </summary>
    /// <param name="query">Строка запроса. Пустая/пробельная — пустой результат.</param>
    /// <param name="entries">Каталог записей.</param>
    /// <param name="titleVariants">
    /// Функция, возвращающая варианты заголовка (например, RU и EN) по ключу
    /// локализации. Если не задана, используются встроенные RU и EN переводы
    /// <see cref="LocalizationManager"/>.
    /// </param>
    /// <returns>Отсортированный по убыванию релевантности список.</returns>
    public static IReadOnlyList<SettingsSearchEntry> Search(
        string? query,
        IEnumerable<SettingsSearchEntry> entries,
        Func<string, IEnumerable<string>>? titleVariants = null)
    {
        if (entries is null)
            return Array.Empty<SettingsSearchEntry>();

        var tokens = Tokenize(query);
        if (tokens.Count == 0)
            return Array.Empty<SettingsSearchEntry>();

        var resolver = titleVariants ?? DefaultTitleVariants;

        var scored = new List<(SettingsSearchEntry Entry, int Score)>();
        foreach (var entry in entries)
        {
            if (entry is null)
                continue;

            var titleTexts = SafeVariants(resolver, entry.TitleKey);
            var sectionTexts = SafeVariants(resolver, entry.SectionKey);

            var total = 0;
            var matchedAll = true;
            foreach (var token in tokens)
            {
                var score = ScoreToken(token, titleTexts, entry.Keywords, sectionTexts);
                if (score <= 0)
                {
                    matchedAll = false;
                    break;
                }
                total += score;
            }

            if (matchedAll && total > 0)
                scored.Add((entry, total));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Entry.TitleKey, StringComparer.Ordinal)
            .ThenBy(x => x.Entry.Id, StringComparer.Ordinal)
            .Select(x => x.Entry)
            .ToList();
    }

    private static IReadOnlyList<string> SafeVariants(Func<string, IEnumerable<string>> resolver, string key)
    {
        try
        {
            var variants = resolver(key);
            return variants is null ? Array.Empty<string>() : variants.ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Встроенный резолвер: перевод ключа на русский и английский — поиск
    /// находит настройку и на RU-подписи, и на EN-подписи независимо от
    /// текущего языка интерфейса.
    /// </summary>
    private static IEnumerable<string> DefaultTitleVariants(string key)
    {
        yield return LocalizationManager.Instance.TranslateForLanguage("ru", key);
        yield return LocalizationManager.Instance.TranslateForLanguage("en", key);
    }

    private static int ScoreToken(
        string token,
        IReadOnlyList<string> titleTexts,
        IReadOnlyList<string> keywords,
        IReadOnlyList<string> sectionTexts)
    {
        var best = 0;

        foreach (var title in titleTexts)
            best = Math.Max(best, ScoreField(token, title, 100, 80, 60));

        foreach (var keyword in keywords)
            best = Math.Max(best, ScoreField(token, keyword, 70, 50, 40));

        // Раздел участвует слабее: настройка «в неожиданном месте» всё равно
        // находится по названию раздела.
        foreach (var section in sectionTexts)
            best = Math.Max(best, ScoreField(token, section, 0, 0, 20));

        return best;
    }

    private static int ScoreField(string token, string? field, int exact, int prefix, int contains)
    {
        if (string.IsNullOrWhiteSpace(field))
            return 0;

        var value = field.Trim();
        if (value.Equals(token, StringComparison.OrdinalIgnoreCase))
            return exact;
        if (value.StartsWith(token, StringComparison.OrdinalIgnoreCase))
            return prefix;
        if (value.Contains(token, StringComparison.OrdinalIgnoreCase))
            return contains;
        return 0;
    }

    /// <summary>
    /// Разбивает запрос на слова (по пробелам), отбрасывая пустые. Нормализация
    /// регистра выполняется сравнением, поэтому слова сохраняются как есть.
    /// </summary>
    private static List<string> Tokenize(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return new List<string>();

        return query
            .Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim())
            .Where(t => t.Length > 0)
            .ToList();
    }
}

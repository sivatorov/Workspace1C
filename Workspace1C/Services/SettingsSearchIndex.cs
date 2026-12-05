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
/// Куда ведёт навигация для записи каталога: имя верхней вкладки, имя контрола
/// под-вкладок (или null) и индекс под-вкладки (или -1).
/// </summary>
/// <param name="TopTabName">Имя (<c>x:Name</c>/<c>Name</c>) верхней вкладки.</param>
/// <param name="SubTabControlName">Имя контрола под-вкладок или null.</param>
/// <param name="SubTabIndex">Индекс под-вкладки или -1, если под-вкладок нет.</param>
public sealed record SettingsSearchTarget(string TopTabName, string? SubTabControlName, int SubTabIndex);

/// <summary>
/// Готовый к отображению результат поиска: заголовок и раздел на текущем языке
/// плюс исходная запись (для навигации по <see cref="SettingsSearchEntry.TargetTabKey"/>
/// и фокуса по <see cref="SettingsSearchEntry.Id"/>).
/// </summary>
public sealed class SettingsSearchResult
{
    public SettingsSearchResult(SettingsSearchEntry entry, string title, string section)
    {
        Entry = entry;
        Title = title;
        Section = section;
    }

    public SettingsSearchEntry Entry { get; }

    /// <summary>Заголовок настройки на текущем языке интерфейса.</summary>
    public string Title { get; }

    /// <summary>Раздел (путь) настройки на текущем языке интерфейса.</summary>
    public string Section { get; }

    /// <summary>Ключ целевой под-вкладки (для навигации).</summary>
    public string TargetTabKey => Entry.TargetTabKey;

    /// <summary>Имя контрола для подсветки/фокуса.</summary>
    public string ControlName => Entry.Id;
}

/// <summary>
/// Статический каталог настроек приложения и чистый фильтр поиска (issue #201).
///
/// Поиск работает как навигатор поверх существующей раскладки вкладок: каталог
/// только описывает, где живёт настройка (раздел + целевая под-вкладка + контрол),
/// а платформенный UI (WPF и Avalonia) сам выполняет переход.
/// </summary>
public static class SettingsSearchIndex
{
    // ===================== Разделы (под-вкладки) =====================
    // Ключи заголовков под-вкладок используются как «путь-раздел» в результатах.

    private const string SecBehavior = "Settings.General.Subtab.Behavior";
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

    // ===================== Целевые под-вкладки (навигация) =====================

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

    private const string GeneralSubTabs = "GeneralSubTabs";
    private const string DisplaySubTabs = "DisplaySubTabs";
    private const string BasesSubTabs = "BasesSubTabs";

    /// <summary>
    /// Карта «ключ целевой под-вкладки → куда вести навигацию». Имена верхних
    /// вкладок совпадают с <c>x:Name</c> (WPF) и <c>Name</c> (Avalonia) — обе
    /// оболочки используют один и тот же ключ.
    /// </summary>
    public static IReadOnlyDictionary<string, SettingsSearchTarget> Targets { get; } =
        new Dictionary<string, SettingsSearchTarget>(StringComparer.Ordinal)
        {
            ["General.Behavior"] = new(TopGeneral, GeneralSubTabs, 0),
            ["General.Functionality"] = new(TopGeneral, GeneralSubTabs, 1),
            ["General.ComConnector"] = new(TopGeneral, GeneralSubTabs, 2),
            ["General.CommonAuth"] = new(TopGeneral, GeneralSubTabs, 3),
            ["Display.Icons"] = new(TopDisplay, DisplaySubTabs, 0),
            ["Display.Columns"] = new(TopDisplay, DisplaySubTabs, 1),
            ["Display.Panels"] = new(TopDisplay, DisplaySubTabs, 2),
            ["Display.Status"] = new(TopDisplay, DisplaySubTabs, 3),
            ["Display.Font"] = new(TopDisplay, DisplaySubTabs, 4),
            ["Themes"] = new(TopThemes, null, -1),
            ["Appearance"] = new(TopAppearance, null, -1),
            ["Hotkeys"] = new(TopHotkeys, null, -1),
            ["UtilitiesMenu"] = new(TopUtilitiesMenu, null, -1),
            ["Platforms"] = new(TopPlatforms, null, -1),
            ["Ibases"] = new(TopIbases, null, -1),
            ["Bases.List"] = new(TopBases, BasesSubTabs, 0),
            ["Bases.Templates"] = new(TopBases, BasesSubTabs, 1),
            ["Bases.Maintenance"] = new(TopBases, BasesSubTabs, 2),
            ["Logging"] = new(TopLogging, null, -1),
            ["About"] = new(TopAbout, null, -1),
        };

    /// <summary>
    /// Статический каталог настроек. Порядок записей не влияет на поиск
    /// (результаты сортируются по релевантности), но задаёт детерминированный
    /// порядок при равных баллах.
    /// </summary>
    public static IReadOnlyList<SettingsSearchEntry> Entries { get; } = BuildCatalog();

    private static List<SettingsSearchEntry> BuildCatalog() => new()
    {
        // ---------- Настройки → Поведение и язык ----------
        new("AllowMultipleInstancesCheck", "Settings.General.AllowMultipleInstances", SecBehavior,
            "General.Behavior", "экземпляр", "несколько", "одновременно", "instance", "multiple"),
        new("UpdateModeComboBox", "Settings.General.UpdateMode", SecBehavior,
            "General.Behavior", "обновление", "режим", "update", "mode"),
        new("UpdateIntervalValueBox", "Settings.General.UpdateInterval", SecBehavior,
            "General.Behavior", "периодичность", "интервал", "частота", "interval", "frequency"),
        new("ShowTrayIconCheck", "Settings.General.ShowTrayIcon", SecBehavior,
            "General.Behavior", "трей", "tray", "уведомлений", "значок", "icon"),
        new("CloseToTrayCheck", "Settings.General.CloseToTray", SecBehavior,
            "General.Behavior", "трей", "tray", "закрытие", "close"),
        new("EscapeToTrayCheck", "Settings.General.EscapeToTray", SecBehavior,
            "General.Behavior", "esc", "escape", "трей", "tray", "клавиша"),
        new("ThemeFollowsOsCheck", "Settings.ThemeFollowsOs", SecBehavior,
            "General.Behavior", "тема", "theme", "ос", "os", "тёмная", "dark"),
        new("ShowSystemNotificationsCheck", "Settings.General.ShowSystemNotifications", SecBehavior,
            "General.Behavior", "уведомления", "notifications", "системные"),
        new("CatchUpMissedTasksCheck", "Settings.General.CatchUpMissedTasks", SecBehavior,
            "General.Behavior", "расписание", "schedule", "пропущенные", "задания", "tasks"),
        new("AfterLaunchActionCombo", "Settings.General.AfterLaunchAction", SecBehavior,
            "General.Behavior", "после запуска", "after launch", "свернуть", "действие", "action"),
        new("RememberWindowLayoutCheck", "Settings.General.RememberWindowLayout", SecBehavior,
            "General.Behavior", "расположение", "окно", "layout", "размер", "монитор", "window"),
        new("CompactModeCheck", "Settings.CompactMode", SecBehavior,
            "General.Behavior", "компактный", "масштаб", "compact", "scale"),
        new("LanguageComboBox", "Settings.Language", SecBehavior,
            "General.Behavior", "язык", "language", "русский", "english", "locale"),

        // ---------- Настройки → Функциональность ----------
        new("FunctionalModeComboBox", "FunctionalMode.Label", SecFunctionality,
            "General.Functionality", "режим", "функциональность", "mode", "пользователь", "специалист", "разработчик"),
        new("LongOperationNotificationsCheck", "LongOperation.Settings.Enabled", SecFunctionality,
            "General.Functionality", "долгие операции", "уведомления", "long operation", "telegram"),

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

        // ---------- Базы → Список баз ----------
        new("MaxLaunchHistoryDepthBox", "Settings.Bases.HistoryDepth", SecBasesList,
            "Bases.List", "история", "запусков", "history", "depth"),
        new("DoubleClickActionGlobalCombo", "Settings.DblClickActionLabel", SecBasesList,
            "Bases.List", "двойной щелчок", "действие", "double click", "action"),
        new("ConfirmCustomActionsCheck", "Settings.Bases.ConfirmCustomActions", SecBasesList,
            "Bases.List", "подтверждение", "действия", "confirm", "custom actions"),
        new("AddTimestampToExportFileNameCheck", "Settings.AddTimestamp", SecBasesList,
            "Bases.List", "отметка", "дата", "имя файла", "timestamp", "export"),

        // ---------- Базы → Каталоги шаблонов ----------
        new("TemplatePathsList", "Settings.TemplateDirs", SecBasesTemplates,
            "Bases.Templates", "шаблоны", "каталоги", "templates", "directories"),

        // ---------- Базы → Обслуживание ----------
        new("MaintenanceFreeSpaceWarningGbBox", "Settings.Bases.FreeSpaceWarningGb", SecBasesMaintenance,
            "Bases.Maintenance", "свободное место", "диск", "free space", "disk"),
        new("ExplorerIntegrationCheck", "Settings.ExplorerIntegrationEnable", SecBasesMaintenance,
            "Bases.Maintenance", "проводник", "интеграция", "explorer", "integration"),
        new("AutoStartCheck", "Settings.AutoStartEnable", SecBasesMaintenance,
            "Bases.Maintenance", "автозапуск", "старт ос", "autostart", "startup"),
        new("MinimizeOnStartupCheck", "Settings.MinimizeOnStartupEnable", SecBasesMaintenance,
            "Bases.Maintenance", "сворачивать", "запуск", "minimize", "startup"),
        new("ScreenshotDirectoryBox", "Settings.Screenshot.DirectoryLabel", SecBasesMaintenance,
            "Bases.Maintenance", "копия экрана", "скриншот", "screenshot", "directory"),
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
    /// Разрешает раздел записи на текущем языке интерфейса.
    /// </summary>
    public static string SectionOf(SettingsSearchEntry entry) =>
        LocalizationManager.T(entry.SectionKey);

    /// <summary>
    /// Преобразует записи каталога в готовые к отображению результаты на текущем языке.
    /// </summary>
    public static IReadOnlyList<SettingsSearchResult> ToResults(IEnumerable<SettingsSearchEntry> entries)
    {
        var list = new List<SettingsSearchResult>();
        foreach (var entry in entries)
            list.Add(new SettingsSearchResult(entry, TitleOf(entry), SectionOf(entry)));
        return list;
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

using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Localization;

namespace Workspace1C.Services;

/// <summary>
/// Карточка инструмента на интерактивной странице «Инструменты и ПРО» (Концепт 8).
/// </summary>
public sealed record ToolHubItem(
    string Id,
    string ScenarioId,
    string TitleRu,
    string TitleEn,
    string DescriptionRu,
    string DescriptionEn,
    string Keywords,
    string SvgPathData,
    string AccentHex,
    bool IsPro,
    bool WindowsOnly,
    string? ExternalMenuId = null)
{
    public string GetTitle() => LocalizationManager.Instance.CurrentLanguage == "en" ? TitleEn : TitleRu;
    public string GetDescription() => LocalizationManager.Instance.CurrentLanguage == "en" ? DescriptionEn : DescriptionRu;
}

/// <summary>
/// Жизненный сценарий (раздел) на странице «Инструменты и ПРО» (Концепт 8).
/// </summary>
public sealed record ToolHubScenario(
    string Id,
    string TitleRu,
    string TitleEn,
    string AccentHex,
    string SvgPathData,
    IReadOnlyList<ToolHubItem> Items)
{
    public string GetTitle() => LocalizationManager.Instance.CurrentLanguage == "en" ? TitleEn : TitleRu;
}

/// <summary>
/// Единый кроссплатформенный каталог сценариев и инструментов для вкладки «Инструменты и ПРО»
/// (Windows WPF и Linux Avalonia). Поддерживает поиск с учётом ошибочной раскладки RU↔EN
/// и фильтрацию по редакции (все / бесплатные / PRO).
/// </summary>
public static class ToolsHubCatalog
{
    public const string FilterAll = "all";
    public const string FilterFree = "free";
    public const string FilterPro = "pro";

    private const string IconBolt = "M11,15H6L13,1V9H18L11,23V15Z";
    private const string IconFlask = "M6,22A3,3 0 0,1 3,19C3,18.4 3.18,17.84 3.5,17.37L9,7.81V6A1,1 0 0,1 8,5V4A2,2 0 0,1 10,2H14A2,2 0 0,1 16,4V5A1,1 0 0,1 15,6V7.81L20.5,17.37C20.82,17.84 21,18.4 21,19A3,3 0 0,1 18,22H6Z";
    private const string IconShield = "M12,1L3,5V11C3,16.55 6.84,21.74 12,23C17.16,21.74 21,16.55 21,11V5L12,1Z";
    private const string IconServer = "M4,1H20A1,1 0 0,1 21,2V6A1,1 0 0,1 20,7H4A1,1 0 0,1 3,6V2A1,1 0 0,1 4,1M4,9H20A1,1 0 0,1 21,10V14A1,1 0 0,1 20,15H4A1,1 0 0,1 3,14V10A1,1 0 0,1 4,9M4,17H20A1,1 0 0,1 21,18V22A1,1 0 0,1 20,23H4A1,1 0 0,1 3,22V18A1,1 0 0,1 4,17Z";
    private const string IconPulse = "M3,13H5.79L10.1,4.79L11.28,13.75L14.5,9.66L17.83,13H21V15H17L14.67,12.67L9.92,18.73L8.94,11.31L7,15H3V13Z";
    private const string IconCode = "M14.6,16.6L19.2,12L14.6,7.4L16,6L22,12L16,18L14.6,16.6M9.4,16.6L4.8,12L9.4,7.4L8,6L2,12L8,18L9.4,16.6Z";
    private const string IconDisk = "M12,3C7.58,3 4,4.79 4,7C4,9.21 7.58,11 12,11C16.42,11 20,9.21 20,7C20,4.79 16.42,3 12,3M4,9V12C4,14.21 7.58,16 12,16C16.42,16 20,14.21 20,12V9C20,11.21 16.42,13 12,13C7.58,13 4,11.21 4,9M4,14V17C4,19.21 7.58,21 12,21C16.42,21 20,19.21 20,17V14C20,16.21 16.42,18 12,18C7.58,18 4,16.21 4,14Z";
    private const string IconLock = "M12,17A2,2 0 0,0 14,15C14,13.89 13.1,13 12,13A2,2 0 0,0 10,15A2,2 0 0,0 12,17M18,8A2,2 0 0,1 20,10V20A2,2 0 0,1 18,22H6A2,2 0 0,1 4,20V10C4,8.89 4.9,8 6,8H7V6A5,5 0 0,1 12,1A5,5 0 0,1 17,6V8H18M12,3A3,3 0 0,0 9,6V8H15V6A3,3 0 0,0 12,3Z";
    private const string IconKey = "M7,14A2,2 0 0,1 5,12A2,2 0 0,1 7,10A2,2 0 0,1 9,12A2,2 0 0,1 7,14M12.65,10C11.83,7.67 9.61,6 7,6A6,6 0 0,0 1,12A6,6 0 0,0 7,18C9.61,18 11.83,16.33 12.65,14H17V18H21V14H23V10H12.65Z";
    private const string IconUsers = "M16,13C15.71,13 15.38,13 15.03,13.05C16.19,13.89 17,15 17,16.5V19H23V16.5C23,14.17 18.33,13 16,13M8,13C5.67,13 1,14.17 1,16.5V19H15V16.5C15,14.17 10.33,13 8,13M8,11A3,3 0 0,0 11,8A3,3 0 0,0 8,5A3,3 0 0,0 5,8A3,3 0 0,0 8,11M16,11A3,3 0 0,0 19,8A3,3 0 0,0 16,5A3,3 0 0,0 13,8A3,3 0 0,0 16,11Z";
    private const string IconSearchDoc = "M15.5,12C18,12 20,14 20,16.5C20,17.38 19.75,18.21 19.31,18.9L22.39,22L21,23.39L17.88,20.32C17.19,20.75 16.37,21 15.5,21C13,21 11,19 11,16.5C11,14 13,12 15.5,12M15.5,14A2.5,2.5 0 0,0 13,16.5A2.5,2.5 0 0,0 15.5,19A2.5,2.5 0 0,0 18,16.5A2.5,2.5 0 0,0 15.5,14M6,2H14L20,8V11.34C18.78,10.5 17.2,10 15.5,10C11.91,10 9,12.91 9,16.5C9,18.5 9.9,20.28 11.32,21.5H6A2,2 0 0,1 4,19.5V4A2,2 0 0,1 6,2Z";
    private const string IconBackup = "M17,3H5A2,2 0 0,0 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V7L17,3M12,19A3,3 0 0,1 9,16A3,3 0 0,1 12,13A3,3 0 0,1 15,16A3,3 0 0,1 12,19M15,9H5V5H15V9Z";
    private const string IconCloud = "M19.35,10.04C18.67,6.59 15.64,4 12,4C9.11,4 6.6,5.64 5.35,8.04C2.34,8.36 0,10.91 0,14A6,6 0 0,0 6,20H19A5,5 0 0,0 24,15C24,12.36 21.95,10.22 19.35,10.04Z";
    private const string IconSparkle = "M12,2L14.5,9.5L22,12L14.5,14.5L12,22L9.5,14.5L2,12L9.5,9.5L12,2Z";
    private const string IconChart = "M19,3H5C3.89,3 3,3.89 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5C21,3.89 20.1,3 19,3M9,17H7V10H9V17M13,17H11V7H13V17M17,17H15V13H17V17Z";
    private const string IconPuzzle = "M20.5,11H19V7C19,5.89 18.1,5 17,5H13V3.5A2.5,2.5 0 0,0 10.5,1A2.5,2.5 0 0,0 8,3.5V5H4A2,2 0 0,0 2,7V10.8H3.5C5,10.8 6.2,12 6.2,13.5C6.2,15 5,16.2 3.5,16.2H2V20A2,2 0 0,0 4,22H7.8V20.5C7.8,19 9,17.8 10.5,17.8C12,17.8 13.2,19 13.2,20.5V22H17A2,2 0 0,0 19,20V16H20.5A2.5,2.5 0 0,0 23,13.5A2.5,2.5 0 0,0 20.5,11Z";
    private const string IconList = "M3,4H21V6H3V4M3,11H21V13H3V11M3,18H21V20H3V18Z";

    private static readonly IReadOnlyList<ToolHubScenario> AllScenarios = new[]
    {
        new ToolHubScenario(
            "slow",
            "База тормозит или висит?",
            "Database slow or hanging?",
            "#F59E0B",
            IconBolt,
            new[]
            {
                new ToolHubItem(
                    "server-check", "slow",
                    "Экспресс-проверка сервера", "Express Server Check",
                    "Версии платформ, службы, порты, свободное место и давность бэкапов в HTML-отчёте",
                    "Platform versions, services, ports, disk space and backup freshness in HTML report",
                    "проверка сервер службы порты статус диагностика html",
                    IconPulse, "#10B981", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "tech-log", "slow",
                    "Технологический журнал и logcfg.xml", "Tech Log & logcfg.xml",
                    "Разбор ТЖ и конструктор logcfg.xml для блокировок, медленных SQL и утечек rphost",
                    "Tech log analysis and logcfg.xml builder for deadlocks, slow SQL and rphost leaks",
                    "тж технологический журнал logcfg sql deadlock утечки rphost",
                    IconCode, "#3B82F6", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "disk-usage", "slow",
                    "Что заняло диск", "Disk Usage",
                    "Снимки размеров кэша, журналов, копий и временных файлов без удаления",
                    "Size snapshots of cache, logs, backups and temp files without deleting anything",
                    "диск место кэш размер снимки temp",
                    IconDisk, "#F59E0B", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "process-inspector", "slow",
                    "Инспектор процессов 1С", "1C Process Inspector",
                    "Активные процессы 1cv8/rphost, потребление памяти и зависшие сеансы",
                    "Active 1cv8/rphost processes, memory usage and hung sessions",
                    "процессы rphost завис память диспетчер",
                    IconServer, "#06B6D4", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "pro-perf-trends", "slow",
                    "Тренды производительности", "Performance Trends",
                    "История метрик ТЖ, поиск деградации и сравнение периодов",
                    "Tech log metrics history, degradation detection and period comparison",
                    "тренды производительность график деградация",
                    IconChart, "#F59E0B", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProPerfTrends"),
                new ToolHubItem(
                    "pro-base-health", "slow",
                    "Монитор здоровья базы", "Base Health Monitor",
                    "Упавшие регламентные задания, очереди обменов, прогноз проблем и история",
                    "Failed scheduled jobs, exchange queues, problem forecast and history",
                    "здоровье рз регламентные обмены очередь прогноз",
                    IconPulse, "#EF4444", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProBaseHealthMonitor")
            }),

        new ToolHubScenario(
            "copy",
            "Подготовить тестовую копию и бэкапы",
            "Test copies & backups",
            "#10B981",
            IconFlask,
            new[]
            {
                new ToolHubItem(
                    "backup-scenarios", "copy",
                    "Сценарии резервного копирования", "Backup Scenarios",
                    "Резервное копирование .dt и СУБД по расписанию, хранение и проверка копий",
                    "Scheduled .dt and DBMS backups, retention and verification",
                    "бэкап резервная копия dt расписание выгрузка",
                    IconBackup, "#10B981", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "dbms-backup", "copy",
                    "Резервные копии СУБД", "DBMS Backups",
                    "Бэкап и восстановление баз PostgreSQL и MS SQL Server",
                    "Backup and restore PostgreSQL and MS SQL Server databases",
                    "субд postgresql mssql pg_dump бэкап восстановление",
                    IconDisk, "#0EA5E9", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "pro-anonymize", "copy",
                    "Обезличивание тестовой копии", "Test Copy Anonymizer",
                    "Замена ФИО, ИНН, СНИЛС (с верными КС), телефонов и счетов с защитой от продовой базы",
                    "Replace names, INN, SNILS (valid checksums), phones and accounts safely",
                    "обезличивание тестовая копия персданные фио инн снилс",
                    IconUsers, "#F59E0B", IsPro: true, WindowsOnly: true, ExternalMenuId: "ProTestCopyAnonymize"),
                new ToolHubItem(
                    "pro-env-diff", "copy",
                    "Сравнение окружений", "Environment Diff",
                    "Сверка прод и тест: версии конфигураций, расширений, настроек и платформ",
                    "Compare prod vs test: configuration versions, extensions, settings and platforms",
                    "сравнение окружений прод тест diff конфигурации",
                    IconPuzzle, "#8B5CF6", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProEnvDiff"),
                new ToolHubItem(
                    "pro-cloud-backup", "copy",
                    "Облачные копии (S3 и шифрование)", "Cloud Backups (S3)",
                    "Выгрузка зашифрованных копий в S3-совместимое хранилище и расшифровка",
                    "Encrypted backup uploads to S3-compatible storage and decryption",
                    "облако s3 шифрование облачный бэкап",
                    IconCloud, "#3B82F6", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProCloudBackup"),
                new ToolHubItem(
                    "pro-update-wizard", "copy",
                    "Обновление базы под ключ", "Turnkey Update Wizard",
                    "Автоматический конвейер: бэкап → блокировка → обновление → проверка",
                    "Automated pipeline: backup → lock → update → verify",
                    "обновление мастер под ключ cfu cf",
                    IconSparkle, "#10B981", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProUpdateWizard")
            }),

        new ToolHubScenario(
            "security",
            "Проверить безопасность, права и код",
            "Security, rights & code audit",
            "#3B82F6",
            IconShield,
            new[]
            {
                new ToolHubItem(
                    "access-audit", "security",
                    "Аудит паролей и входов", "Password & Login Audit",
                    "Пользователи без пароля, админы, видимые в списке выбора и давно не входившие",
                    "Empty-password users, admins, visible in list and inactive accounts",
                    "аудит пароли входы безопасность пользователи csv",
                    IconKey, "#10B981", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "user-rights", "security",
                    "Права и роли пользователя", "User Rights & Roles",
                    "Просмотр ролей и групп доступа, сравнение двух пользователей и экспорт",
                    "Inspect roles and access groups, compare two users and export",
                    "права роли сравнение профили доступ",
                    IconUsers, "#8B5CF6", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "event-log", "security",
                    "Журнал регистрации (ЖР)", "Event Log",
                    "Просмотр событий ИБ, фильтр ошибок, входов пользователей и выгрузка",
                    "Inspect infobase events, filter errors, logins and export",
                    "жр журнал регистрации ошибки входы события",
                    IconList, "#06B6D4", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "pro-epf-inspector", "security",
                    "Инспектор .epf / .erf до запуска", ".epf / .erf Inspector",
                    "Статический разбор обработок без выполнения: удаление данных, COM, сеть, ОС",
                    "Static inspection without execution: data deletion, COM, network, OS calls",
                    "epf erf обработка инспектор опасный код безопасность",
                    IconSearchDoc, "#F59E0B", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProEpfInspector"),
                new ToolHubItem(
                    "pro-secret-scanner", "security",
                    "Поиск секретов в коде", "Code Secret Scanner",
                    "Поиск паролей, токенов и ключей API в XML-выгрузке конфигурации и расширений",
                    "Find passwords, tokens and API keys in XML configuration & extension dumps",
                    "секреты токены пароли код xml сканер",
                    IconLock, "#EF4444", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProSecretScanner"),
                new ToolHubItem(
                    "pro-security-audit", "security",
                    "Расширенный аудит безопасности", "Extended Security Audit",
                    "Словарные пароли, подбор по ЖР, опасные настройки сервера и сравнение проверок",
                    "Dictionary passwords, brute-force in event log, risky server settings and diff",
                    "расширенный аудит подбор паролей жр сервер безопасность",
                    IconShield, "#F59E0B", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProSecurityAudit")
            }),

        new ToolHubScenario(
            "infra",
            "Кластер, пользователи, автоматизация и ИИ",
            "Cluster, users, automation & AI",
            "#8B5CF6",
            IconServer,
            new[]
            {
                new ToolHubItem(
                    "server-alerts", "infra",
                    "Мониторинг и оповещения", "Monitoring & Alerts",
                    "Отслеживание ошибок ЖР со сворачиванием повторов и отправка в Telegram",
                    "Event log monitoring with duplicate grouping and Telegram alerts",
                    "мониторинг оповещения алерты telegram повторы ошибок",
                    IconPulse, "#10B981", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "extensions", "infra",
                    "Расширения конфигураций", "Configuration Extensions",
                    "Управление .cfe расширениями, установка, снятие безопасного режима",
                    "Manage .cfe extensions, install and configure safe mode",
                    "расширения cfe безопасный режим",
                    IconPuzzle, "#0EA5E9", IsPro: false, WindowsOnly: false),
                new ToolHubItem(
                    "pro-park-dashboard", "infra",
                    "Дашборд парка баз", "Park Dashboard",
                    "Единая сводка по всем базам: статусы, версии, бэкапы и проблемные зоны",
                    "Unified overview of all infobases: status, versions, backups and issues",
                    "дашборд парк сводка все базы статус",
                    IconChart, "#3B82F6", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProParkDashboard"),
                new ToolHubItem(
                    "pro-bulk-users", "infra",
                    "Массовые пользователи", "Bulk Users",
                    "Создание из Excel/CSV, клонирование прав эталонного пользователя и перенос",
                    "Create from Excel/CSV, clone reference user rights and transfer between bases",
                    "массовые пользователи excel csv клонирование перенос",
                    IconUsers, "#F59E0B", IsPro: true, WindowsOnly: true, ExternalMenuId: "ProBulkUsers"),
                new ToolHubItem(
                    "pro-event-archive", "infra",
                    "Архив ЖР (ClickHouse / Loki)", "Event Log Archive",
                    "Быстрый поиск по архиву журнала регистрации и выгрузка в ClickHouse или Loki",
                    "Fast SQLite event log archive search and export to ClickHouse / Loki",
                    "архив жр clickhouse loki поиск логов",
                    IconDisk, "#8B5CF6", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProEventLogArchive"),
                new ToolHubItem(
                    "pro-ai-assistant", "infra",
                    "AI-ассистент 1С", "1C AI Assistant",
                    "Чат с ИИ для анализа логов, запросов, ошибок и диагностики базы",
                    "AI chat for analyzing logs, queries, errors and infobase diagnostics",
                    "ai ии ассистент чат llm нейросеть",
                    IconSparkle, "#EC4899", IsPro: true, WindowsOnly: false, ExternalMenuId: "ProAiAssistant")
            })
    };

    /// <summary>
    /// Возвращает отфильтрованные сценарии и карточки инструментов.
    /// На Linux скрывает инструменты с флагом <see cref="ToolHubItem.WindowsOnly"/>.
    /// Поиск поддерживает ошибочную раскладку RU↔EN через <see cref="KeyboardLayoutConverter"/>.
    /// </summary>
    public static IReadOnlyList<ToolHubScenario> GetScenarios(
        bool isLinux,
        string? search = null,
        string? editionFilter = FilterAll)
    {
        var normEdition = (editionFilter ?? FilterAll).Trim().ToLowerInvariant();
        var query = (search ?? string.Empty).Trim();
        var queryVariants = string.IsNullOrEmpty(query)
            ? Array.Empty<string>()
            : KeyboardLayoutConverter.ExpandQueryVariants(query);

        var result = new List<ToolHubScenario>();
        foreach (var scenario in AllScenarios)
        {
            var matched = new List<ToolHubItem>();
            foreach (var item in scenario.Items)
            {
                if (isLinux && item.WindowsOnly)
                    continue;
                if (normEdition == FilterFree && item.IsPro)
                    continue;
                if (normEdition == FilterPro && !item.IsPro)
                    continue;

                if (queryVariants.Count > 0 && !MatchesSearch(item, scenario, queryVariants))
                    continue;

                matched.Add(item);
            }

            if (matched.Count > 0)
                result.Add(scenario with { Items = matched });
        }

        return result;
    }

    private static readonly object RecentLock = new();
    private static List<string>? _recentIds;

    private static string RecentStorePath =>
        System.IO.Path.Combine(PlatformPaths.AppDataDirectory, "recent-tools.json");

    /// <summary>Запоминает запуск инструмента для секции «Недавние инструменты».</summary>
    public static void RecordUsage(string? toolId)
    {
        if (string.IsNullOrWhiteSpace(toolId))
            return;
        lock (RecentLock)
        {
            var list = LoadRecentLocked();
            list.RemoveAll(id => string.Equals(id, toolId, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, toolId);
            if (list.Count > 6)
                list.RemoveRange(6, list.Count - 6);
            try
            {
                System.IO.Directory.CreateDirectory(PlatformPaths.AppDataDirectory);
                var json = System.Text.Json.JsonSerializer.Serialize(list);
                System.IO.File.WriteAllText(RecentStorePath, json);
            }
            catch { /* сервисный кэш — не ломает запуск */ }
        }
    }

    /// <summary>Возвращает последние запускавшиеся инструменты (с учётом ОС и фильтра редакции).</summary>
    public static IReadOnlyList<ToolHubItem> GetRecentItems(bool isLinux, string? editionFilter = FilterAll, int max = 4)
    {
        var normEdition = (editionFilter ?? FilterAll).Trim().ToLowerInvariant();
        List<string> snapshot;
        lock (RecentLock)
            snapshot = new List<string>(LoadRecentLocked());

        var result = new List<ToolHubItem>();
        foreach (var id in snapshot)
        {
            var item = AllScenarios.SelectMany(s => s.Items)
                .FirstOrDefault(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase));
            if (item is null) continue;
            if (isLinux && item.WindowsOnly) continue;
            if (normEdition == FilterFree && item.IsPro) continue;
            if (normEdition == FilterPro && !item.IsPro) continue;
            result.Add(item);
            if (result.Count >= max) break;
        }
        return result;
    }

    /// <summary>Подсчитывает доступное количество инструментов (все / бесплатные / PRO) для подписей фильтров.</summary>
    public static (int All, int Free, int Pro) GetCounts(bool isLinux, string? search = null)
    {
        var all = GetScenarios(isLinux, search, FilterAll).Sum(s => s.Items.Count);
        var free = GetScenarios(isLinux, search, FilterFree).Sum(s => s.Items.Count);
        var pro = GetScenarios(isLinux, search, FilterPro).Sum(s => s.Items.Count);
        return (all, free, pro);
    }

    private static List<string> LoadRecentLocked()
    {
        if (_recentIds is not null)
            return _recentIds;
        _recentIds = new List<string>();
        try
        {
            if (System.IO.File.Exists(RecentStorePath))
            {
                var parsed = System.Text.Json.JsonSerializer.Deserialize<List<string>>(
                    System.IO.File.ReadAllText(RecentStorePath));
                if (parsed is not null)
                    _recentIds = parsed;
            }
        }
        catch { /* повреждённый кэш игнорируем */ }
        return _recentIds;
    }

    private static bool MatchesSearch(ToolHubItem item, ToolHubScenario scenario, IReadOnlyList<string> queryVariants)
    {
        var haystack = $"{item.TitleRu} {item.TitleEn} {item.DescriptionRu} {item.DescriptionEn} {item.Keywords} {scenario.TitleRu} {scenario.TitleEn}";
        foreach (var q in queryVariants)
        {
            if (haystack.Contains(q, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}

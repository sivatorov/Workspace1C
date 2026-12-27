using System.Collections.Generic;

namespace Workspace1C.Services.Licensing;

/// <summary>
/// Функции редакции ПРО (2.x, docs/pro/PRO-EDITION.md). Единый перечень: по нему строятся
/// отметки «ПРО» в меню, проверки в коде и текст окна «Лицензия».
/// Значения сохраняются только в памяти — порядок и имена можно менять без миграций.
/// </summary>
public enum ProFeature
{
    // ---- Инструменты администратора, бесплатные в 1.0.x ----

    /// <summary>Мониторинг серверов и оповещения.</summary>
    ServerAlerts,

    /// <summary>Команды Telegram-бота (/status, /tasks, /run, /alerts).</summary>
    TelegramBot,

    /// <summary>MCP-сервер для ИИ-агентов (<c>--mcp</c>).</summary>
    Mcp,

    /// <summary>Миграция баз между кластерами 1С.</summary>
    ClusterMigration,

    /// <summary>Тестовый контур: «Развернуть тестовую копию».</summary>
    TestDeploy,

    /// <summary>Массовая загрузка конфигурации из .cf по списку баз.</summary>
    MassLoadCf,

    // ---- Новые функции 2.x (модули из приватного репозитория Workspace1C.Pro) ----

    /// <summary>Конвейеры обслуживания из готовых шагов.</summary>
    Pipelines,

    /// <summary>Консоль запросов по нескольким базам.</summary>
    MultiBaseQuery,

    /// <summary>Сравнение окружения двух баз (пользователи, роли, расширения, регламенты).</summary>
    EnvironmentDiff,

    /// <summary>Автотесты (Vanessa Automation / YAXUnit) в тестовом контуре.</summary>
    AutoTests,

    /// <summary>Тренды производительности по технологическому журналу.</summary>
    PerformanceTrends,

    /// <summary>Журнал аудита действий программы.</summary>
    AuditLog,

    /// <summary>Резервные копии в S3-совместимые хранилища и шифрование копий.</summary>
    CloudBackup,

    /// <summary>
    /// Мастер «Обновление базы под ключ» (A1, волна 2.x): пошаговое обновление
    /// выбранных баз в один проход — проверка релиза, блокировка сеансов и РЗ,
    /// резервная копия DT, обновление конфигурации, снятие блокировок, откат.
    /// </summary>
    UpdateWizard,

    /// <summary>
    /// Событийная автоматизация «если→то» (A2, волна 2.x): движок правил
    /// «событие → условие → действие» — триггеры из мониторинга, аудита и
    /// расписания, условия с порогами и окном времени, действия (уведомление,
    /// конвейер, блокировка/снятие блокировок сеансов, перезапуск службы, аудит)
    /// с сухим прогоном, ограничением частоты и защитой от петель.
    /// </summary>
    EventAutomation,

    /// <summary>
    /// Дашборд состояния парка баз (C1, волна 2.x): единый экран по всем базам —
    /// доступность, последняя копия, размер и рост, прогноз места, инциденты,
    /// критичность/SLA, фильтр «только проблемы» и переход к базе/окну источника.
    /// Опирается на «Центр обслуживания», историю размеров и прогноз диска.
    /// </summary>
    ParkDashboard,

    /// <summary>
    /// Авто-отчёты по расписанию (C2, волна 2.x): периодическое формирование
    /// отчёта о состоянии парка (сводка, проблемы, копии, размеры/рост, инциденты)
    /// в PDF (собственный минимальный PDF-writer без внешних SDK) и HTML,
    /// доставка через существующие каналы (почта/Telegram/системные) и хранение
    /// N последних отчётов в каталоге профиля.
    /// </summary>
    ScheduledReports,

    /// <summary>
    /// Роли и разграничение прав (G1, волна 2.x): модель ролей (Оператор /
    /// Администратор / Аудитор / Согласующий и пользовательские), матрица прав по
    /// операциям (запуск, обслуживание, опасные операции, аудит, настройки),
    /// сопоставление пользователя ОС роли и единый гейт опасных операций через
    /// чистый движок проверки прав (RolePermissionEngine).
    /// </summary>
    Roles,

    /// <summary>
    /// Согласование опасных операций по принципу «четырёх глаз» (G2, волна 2.x):
    /// опасная операция создаёт запрос на согласование, второй участник (роль
    /// «Согласующий») подтверждает или отклоняет с причиной; до подтверждения
    /// операция не выполняется. Конечный автомат ApprovalWorkflow, очередь
    /// запросов, срок и статусы; хранение — в каталоге профиля.
    /// </summary>
    Approval,

    /// <summary>
    /// AI-ассистент администратора (J1, волна 2.x): диалоговый ассистент поверх
    /// MCP-сервера — диагностика по фактам о базах (мониторинг, аудит, техжурнал,
    /// состояние/доступность) с маскированием секретов и ПДн, OpenAI-совместимый
    /// HTTP-клиент LLM (без внешних SDK), диспетчер вызовов инструментов (опасные
    /// действия не выполняются автоматически — только предлагаются через гейт),
    /// генерация черновиков конвейера и запроса по описанию на естественном языке.
    /// </summary>
    AiAssistant,

    /// <summary>
    /// Проверка и диагностика файла ibases.v8i (волна 2.x): разбор списка баз и поиск
    /// проблем — пустые имена секций, дубли имён/ID/строк подключения, битые пути
    /// файловых баз, «осиротевшие» ссылки на группы; безопасное применение выбранных
    /// исправлений с резервной копией и предупреждением о потере комментариев.
    /// Реализуется модулем ПРО IbasesDiagnostics.
    /// </summary>
    IbasesDiagnostics,

    /// <summary>
    /// Дополнительные отчёты и обработки БСП (волна 2.x): работа со справочником
    /// «ДополнительныеОтчетыИОбработки» внутри базы — список/поиск, загрузка и выгрузка
    /// epf/erf, обмен через XML, отображение публикации и версий.
    /// Реализуется модулем ПРО BspReports.
    /// </summary>
    BspReports,

    /// <summary>
    /// Обезличивание тестовой копии: шаг мастера развёртывания тестовой копии и отдельное
    /// окно — замена ФИО, ИНН, СНИЛС (с верными контрольными суммами), телефонов, почты и
    /// счетов по правилам метаданных с предпросмотром, протоколом и запретом запуска на
    /// базе, не помеченной как копия. Реализуется модулем ПРО TestCopyAnonymize.
    /// </summary>
    TestCopyAnonymize,

    /// <summary>
    /// Расширенный аудит безопасности: словарные и совпадающие с именем пароли (Windows/COM),
    /// подбор паролей по ЖР, опасные настройки сервера 1С и сравнение с прошлой проверкой.
    /// Пароли не выводятся и не сохраняются. Реализуется модулем ПРО SecurityAuditPro.
    /// </summary>
    SecurityAuditPro,

    /// <summary>
    /// Проверка внешних обработок и отчётов (.epf/.erf) перед запуском: статический разбор
    /// V8-контейнера без выполнения кода, поиск удаления данных, COM, запуска программ и
    /// сетевых вызовов, вердикт с указанием модулей и строк. Реализуется модулем ПРО EpfInspector.
    /// </summary>
    EpfInspector,

    /// <summary>
    /// Поиск секретов в коде по XML-выгрузке конфигурации и расширений 1С: пароли, токены,
    /// ключи API, заголовки Authorization, приватные ключи; найденные значения всегда
    /// маскируются. Реализуется модулем ПРО SecretScanner.
    /// </summary>
    SecretScanner,

    /// <summary>
    /// Массовые пользователи ИБ (только Windows/COM): создание из Excel/CSV, клонирование
    /// прав эталонного пользователя, перенос между базами; обязательный предпросмотр,
    /// подтверждение и журнал аудита. Реализуется модулем ПРО BulkUsers.
    /// </summary>
    BulkUsers,

    /// <summary>
    /// Монитор здоровья базы: упавшие регламентные задания, очереди планов обмена,
    /// прогноз проблем по трендам и история снимков. Реализуется модулем ПРО BaseHealthMonitor.
    /// </summary>
    BaseHealthMonitor,

    /// <summary>
    /// Архив журнала регистрации: локальная индексированная база SQLite с быстрым
    /// поиском и пакетной выгрузкой во внешние системы (ClickHouse или Grafana Loki).
    /// Реализуется модулем ПРО EventLogArchive.
    /// </summary>
    EventLogArchive
}

/// <summary>Метаданные функций ПРО: ключи локализации названий.</summary>
public static class ProFeatures
{
    private static readonly HashSet<ProFeature> ImplementedFeatures = new();
    private static readonly object Sync = new();

    /// <summary>
    /// Явный перечень функций публичного ядра (были в 1.0.x, остаются бесплатными в 1.x).
    /// Намеренно не зависит от порядка значений <see cref="ProFeature"/>: добавление новых
    /// 2.x-функций в enum не должно случайно расширять бесплатный набор.
    /// </summary>
    private static readonly HashSet<ProFeature> PublicCore = new()
    {
        ProFeature.ServerAlerts,
        ProFeature.TelegramBot,
        ProFeature.Mcp,
        ProFeature.ClusterMigration,
        ProFeature.TestDeploy,
        ProFeature.MassLoadCf
    };

    /// <summary>Все функции ПРО в порядке показа в окне «Лицензия».</summary>
    public static IReadOnlyList<ProFeature> All { get; } = (ProFeature[])System.Enum.GetValues(typeof(ProFeature));

    /// <summary>Ключ локализации названия функции: <c>Pro.Feature.&lt;Имя&gt;</c>.</summary>
    public static string TitleKey(ProFeature feature) => "Pro.Feature." + feature;

    /// <summary>
    /// Функция реализована в публичном коде (была в 1.0.x). Остальные существуют только
    /// в официальной сборке с модулями из приватного репозитория.
    /// </summary>
    public static bool IsInPublicCore(ProFeature feature) => PublicCore.Contains(feature);

    /// <summary>
    /// Отмечает функцию как реализованную. Вызывается модулем ПРО при регистрации
    /// (<c>RegisterProModules</c>): в бесплатной сборке без модуля функция остаётся
    /// «в разработке». Повторный вызов идемпотентен.
    /// </summary>
    public static void MarkImplemented(ProFeature feature)
    {
        lock (Sync)
            ImplementedFeatures.Add(feature);
    }

    /// <summary>Сбрасывает реестр реализованных функций (тесты).</summary>
    internal static void ResetImplemented()
    {
        lock (Sync)
            ImplementedFeatures.Clear();
    }

    /// <summary>
    /// Функция реализована: публичное ядро (было в 1.0.x) или модуль ПРО,
    /// отметивший себя через <see cref="MarkImplemented"/>. Не влияет на
    /// <see cref="EditionService.Has"/>: реализованность и доступность по лицензии —
    /// разные признаки.
    /// </summary>
    public static bool IsImplemented(ProFeature feature)
    {
        if (IsInPublicCore(feature))
            return true;
        lock (Sync)
            return ImplementedFeatures.Contains(feature);
    }

    /// <summary>
    /// Ключ локализации статуса функции: «доступна» (реализована) или
    /// «в разработке» (пока только в перечне).
    /// </summary>
    public static string StatusKey(ProFeature feature) =>
        IsImplemented(feature) ? "Pro.FeatureStatus.Available" : "Pro.FeatureStatus.InDevelopment";

    /// <summary>
    /// Честный статус функции для окна «Лицензия» с учётом доступности:
    /// <c>Available</c> — доступна по лицензии; <c>OfficialBuildOnly</c> — новая 2.x
    /// в публичной сборке (кода функции нет, «только в официальной сборке»);
    /// <c>InDevelopment</c> — в официальной сборке ещё не реализована;
    /// <c>RequiresKey</c> — есть в сборке, но нужен ключ.
    /// </summary>
    public static string StatusKey(ProFeature feature, bool available)
    {
        if (available)
            return "Pro.FeatureStatus.Available";
        if (!IsInPublicCore(feature) && !EditionService.HasProModules)
            return "Pro.FeatureStatus.OfficialBuildOnly";
        if (!IsImplemented(feature))
            return "Pro.FeatureStatus.InDevelopment";
        return "Pro.FeatureStatus.RequiresKey";
    }

    /// <summary>
    /// Ссылка на раздел «ПРО-версия» README репозитория (справочная кнопка
    /// «Подробнее в README» окна «Как купить ПРО-версию»).
    /// </summary>
    public const string BuyUrl = "https://github.com/sivatorov/Workspace1C#-про-версия";

    /// <summary>
    /// Telegram-канал проекта (контакты покупки: кнопка «Открыть Telegram»
    /// окна «Как купить ПРО-версию»). Личных реквизитов оплаты в приложении нет —
    /// оплата обсуждается в канале.
    /// </summary>
    public const string TelegramUrl = "https://t.me/Workspace1C";

    /// <summary>
    /// Issues репозитория (контакты покупки: кнопка «Открыть Issues»
    /// окна «Как купить ПРО-версию»).
    /// </summary>
    public const string IssuesUrl = "https://github.com/sivatorov/Workspace1C/issues";
}

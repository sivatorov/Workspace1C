using System;
using System.Threading;
using System.Threading.Tasks;

namespace Workspace1C.Services.Audit;

/// <summary>Источник действия в журнале аудита.</summary>
public static class AuditSources
{
    public const string Ui = "UI";
    public const string Scheduler = "Scheduler";
    public const string Cli = "CLI";
    public const string Telegram = "Telegram";
    public const string Mcp = "MCP";
    public const string Pipeline = "Pipeline";

    /// <summary>Источник: мастер «Обновление базы под ключ» (UpdateWizard).</summary>
    public const string UpdateWizard = "UpdateWizard";

    /// <summary>Источник: событийная автоматизация «если→то» (EventAutomation).</summary>
    public const string EventAutomation = "EventAutomation";

    /// <summary>Источник: дашборд состояния парка баз (ParkDashboard, C1).</summary>
    public const string ParkDashboard = "ParkDashboard";

    /// <summary>Источник: авто-отчёты по расписанию (ScheduledReports, C2).</summary>
    public const string ScheduledReports = "ScheduledReports";

    /// <summary>Источник: роли, права и согласование операций (Governance, G1/G2).</summary>
    public const string Governance = "Governance";

    /// <summary>Источник: AI-ассистент администратора (AiAssistant, J1).</summary>
    public const string AiAssistant = "AiAssistant";
}

/// <summary>Действия журнала аудита (стабильные коды — сохраняются в файлах журнала).</summary>
public static class AuditActions
{
    public const string ExtensionInstall = "extension.install";
    public const string ExtensionDelete = "extension.delete";
    public const string DtRestore = "dt.restore";
    public const string DtDump = "dt.dump";
    public const string CfLoad = "cf.load";
    public const string InfobaseAdd = "infobase.add";
    public const string InfobaseRemove = "infobase.remove";
    public const string SessionUnlock = "session.unlock";
    public const string ConfigUpdate = "config.update";
    public const string CfMassLoad = "cf.massload";
    public const string TestDeploy = "testdeploy.run";
    public const string ScheduledTaskRun = "task.run";
    public const string SessionTerminate = "session.terminate";
    public const string ServerInfobaseDrop = "server.infobase.drop";
    public const string IbUserChange = "ibuser.change";
    public const string TelegramCommand = "telegram.command";
    public const string McpToolCall = "mcp.tool";
    public const string CliCommand = "cli.command";
    public const string LicenseActivate = "license.activate";
    public const string LicenseDeactivate = "license.deactivate";
    public const string ExternalProcessingsLoad = "extproc.load";
    public const string ExternalProcessingLaunch = "extproc.launch";

    // ---- Модули ПРО 2.x (docs/plans/plan-v2-pro-modules.md) ----

    /// <summary>Прогон конвейера обслуживания (Pipelines).</summary>
    public const string PipelineRun = "pipeline.run";

    /// <summary>Отдельный шаг конвейера (Pipelines).</summary>
    public const string PipelineStep = "pipeline.step";

    /// <summary>Запрос по нескольким базам (MultiBaseQuery).</summary>
    public const string QueryRun = "query.run";

    /// <summary>Сравнение окружения баз (EnvironmentDiff).</summary>
    public const string EnvDiffRun = "envdiff.run";

    /// <summary>Прогон автотестов (AutoTests).</summary>
    public const string AutoTestRun = "autotest.run";

    /// <summary>Снимок трендов производительности (PerformanceTrends).</summary>
    public const string PerfSnapshot = "perf.snapshot";

    /// <summary>Загрузка резервной копии во внешнее хранилище (CloudBackup).</summary>
    public const string CloudUpload = "cloud.upload";

    /// <summary>Расшифровка резервной копии (CloudBackup).</summary>
    public const string CloudDecrypt = "cloud.decrypt";

    /// <summary>Прогон мастера «Обновление базы под ключ» (UpdateWizard).</summary>
    public const string UpdateWizardRun = "updatewizard.run";

    /// <summary>Отдельный шаг мастера обновления (UpdateWizard).</summary>
    public const string UpdateWizardStep = "updatewizard.step";

    /// <summary>Срабатывание правила событийной автоматизации (EventAutomation).</summary>
    public const string EventRuleFired = "eventrule.fired";

    /// <summary>Действие, выполненное правилом автоматизации (EventAutomation).</summary>
    public const string EventRuleAction = "eventrule.action";

    /// <summary>Открытие дашборда состояния парка баз (ParkDashboard, C1).</summary>
    public const string DashboardOpened = "dashboard.opened";

    /// <summary>Формирование отчёта о состоянии парка (ScheduledReports, C2).</summary>
    public const string ReportGenerated = "report.generated";

    /// <summary>Доставка отчёта о состоянии парка по каналу (ScheduledReports, C2).</summary>
    public const string ReportDelivered = "report.delivered";

    /// <summary>Изменение роли или матрицы прав (Governance, G1).</summary>
    public const string RoleChanged = "role.changed";

    /// <summary>Создан запрос на согласование опасной операции (Governance, G2).</summary>
    public const string ApprovalRequested = "approval.requested";

    /// <summary>Опасная операция согласована вторым участником (Governance, G2).</summary>
    public const string ApprovalGranted = "approval.granted";

    /// <summary>Опасная операция отклонена (Governance, G2).</summary>
    public const string ApprovalDenied = "approval.denied";

    /// <summary>Запрос к AI-ассистенту администратора (AiAssistant, J1).</summary>
    public const string AiRequest = "ai.request";

    /// <summary>Вызов инструмента диспетчером AI-ассистента (AiAssistant, J1).</summary>
    public const string AiToolCall = "ai.toolcall";

    /// <summary>Диагностика и применение исправлений файла ibases.v8i (IbasesDiagnostics).</summary>
    public const string IbasesDiag = "ibases.diag";

    /// <summary>Загрузка элемента в справочник доп. отчётов и обработок БСП (BspReports).</summary>
    public const string BspLoad = "bsp.load";

    /// <summary>Выгрузка элемента из справочника доп. отчётов и обработок БСП (BspReports).</summary>
    public const string BspUnload = "bsp.unload";

    /// <summary>Открытие окна модуля доп. отчётов и обработок БСП (BspReports).</summary>
    public const string BspOpened = "bsp.opened";
}

/// <summary>Событие журнала аудита.</summary>
/// <param name="Time">Локальное время события.</param>
/// <param name="Actor">Пользователь ОС и, если доступен, активный профиль приложения.</param>
/// <param name="Source">Источник: <see cref="AuditSources"/>.</param>
/// <param name="Action">Код действия: <see cref="AuditActions"/>.</param>
/// <param name="Target">Объект действия (база, сервер, задание).</param>
/// <param name="Success">Действие выполнено успешно.</param>
/// <param name="Details">Подробности (без паролей).</param>
public sealed record AuditEvent(DateTime Time, string Actor, string Source, string Action, string Target,
    bool Success, string Details);

/// <summary>
/// Точка записи журнала аудита (редакция ПРО, функция <c>AuditLog</c>). Публичный код
/// сообщает о значимых действиях; сам журнал (хранение, окно, оповещения) реализует
/// модуль ПРО, подписываясь на <see cref="Sink"/>. Без модуля или без лицензии вызовы
/// ничего не делают. Ошибка приёмника никогда не ломает основное действие.
/// </summary>
public static class AuditHub
{
    /// <summary>Приёмник событий (модуль журнала аудита). null — журнал не подключён.</summary>
    public static Action<AuditEvent>? Sink { get; set; }

    /// <summary>Источник по умолчанию для текущего процесса (CLI/MCP переопределяют при старте).</summary>
    public static string DefaultSource { get; set; } = AuditSources.Ui;

    private static readonly AsyncLocal<string?> OperationSource = new();

    internal static string CurrentSource => OperationSource.Value ?? DefaultSource;

    internal static async Task<T> WithSourceAsync<T>(string source, Func<Task<T>> operation)
    {
        var previous = OperationSource.Value;
        OperationSource.Value = source;
        try { return await operation().ConfigureAwait(false); }
        finally { OperationSource.Value = previous; }
    }

    /// <summary>Записывает событие (если журнал подключён).</summary>
    public static void Write(string action, string target, bool success, string? details = null, string? source = null)
    {
        var sink = Sink;
        if (sink is null)
            return;
        try
        {
            var actor = string.IsNullOrEmpty(Environment.UserDomainName) || Environment.UserDomainName == Environment.MachineName
                ? Environment.UserName
                : Environment.UserDomainName + "\\" + Environment.UserName;
            var profile = AppServices.TryGetService<IProfileService>()?.CurrentProfile?.Name;
            if (!string.IsNullOrWhiteSpace(profile))
                actor += " (" + profile + ")";
            sink(new AuditEvent(DateTime.Now, actor, source ?? CurrentSource, action ?? string.Empty,
                target ?? string.Empty, success, MaskSecrets(details ?? string.Empty)));
        }
        catch
        {
            // Журнал аудита не должен ломать действие, о котором сообщает.
        }
    }

    /// <summary>Маскирует пароли СУБД, rac и хранилища в подробностях события.</summary>
    internal static string MaskSecrets(string text)
    {
        var masked = SensitiveDataMasker.MaskDbPassword(text);
        masked = SensitiveDataMasker.MaskRacPassword(masked);
        return SensitiveDataMasker.MaskRepositoryPassword(masked) ?? string.Empty;
    }
}

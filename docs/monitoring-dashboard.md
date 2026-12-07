# Дашборд мониторинга «светофор» (ядро)

В проект Workspace1C добавлено чистое ядро дашборда мониторинга баз 1С в стиле
проекта («чистые сервисы» без UI-зависимостей + xUnit-тесты). Ядро дополняет
существующие блоки мониторинга (rac-монитор серверов, ТЖ, лицензии, задания,
оповещения) единой моделью метрик, порогов и «светофора».

## Добавленные файлы

| Файл | Назначение |
|---|---|
| `Workspace1C/Models/MonitoringDashboardModels.cs` | Модели: группы метрик, важность, правила, замеры, состояние базы, снимок дашборда, алерты и уведомления |
| `Workspace1C/Services/Monitoring/MetricCatalog.cs` | Справочник метрик: группа, название, направление ухудшения, состав групп |
| `Workspace1C/Services/Monitoring/MonitoringRuleEvaluator.cs` | Оценка порогов: операторы, важность, удержание условия, «худшая» важность |
| `Workspace1C/Services/Monitoring/DashboardStatusCalculator.cs` | Расчёт «светофора»: база → группы → причина, учёт порогов и активных алертов |
| `Workspace1C/Services/Monitoring/MonitoringAlertEngine.cs` | Движок оповещений: firing/resolved, антидребезг (`ForDuration`), дедупликация, подавление повторов |

Тесты: `Workspace1C.Tests/MonitoringRuleEvaluatorTests.cs`,
`MetricCatalogTests.cs`, `DashboardStatusCalculatorTests.cs`,
`MonitoringAlertEngineTests.cs` (29 тестов, все проходят).

## Связь с существующими сервисами

Ядро не зависит от источников данных: вызывающая сторона формирует
`MonitoringSample` из уже имеющихся сервисов проекта:

- `IRacClient` — сеансы, процессы, соединения, блокировки (`GetLocksAsync`),
  задания (`GetJobsAsync`), лицензированные сеансы (`GetLicensedSessionsAsync`);
- `TechLogParser` / `TechLogAnalyzer` — длительные операции и ошибки ТЖ;
- `EventLog*` — ошибки журнала регистрации;
- `LicenseManager` / `RingLicenseService` — свободные лицензии;
- `DiskFreeSpaceHelper` / `DiskForecastService` — место и рост на дисках.

## Пример использования

```csharp
// 1. Собираем замеры из rac/ТЖ/ОС за окно опроса.
var samples = new List<MonitoringSample>
{
    new("ib.open", 1, DateTimeOffset.Now, InfobaseId: "UT"),
    new("os.cpu.load", 92, DateTimeOffset.Now, Host: "srv-app-01"),
    new("db.lock.wait_sec", 45, DateTimeOffset.Now, InfobaseId: "UT")
};

// 2. Правила (пороги) — из настроек мониторинга.
var rules = new[]
{
    new MonitoringRule("CPU", "os.cpu.load", MonitoringOperator.GreaterThan, 70, 90),
    new MonitoringRule("Блокировка", "db.lock.wait_sec", MonitoringOperator.GreaterThan, 10, 60,
        SilencePeriod: TimeSpan.FromMinutes(30))
};

// 3. Светофор для главного экрана.
var dashboard = DashboardStatusCalculator.Compute(
    infobases: new[] { new MonitoringInfobaseRef("UT", "УТ", "srv-app-01") },
    samples: samples, rules: rules);

// 4. Движок оповещений — уведомления к отправке через INotificationService.
var engine = new MonitoringAlertEngine();
var notifications = engine.Evaluate(samples, rules, DateTimeOffset.Now);
```

## Следующий шаг: экран «светофор»

Презентационная часть (окно с таблицей «база × группа») добавляется по образцу
существующего монитора серверов:

1. `MonitoringDashboardViewModel` — формирует строки из
   `DashboardStatusCalculator.Compute(...)`; платформенный код без изменений,
   вью-модель чистая (данные — `MonitoringInfobaseStatus`).
2. Окна — тонкие обёртки: WPF `Views/MonitoringDashboardWindow.xaml` и Avalonia
   `Views/MonitoringDashboardWindow.Avalonia.cs` (+ `.axaml`).
3. Вход — команда в `MainViewModel` (пункт меню «Серверы 1С → Мониторинг
   (светофор)»), по аналогии с `ServerMonitorWindow`/`ServerAlertsViewModel`.
4. Отправка уведомлений — через существующий `INotificationService`
   (системное уведомление, Telegram, email), формат текста — из
   `MonitoringNotification` и `LocalizationManager.T`.

## Соответствие дизайн-документу

Полный дизайн (метрики, пороги, макет, план внедрения) —
`docs/1c-monitoring/README.md` и `docs/1c-monitoring/roadmap.md`.
Ключевые метрики и пороги из `docs/1c-monitoring/sql/seed_alert_rules.sql`
перенесены в справочник `MetricCatalog` и тестовые наборы.

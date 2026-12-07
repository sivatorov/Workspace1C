## Workspace 1C 1.0.1.159

> **Версия: 1.0.1.159.** Дата выпуска: **7 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» относятся к релизной сборке и обновляются
> отдельной задачей (T3); ассеты GitHub Release собирает CI по тегу, и они могут отличаться
> побайтово.

Релиз добавляет чистое ядро дашборда мониторинга баз 1С «светофор» — единую модель метрик,
порогов и «светофора», дополняющую существующие блоки мониторинга (rac-монитор серверов, ТЖ,
лицензии, задания, оповещения). Ядро не зависит от источников данных и UI: вызывающая сторона
формирует `MonitoringSample` из уже имеющихся сервисов проекта, а готовый «светофор» и
уведомления получает на выходе.

### Добавлено

**Ядро дашборда мониторинга баз 1С «светофор» (Windows/WPF и Linux/Avalonia).**

- `MonitoringDashboardModels` — модели: группы метрик, важность, правила, замеры, состояние
  базы, снимок дашборда, алерты и уведомления.
- `MetricCatalog` — справочник метрик: группа, название, направление ухудшения, состав групп.
- `MonitoringRuleEvaluator` — оценка порогов: операторы, важность, удержание условия,
  «худшая» важность.
- `DashboardStatusCalculator` — расчёт «светофора»: база → группы → причина, учёт порогов и
  активных алертов.
- `MonitoringAlertEngine` — движок оповещений: события firing/resolved, антидребезг
  (`ForDuration`), дедупликация, подавление повторов (`SilencePeriod`).

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| Ядро дашборда мониторинга «светофор» (метрики, пороги, светофор) | да | да |
| Движок оповещений (firing/resolved, антидребезг, дедупликация, `SilencePeriod`) | да | да |

Ядро — чистые сервисы без UI-зависимостей; платформенная часть (экран «светофор») появится
следующими шагами.

### Ссылки

- Документация: [`docs/monitoring-dashboard.md`](docs/monitoring-dashboard.md).
- Релиз: [`v1.0.1.159`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.159) (публикуется отдельной задачей).

### Тесты

- `MonitoringRuleEvaluatorTests`, `MonitoringAlertEngineTests`, `MetricCatalogTests`,
  `DashboardStatusCalculatorTests` — 29 тестов, все зелёные (проверено в задаче T1).
- Полный прогон Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia (`-p:ForceLinux=true`)
  — фиксируются в задаче T4.

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Точные
размеры и SHA-256 для `v1.0.1.159` проставляет релизная сборка (задача T3); ассеты GitHub
Release `v1.0.1.159` собирает CI по тегу, и они могут отличаться побайтово — ориентиром
служат опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | обновляется релизной сборкой | обновляется релизной сборкой | `FileVersion` = `1.0.1.159`, `--license-info --json` → `proModules=true` |
| Linux x64 | `Workspace1C-linux-x64` | обновляется релизной сборкой | обновляется релизной сборкой | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.159` в метаданных сборки, `HasProModules=true` |

Команды сборки (из каталога проекта `Workspace1C/`):

```powershell
# Windows (WPF, win-x64, self-contained, модули ПРО)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-windows-single-file.ps1 -Configuration Release
```

```bash
# Linux (Avalonia, linux-x64, self-contained, модули ПРО; кросс-сборка из Windows)
FORCE_LINUX=1 bash ./build-linux-single-file.sh Release
```

```powershell
# Linux (Avalonia, linux-x64) — кросс-сборка из Windows без bash/WSL (те же свойства)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-linux-single-file.ps1 -Configuration Release
```

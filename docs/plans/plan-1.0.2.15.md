# План релиза Workspace 1C v1.0.2.15

Дата планирования: **2026-12-12**. Базовая версия: **1.0.2.14** → целевая **1.0.2.15**
(увеличивается **только последнее число** и **ровно один раз**, в самом конце).

Область: две **новые** функции редакции ПРО (2.x), которых сейчас нет в программе,
позаимствованные по мотивам инструмента с Infostart
«Стартер 1С: запуск, пользователи, кэш, DT/CF и демо-базы»
(<https://infostart.ru/1c/tools/2679314/>):

- **(а)** Проверка/диагностика файла `ibases.v8i` — ПРО-модуль `IbasesDiagnostics`;
- **(б)** Дополнительные отчёты и обработки БСП — ПРО-модуль `BspReports`.

Плюс релизный цикл: **(в)** версия + `CHANGELOG` + `README` + `rel_notes` + текст Telegram,
**(г)** сборка ровно одного исполняемого файла на платформу, **(д)** публикация
(ПРО → публичный → тег → релиз), **(е)** однократная новость в Telegram.

> **Режим планирования.** Этот документ создан в режиме `architect`. Код, версия,
> `CHANGELOG`/`README` на этапе планирования **не менялись**; выполнялись только чтение
> файлов и read-only анализ. В текущей конфигурации инструмент `execute_command`
> недоступен, поэтому команды `git`/`gh` ниже приведены как **проверочные** — их
> выполняет исполнитель в режиме `code`. Факты о репозиториях взяты из документации
> проекта ([`docs/1c-monitoring/release-plan.md`](../../../docs/1c-monitoring/release-plan.md:1)).

---

## 1. Анализ инструмента-источника (Infostart 2679314)

Инструмент — десктопный стартер/администратор 1С. Для нашего цикла релевантны два его
раздела (текст страницы отдаётся в cp1251, формулировки восстановлены по смыслу):

| Раздел Infostart | Что делает | Наш аналог |
|---|---|---|
| §6 «Дополнительные отчёты и обработки БСП» | Список элементов справочника доп. отчётов/обработок; поиск по имени/представлению/комментарию; загрузка и выгрузка `epf`/`erf`; обмен через XML; отображение опубликованных элементов и версий | **(б)** ПРО-модуль `BspReports` |
| §9 «Проверка `ibases.v8i`» | Пустые имена баз, дубли имён, дубли ID, повторяющиеся строки подключения, битые пути файловых баз; выбор исправлений; резервная копия перед сохранением; предупреждение о потере комментариев | **(а)** ПРО-модуль `IbasesDiagnostics` |

Прочие разделы источника (запуск/пользователи/кэш/DT/CF/демо-базы, диагностика лицензий,
настройка ключей) **вне области** этого релиза — в программе уже есть соответствующий
функционал (мониторинг, пользователи, кэш, DT/CF, тестовый контур).

---

## 2. Текущее состояние (проверено по коду)

| Параметр | Значение |
|---|---|
| Публичный репозиторий | `g:/h/Workspace1C` → <https://github.com/sivatorov/Workspace1C> (MIT); git-корень релизного коммита — `g:/h/Workspace1C/Workspace1C` (ветка `main`) |
| Приватный репозиторий | `g:/h/Workspace1C/Workspace1C.Pro` → <https://github.com/sivatorov/Workspace1C.Pro> |
| Текущая версия | **1.0.2.14** — 4 свойства в [`Workspace1C.csproj`](../../Workspace1C/Workspace1C.csproj:62) |
| Точка входа ПРО | [`src/ProModules.cs`](../../../Workspace1C.Pro/src/ProModules.cs:1) → `AppServices.RegisterProModules` |
| Перечень функций ПРО | [`ProFeature.cs`](../../Workspace1C/Services/Licensing/ProFeature.cs:10) (enum) + `ProFeatures.MarkImplemented` |
| Ключи названий функций | [`Localization/Languages/ru.json`](../../Workspace1C/Localization/Languages/ru.json:5036), [`en.json`](../../Workspace1C/Localization/Languages/en.json:5036) (`Pro.Feature.<Имя>`) |
| Меню ПРО | `UtilitiesMenuCatalog.RegisterExternal(item, execute)`, подгруппа `GroupProServices` ([`UtilitiesMenuCatalog.cs`](../../Workspace1C/Services/UtilitiesMenuCatalog.cs:606)) |
| Парсинг `ibases.v8i` | [`IbaseEntry`](../../Workspace1C/Services/IbasesV8iEntry.cs:37) (внутренний тип — доступен ПРО-модулям, т.к. компилируются в ту же сборку), [`IbasesV8iImporter`](../../Workspace1C/Services/IbasesV8iImporter.cs:31), [`IbasesV8iExporter`](../../Workspace1C/Services/IbasesV8iExporter.cs:32) |
| COM-операции (Windows) | [`ComScriptRunner`](../../Workspace1C/Services/ComScriptRunner.cs:79) — используется `MultiBaseQuery`, `EnvironmentDiff`, `InfobaseUsersService`, `ScheduledJobsService` |
| Аудит | [`AuditHub.Write`](../../Workspace1C/Services/Audit/AuditHub.cs:1) + константы `AuditActions` |
| Хранение данных | `FeatureDataStore` (JSON в каталоге профиля) |
| Сборка Windows | [`build-windows-single-file.ps1`](../../Workspace1C/build-windows-single-file.ps1:1) → `dist/win-x64/Workspace1C.exe` |
| Сборка Linux | [`build-linux-single-file.sh`](../../Workspace1C/build-linux-single-file.sh:1) / `build-linux-single-file.ps1` → `dist/linux-x64/Workspace1C` |
| CI релиза | [`release.yml`](../../Workspace1C/.github/workflows/release.yml:1) — jobs `validate`/`windows`/`linux`/`release` |
| Тесты ПРО | `Workspace1C.Pro/tests/Workspace1C.Pro.Tests/` (образец — `ParkDashboardTests.cs`) |
| Образцы планов | [`docs/plan-v1.0.1.96.md`](../../docs/plan-v1.0.1.96.md:1), [`docs/1c-monitoring/release-plan.md`](../../../docs/1c-monitoring/release-plan.md:1) |

### 2.1. Границы редакций (важно, чтобы не задеть бесплатное)

Согласно [`docs/pro/PRO-EDITION.md`](../../docs/pro/PRO-EDITION.md:1):

- новые функции 2.x пишутся **только** в приватном `Workspace1C.Pro`, требуют ключ `major=1`,
  вкомпилированы в основную сборку и закрыты лицензией;
- «внешние отчёты и обработки **по списку баз** (issue #91)» — **остаются бесплатными**.
  Функция **(б)** этого не касается: она управляет содержимым справочника
  `ДополнительныеОтчетыИОбработки` **БСП** внутри базы (list/search/load/unload/XML),
  а не запускает `epf` по списку баз. Пересечение недопустимо — в T1 это проверяется.

### 2.2. Baseline (T1, выполнено 2026-12-12)

| Проверка | Результат |
|---|---|
| git-корень публичного | `G:/h/Workspace1C/Workspace1C`, remote `origin` → `github.com/sivatorov/Workspace1C.git`, ветка `main` |
| git-корень ПРО | `G:/h/Workspace1C/Workspace1C.Pro`, remote `origin` → `github.com/sivatorov/Workspace1C.Pro.git`, ветка `main` |
| SDK | .NET `10.0.403` |
| Версия | `1.0.2.14` (не изменялась) |
| ПРО в сборке | `HasProModules=true`, `ProSourceDirFull` = `…\Workspace1C.Pro\src\` |
| Тесты ядра | `9679` пройдено, `0` упало |
| Тесты ПРО | `287` пройдено, `0` упало |
| Сборка Release (Windows/WPF) | 0 ошибок |
| Сборка Release `-p:ForceLinux=true` (Avalonia) | 0 ошибок |
| Дубли функций | `IbasesDiagnostics`/`BspReports` в коде отсутствуют (только план); #91 — это массовые DT/CF, пересечения нет |

---

## 3. Ключевые правила релиза (обязательны)

1. **Каждый пункт — отдельная задача** (`new_task`), реализация — в режиме `code`.
   Планирование — в режиме `architect` (эта задача).
2. **Версия увеличивается только последним числом и ровно один раз** — после всех
   изменений: `1.0.2.14 → 1.0.2.15` в 4 свойствах [`Workspace1C.csproj`](../../Workspace1C/Workspace1C.csproj:62).
   До T8 номер версии **не трогать**.
3. **После каждого изменения функционала** правки описываются в
   [`CHANGELOG.md`](../../CHANGELOG.md:1) и [`README.md`](../../README.md:1) (накопительно,
   но номер версии — один раз, в T8).
4. **Порядок публикации строго: ПРО → публичный → тег.** Сначала push `Workspace1C.Pro`,
   затем push публичного `Workspace1C`, только затем тег `v1.0.2.15` (CI берёт ПРО из
   ветки по умолчанию / по `pro_ref`).
5. **Ровно один исполняемый файл на платформу:** `Workspace1C.exe` (Windows),
   `Workspace1C-linux-x64` (Linux).
6. **Новость в Telegram — ровно один раз** (шаг CI в `release.yml`; локальный дубль — только
   при подтверждённом сбое CI, с guard-файлом).
7. **Issues не закрывать** самостоятельно; временные артефакты (`_*.json`, `_*.log`, `dist/`)
   в коммит не включать.
8. **Linux-бинарник собирается кросс-компиляцией** с Windows (`-p:ForceLinux=true`); запуск
   Linux-бинарника проверяет CI.

---

## 4. Архитектура изменений

```mermaid
flowchart TB
    subgraph Public [Публичный Workspace1C MIT]
        PF[ProFeature enum плюс ключи ru en]
        UM[UtilitiesMenuCatalog RegisterExternal]
        IE[IbaseEntry Parse плюс запись файла]
        CS[ComScriptRunner]
        AH[AuditHub Write]
        FDS[FeatureDataStore]
    end
    subgraph Pro [Приватный Workspace1C.Pro]
        ID[Модуль IbasesDiagnostics]
        BR[Модуль BspReports]
        REG[ProModules Register]
    end
    ID --> PF
    ID --> UM
    ID --> IE
    ID --> AH
    BR --> PF
    BR --> UM
    BR --> CS
    BR --> AH
    BR --> FDS
    REG --> ID
    REG --> BR
```

### 4.1. Модуль «Проверка ibases.v8i» (`IbasesDiagnostics`)

- **Диагностика** (чистая логика, обе платформы): разбор выбранного файла через
  `IbaseEntry.Parse` и выявление проблем:
  пустые имена секций-баз; дубли имён; дубли ID (`GUID`); повторяющиеся строки
  подключения `Connect`; битые пути файловых баз (`File="…"` → каталог/`1Cv8.1CD`
  недоступен); «осиротевшие» ссылки `Folder`; группы без баз.
- **Модель исправления:** `IbaseIssue { Kind, Severity, SectionName, Detail }`,
  `IbaseFix { IssueId, Action (Rename/Drop/Disable/FixPath/None), NewValue }`.
  Пользователь отмечает, какие исправления применить (по умолчанию — только безопасные).
- **Безопасное сохранение:** перед записью — автоматическая резервная копия
  `ibases.v8i.<timestamp>.bak` рядом с файлом; явное предупреждение, что перезапись
  **теряет комментарии/незнакомые ключи**, если применимые исправления этого требуют.
- **UI:** пара окон WPF (`#if WINDOWS`) / Avalonia (`#if LINUX`) в стиле существующих ПРО-окон:
  таблица проблем, панель выбранных исправлений, «Применить», отчёт (что изменено/пропущено).
- **Точка входа:** `ProGate.Ensure(ProFeature.IbasesDiagnostics)`, пункт меню
  «Утилиты» → «Проверка ibases.v8i… · ПРО», запись в аудит.

### 4.2. Модуль «Дополнительные отчёты и обработки БСП» (`BspReports`)

- **Подключение к базе** через публичный `ComScriptRunner` (Windows): тот же протокол, что
  у `InfobaseUsersService`/`ScheduledJobsService`. Учётные данные — как у «Конфигуратора».
- **Список/поиск:** чтение справочника `ДополнительныеОтчетыИОбработки` (имя, представление,
  комментарий, вид, публикация, версия); поиск по имени/представлению/комментарию.
- **Загрузка/выгрузка:** загрузка `epf`/`erf` в справочник; выгрузка элемента в файл;
  обмен через XML (выгрузка/загрузка в файл обмена).
- **Отображение опубликованных** элементов и их версий.
- **Linux:** COM недоступен — пункт показывается с подсказкой (как `MultiBaseQuery`).
- **UI:** пара окон WPF/Avalonia; **точка входа:** `ProGate.Ensure(ProFeature.BspReports)`,
  пункт меню «Утилиты», запись в аудит.

---

## 5. Декомпозиция на задачи (T1..Tn)

### T1 — Baseline и разведка (без изменений кода)

- **Режим:** `code` (только чтение/сборка/тесты).
- **Файлы:** не изменяются.
- **Действия:**
  1. Зафиксировать фактические корни и remote: `git -C g:/h/Workspace1C/Workspace1C rev-parse --show-toplevel`,
     `git -C g:/h/Workspace1C.Pro rev-parse --show-toplevel`, `git -C <repo> remote -v`, `git -C <repo> status -sb`;
     `gh auth status`.
  2. Убедиться, что версия = `1.0.2.14` (`dotnet msbuild ... -getProperty:Version`).
  3. Убедиться, что ПРО-тесты собраны в тестовом проекте (`Workspace1C.Pro/tests/...`),
     и как они запускаются; зафиксировать команду.
  4. Проверить, что в публичном коде нет функции, дублирующей (а)/(б); отдельно подтвердить,
     что бесплатная функция issue #91 (запуск `epf` по списку баз) **не** переиспользуется под (б).
- **Зависимости:** нет (стартовая).
- **DoD:** собраны и зелёны: ядро (`dotnet test Workspace1C/Workspace1C.Tests/Workspace1C.Tests.csproj`)
  и ПРО-тесты; обе ветки сборки (`Release`, `Release -p:ForceLinux=true`) компилируются;
  команды и пути зафиксированы; версия **не** изменена.
- **Риски:** PRO-тесты могут не входить в публичное решение — тогда определить способ запуска.

### T2 — Публичные хуки для новых ПРО-функций

- **Режим:** `code`.
- **Файлы (публичный репозиторий):**
  - [`Workspace1C/Services/Licensing/ProFeature.cs`](../../Workspace1C/Services/Licensing/ProFeature.cs:114) —
    добавить значения enum `IbasesDiagnostics`, `BspReports` (после `AiAssistant`);
  - [`Localization/Languages/ru.json`](../../Workspace1C/Localization/Languages/ru.json:5053),
    [`en.json`](../../Workspace1C/Localization/Languages/en.json:5054) — ключи
    `Pro.Feature.IbasesDiagnostics`, `Pro.Feature.BspReports`;
  - [`Audit/AuditHub.cs`](../../Workspace1C/Services/Audit/AuditHub.cs:1) — константы действий
    (`ibases.diag`, `bsp.load`, `bsp.unload` и т.п.);
  - при необходимости — минимальный **публичный** API записи секций `ibases.v8i`
    (например, `IbasesV8iEditor.SaveEntries(path, entries)`), если приватный `WriteEntry`
    недоступен модулю. Решение принять в этой задаче по факту (T1).
- **Действия:** расширить enum/локализацию/аудит; не менять существующее поведение и
  бесплатный набор (`PublicCore` не трогать).
- **Зависимости:** T1.
- **DoD:** обе ветки собираются; тесты публичного ядра зелёные; окно «Лицензия» и
  `--license-info --json` показывают новые функции как «в разработке» (до реализации в ПРО);
  ключи локализации присутствуют в ru/en. Версия **не** изменена.
- **Команды:** `dotnet build Workspace1C/Workspace1C/Workspace1C.csproj -c Release` и
  `... -c Release -p:ForceLinux=true`; `dotnet test Workspace1C/Workspace1C.Tests/Workspace1C.Tests.csproj`.
- **Риски:** расширение `PublicCore` по ошибке; рассинхрон ключей ru/en (страж — тест паритета).

### T3 — Модуль `IbasesDiagnostics`: ядро диагностики (ПРО)

- **Режим:** `code`.
- **Файлы (приватный репозиторий, новые):**
  - `Workspace1C.Pro/src/IbasesDiagnostics/IbasesDiagnosticsModels.cs` — `IbaseIssue`, `IbaseFix`,
    `IbaseIssueKind`, `IbaseFixAction`, `IbaseDiagnosticsReport`;
  - `Workspace1C.Pro/src/IbasesDiagnostics/IbasesDiagnosticsEngine.cs` — чистый движок
    (разбор `IbaseEntry.Parse`, поиск проблем, применение выбранных исправлений, отчёт);
  - `Workspace1C.Pro/src/IbasesDiagnostics/IbasesDiagnosticsBackup.cs` — резервная копия и запись.
- **Действия:** реализовать диагностику и безопасное применение; гарантировать
  сохранение кодировки/BOM (`IbaseEntry.DetectEncoding`), предупреждение о потере комментариев.
- **Зависимости:** T2 (enum/API), T1.
- **DoD:** движок детерминирован и не зависит от UI; собирается обе ветки; предупреждение о
  комментариях и резервная копия реализованы; на тестовых файлах `ibases.v8i` (с дублями/битыми
  путями) выдаёт корректный отчёт.
- **Команды:** сборка обеих веток (как в T2) + целевые тесты T4.
- **Риски:** приватные методы сериализации экспортёра — при недоступности использовать
  публичный API из T2; иначе реализовать собственный сериализатор с сохранением формата.

### T4 — Модуль `IbasesDiagnostics`: UI (WPF/Avalonia) и регистрация

- **Режим:** `code`.
- **Файлы:**
  - `Workspace1C.Pro/src/IbasesDiagnostics/IbasesDiagnosticsViewModel.cs`;
  - `Workspace1C.Pro/src/IbasesDiagnostics/IbasesDiagnosticsWindow.cs` (`#if WINDOWS`);
  - `Workspace1C.Pro/src/IbasesDiagnostics/IbasesDiagnosticsWindow.Avalonia.cs` (`#if LINUX`);
  - `Workspace1C.Pro/src/IbasesDiagnostics/IbasesDiagnosticsModule.cs` — `Register()`
    (`MarkImplemented(ProFeature.IbasesDiagnostics)`, `RegisterStrings()`,
    `UtilitiesMenuCatalog.RegisterExternal(...)`), `ShowWindow()` с `ProGate.Ensure`;
  - [`src/ProModules.cs`](../../../Workspace1C.Pro/src/ProModules.cs:41) — добавить строку
    регистрации модуля.
- **Действия:** таблица проблем, выбор исправлений, «Применить», отчёт; локализация ru/en
  через `LocalizationManager.RegisterModuleStrings`; запись в аудит.
- **Зависимости:** T3.
- **DoD:** пункт меню виден с отметкой « · ПРО»; без ключа — открывается окно «Лицензия»;
  с ключом — открывается окно, применяются исправления, создаётся `.bak`; паритет WPF/Avalonia;
  обе ветки собираются.
- **Риски:** несовпадение верстки WPF/Avalonia — сверять по образцу `ParkDashboardWindow`.

### T5 — Тесты модуля `IbasesDiagnostics`

- **Режим:** `code` (при падении — `debug`).
- **Файлы:** `Workspace1C.Pro/tests/Workspace1C.Pro.Tests/IbasesDiagnosticsTests.cs` (новый).
- **Действия:** кейсы: пустые имена; дубли имён/ID/Connect; битые пути; применение/пропуск
  исправлений; резервная копия создаётся; кодировка/BOM сохраняется; предупреждение о
  комментариях; идемпотентность повторного прогона.
- **Зависимости:** T3, T4.
- **DoD:** новые тесты зелёные; существующие ПРО-тесты не сломаны.
- **Команды:** `dotnet test Workspace1C.Pro/tests/Workspace1C.Pro.Tests/Workspace1C.Pro.Tests.csproj`.

### T6 — Модуль `BspReports`: ядро (COM) и модели (ПРО)

- **Режим:** `code`.
- **Файлы (новые):**
  - `Workspace1C.Pro/src/BspReports/BspReportsModels.cs` — элемент справочника
    (`Name, Synonym, Comment, Kind, Published, Version, FilePath`), результат операций;
  - `Workspace1C.Pro/src/BspReports/BspReportsService.cs` — операции через `ComScriptRunner`:
    список/поиск, загрузка `epf`/`erf`, выгрузка, обмен XML, чтение версий;
  - `Workspace1C.Pro/src/BspReports/BspReportsScripts.cs` — тела PowerShell COM-скриптов.
- **Действия:** по образцу `InfobaseUsersService`/`ScheduledJobsService` (учётные данные
  «Конфигуратора», маскирование секретов `ComScriptRunner.MaskSecrets`); на Linux — заглушка
  с понятной ошибкой (COM недоступен).
- **Зависимости:** T2, T1.
- **DoD:** операции возвращают структурированный результат; секреты не попадают в лог;
  собирается обе ветки (Linux-ветка компилируется, COM-путь отключён `#if WINDOWS`).
- **Риски:** различия БСП-версий и прав доступа к справочнику — обработку ошибок предусмотреть.

### T7 — Модуль `BspReports`: UI (WPF/Avalonia) и регистрация

- **Режим:** `code`.
- **Файлы:**
  - `Workspace1C.Pro/src/BspReports/BspReportsViewModel.cs`;
  - `Workspace1C.Pro/src/BspReports/BspReportsWindow.cs` (`#if WINDOWS`);
  - `Workspace1C.Pro/src/BspReports/BspReportsWindow.Avalonia.cs` (`#if LINUX`);
  - `Workspace1C.Pro/src/BspReports/BspReportsModule.cs` — `Register()`
    (`MarkImplemented(ProFeature.BspReports)`, `RegisterStrings()`, `RegisterExternal`),
    `ShowWindow()` с `ProGate.Ensure`;
  - [`src/ProModules.cs`](../../../Workspace1C.Pro/src/ProModules.cs:41) — регистрация.
- **Действия:** список/поиск, загрузка/выгрузка `epf`/`erf`, обмен XML, колонки «публикация»/«версия»;
  на Linux — пункт с подсказкой; локализация ru/en; аудит.
- **Зависимости:** T6.
- **DoD:** пункт меню с отметкой « · ПРО»; с ключом открывается окно (Windows) и выполняются
  операции; на Linux — понятная подсказка; паритет WPF/Avalonia; обе ветки собираются.

### T8 — Версия + `CHANGELOG` + `README` + `rel_notes` + текст Telegram (одно увеличение)

- **Режим:** `code`.
- **Файлы:**
  - [`Workspace1C.csproj`](../../Workspace1C/Workspace1C.csproj:62) — `1.0.2.14 → 1.0.2.15`
    в 4 свойствах (`Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`);
  - [`CHANGELOG.md`](../../CHANGELOG.md:14) — новый блок `## [1.0.2.15] — 2026-12-12`
    первым после `## [Unreleased]`, подразделы `### Добавлено`/`### Изменено`/`### Важно`/`### Версия`;
  - [`README.md`](../../README.md:3) — бейдж версии, «актуальная версия», новый раздел
    `### Что нового в 1.0.2.15` перед `### Что нового в 1.0.2.14`, обновление таблицы ассетов;
  - `Workspace1C/rel_notes_1.0.2.15.md` (новый) — текст GitHub Release;
  - `Workspace1C/docs/_telegram_msg_v1.0.2.15.txt` (новый) — текст новости (≤ 4096 символов).
- **Действия:** единовременный инкремент версии **только** последнего числа; синхронизировать
  заголовок `## [1.0.2.15]` с будущим тегом `v1.0.2.15`; описать (а) и (б).
- **Зависимости:** T4, T5, T7 (все изменения готовы).
- **DoD:** все 4 свойства = `1.0.2.15`; блок CHANGELOG/раздел README/`rel_notes`/текст Telegram
  созданы и согласованы; увеличение выполнено **ровно один раз**.
- **Команда проверки:** `dotnet msbuild Workspace1C/Workspace1C/Workspace1C.csproj -nologo -getProperty:Version` → `1.0.2.15`.

### T9 — Сборка ровно одного файла для Windows и Linux (г)

- **Режим:** `code`.
- **Файлы (скрипты):** [`build-windows-single-file.ps1`](../../Workspace1C/build-windows-single-file.ps1:1),
  [`build-linux-single-file.sh`](../../Workspace1C/build-linux-single-file.sh:1) /
  `build-linux-single-file.ps1`. Артефакты — в `Workspace1C/Workspace1C/dist/` (в `.gitignore`).
- **Команды:**
  ```powershell
  $env:ProSourceDir = 'g:/h/Workspace1C/Workspace1C.Pro/src/'
  cd Workspace1C/Workspace1C
  ./build-windows-single-file.ps1 -Configuration Release
  ./build-linux-single-file.ps1   -Configuration Release
  ```
- **Зависимости:** T8 (версия уже `1.0.2.15`). Требуется клон `Workspace1C.Pro`.
- **DoD:** в `dist/win-x64` ровно один `Workspace1C.exe`, в `dist/linux-x64` ровно один `Workspace1C`;
  `FileVersion` = `1.0.2.15`; `--license-info --json` → `proModules=true`.
- **Проверка:** `(Get-ChildItem dist/win-x64 -File).Count` = 1 и аналогично для `linux-x64`.
- **Риски:** без клона ПРО сборка прерывается (это ожидаемо); Linux-бинарник локально не запускается.

### T10 — Публикация: ПРО → публичный → тег → релиз (д)

- **Режим:** `code`.
- **Порядок строго:**
  1. **ПРО:** `git -C g:/h/Workspace1C/Workspace1C.Pro add -A && git -C g:/h/Workspace1C/Workspace1C.Pro commit -m "ПРО 1.0.2.15: IbasesDiagnostics и BspReports" && git -C g:/h/Workspace1C/Workspace1C.Pro push origin main`
  2. **Публичный:** `cd Workspace1C && git add -A && git commit -m "ПРО 1.0.2.15: проверка ibases.v8i и доп. отчёты/обработки БСП; версия 1.0.2.15" && git push origin main`
  3. **Тег и релиз (CI):** `git tag v1.0.2.15 && git push origin v1.0.2.15`
  4. Наблюдение: `gh run list --workflow release.yml --limit 3`,
     `gh release view v1.0.2.15 --json tagName,isPrerelease,url,assets`
- **Резервный ручной релиз (только при сбое CI):**
  ```powershell
  gh release create v1.0.2.15 `
    "Workspace1C/Workspace1C/dist/win-x64/Workspace1C.exe#Workspace1C.exe" `
    "Workspace1C/Workspace1C/dist/linux-x64/Workspace1C#Workspace1C-linux-x64" `
    --title "Workspace 1C 1.0.2.15" --notes-file rel_notes_1.0.2.15.md --latest
  ```
- **Зависимости:** T9. Секреты CI: `PRO_REPO_TOKEN`, `GITHUB_TOKEN` (авто).
- **DoD:** коммиты в обоих репозиториях (ПРО — раньше публичного); релиз `v1.0.2.15` помечен
  `latest`; прикреплены ровно два ассета — `Workspace1C.exe` и `Workspace1C-linux-x64`;
  все job'ы `release.yml` зелёные. **Issues не закрывать.**
- **Риски:** тег нельзя пушить до фиксации версии и текста новости (иначе CI соберёт бинарь
  с прежней версией); ПРО обязателен в ветке по умолчанию на момент сборки.

### T11 — Новость в Telegram-канал `-1004425443528` (е) — ровно один раз

- **Режим:** `code`.
- **Файлы:** `Workspace1C/docs/_telegram_msg_v1.0.2.15.txt`; секрет `TELEGRAM_BOT_TOKEN`.
- **Действия:**
  1. Проверить, что CI-шаг «Новость в Telegram» в [`release.yml`](../../Workspace1C/.github/workflows/release.yml:1)
     отправил **ровно одно** сообщение (`Telegram HTTP 200`, `"ok":true`, чат `-1004425443528`).
  2. Если CI не отправил (нет секрета/сбой) — отправить **один раз** локальным скриптом-образцом
     (`chat_id = -1004425443528`, `getChat` → `sendMessage`, HTML), с **guard-файлом** против дубля.
     Повторно не отправлять. Скрипт/токен в репозиторий не добавлять.
- **Зависимости:** T10.
- **DoD:** в канале `-1004425443528` ровно одно сообщение о `1.0.2.15` со ссылкой на релиз;
  зафиксированы `ok:true` и `message_id`; дублей нет.
- **Примечание:** чат в workflow **зафиксирован** `-1004425443528`; секрет `TELEGRAM_CHAT_ID`
  текущим workflow не читается — при необходимости сверить фактическую строку в `release.yml`
  перед публикацией.

### T12 — Финальная верификация релиза

- **Режим:** `code`.
- **Действия:** проверить ассеты и версии обоих бинарников, `proModules=true`, единственность
  сообщения в Telegram; зафиксировать итоговый отчёт (например, `final-report-1.0.2.15.md`).
- **Зависимости:** T11.
- **DoD:** отчёт создан; релиз, ассеты, версии и Telegram подтверждены; issues не закрыты.

---

## 6. Схема процесса

```mermaid
flowchart TD
    T1[T1 Baseline и разведка] --> T2[T2 Публичные хуки ProFeature и локализация]
    T2 --> T3[T3 IbasesDiagnostics ядро]
    T3 --> T4[T4 IbasesDiagnostics UI и регистрация]
    T4 --> T5[T5 Тесты IbasesDiagnostics]
    T2 --> T6[T6 BspReports ядро COM]
    T6 --> T7[T7 BspReports UI и регистрация]
    T5 --> T8[T8 Версия 1.0.2.15 плюс CHANGELOG плюс README плюс rel_notes плюс текст Telegram]
    T7 --> T8
    T8 --> T9[T9 Сборка ОДНОГО exe Windows и ОДНОГО бинарника Linux]
    T9 --> T10[T10 ПРО push затем публичный push затем тег и релиз]
    T10 --> T11[T11 Новость в Telegram ровно один раз]
    T11 --> T12[T12 Финальная верификация]
```

---

## 7. Явное выделение обязательных шагов

| Код | Шаг | Задача |
|---|---|---|
| **(а)** | Проверка/диагностика `ibases.v8i` в ПРО | T3, T4, T5 |
| **(б)** | Дополнительные отчёты и обработки БСП в ПРО | T6, T7 |
| **(в)** | Версия + `CHANGELOG` + `README` + `rel_notes` + текст Telegram | T8 |
| **(г)** | Сборка Windows/Linux (по одному файлу) | T9 |
| **(д)** | Публикация: ПРО → публичный → тег → релиз | T10 |
| **(е)** | Новость в Telegram (однократно) | T11 |

---

## 8. Риски и зависимости

- **Сборка ПРО:** без клона `Workspace1C.Pro` (`ProSourceDir` / секрет `PRO_REPO_TOKEN`)
  сборка прерывается; публичная редакция — только явным флагом `-AllowCommunity`.
- **.NET SDK 10** обязателен локально; иначе сборку выполняет CI по тегу.
- **Linux-бинарник** собирается кросс-компиляцией и локально не запускается — запуск проверяет CI.
- **Telegram:** без секрета `TELEGRAM_BOT_TOKEN` шаг CI пропускается — тогда новость отправляется
  вручную (один раз, с guard-файлом).
- **Порядок обязателен:** тег `v1.0.2.15` — только после того, как версия в `csproj`, текст
  новости и ПРО-коммит зафиксированы и запушены.
- **Границы редакций:** функция (б) не должна пересекаться с бесплатной функцией issue #91;
  функция (а) — новая, ранее отсутствовала.
- **Issues:** не закрывать самостоятельно.

---

## 9. Правила (итог)

- Каждый пункт — **отдельная задача** (`new_task`); реализация — в режиме `code`.
- Версия увеличивается **только последним числом** (`1.0.2.14 → 1.0.2.15`) и **ровно один раз**
  (T8), после всех изменений. До T8 номер версии не трогается.
- Правки функционала описываются в `CHANGELOG.md` и `README.md` после каждого изменения.
- **Ровно один** исполняемый файл на платформу: `Workspace1C.exe` (Windows), `Workspace1C-linux-x64` (Linux).
- **Порядок публикации:** ПРО → публичный → тег. Новость в Telegram — **ровно один раз**.

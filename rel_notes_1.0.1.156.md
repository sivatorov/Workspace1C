## Workspace 1C 1.0.1.156

> **Версия: 1.0.1.156.** Дата выпуска: **6 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Issues **#195, #197 и #201 не закрыты** — исправления ждут подтверждения автора (7OH)
> после публикации релиза.
> Размеры и SHA-256 в разделе «Состав релиза» — по локальной релизной сборке `v1.0.1.156`
> (задача T7); ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово.

Релиз закрывает три issue четвёртого цикла: за круглой рамкой окон больше нет непрозрачной
заливки в углах — устранена настоящая причина (прямоугольная подложка DWM-backdrop, #195);
проверка привязки к базе ИБ при добавлении базы в кластер стала действенной, с прогрессом и
логом (#197); поиск по настройкам находит все реальные настройки окна «Настройки», включая
«Шаблон даты и времени» (#201). Все правки действуют на Windows (WPF) и Linux (Avalonia);
общая логика вынесена в платформенно-независимые сервисы и предикаты.

### Исправлено

**1. #195 «Края окна 2» — за круглой рамкой в четырёх углах больше нет непрозрачной заливки
(Windows/WPF и Linux/Avalonia).**

- Замечание 7OH (2026-12-05): «Без изменений» — в главном и дочерних окнах за границей круглой
  рамки в четырёх углах была видна белая непрозрачная заливка (в т.ч. при запуске из терминала).
- **Настоящая причина.** Прямоугольная подложка DWM: на Windows 11 при собственном каркасе
  включался системный acrylic/mica (`DWMWA_SYSTEMBACKDROP_TYPE`), который DWM рисует на всю
  площадь HWND, и ни клип WPF-элемента, ни регион `SetWindowRgn` его не отменяли.
- **Исправление.** При собственном скруглении backdrop **явно выключается** (`DWMSBT_NONE`),
  DWM не скругляет окно (`DWMWCP_DONOTROUND`) — скругление даёт регион HWND, применяемый
  **всегда** при собственном скруглении (`WindowContentRoundingPolicy.ShouldClipWindowRegionForOwnRounding`),
  а фон окна прозрачный (подложка темы — на обрезанном по скруглению контейнере). Едино для
  главного и дочерних окон; WPF (Windows) и Avalonia; в maximized/системной рамке углы прямые.
  В журнал `frame-corner` добавлена диагностика: фон окна и контейнеров содержимого,
  `AllowsTransparency`, фактический backdrop и corner preference DWM.
- Файлы: `Services/SystemTitleBarCompositionPolicy.cs` (предикаты `IsBackdropForbiddenForOwnRounding`
  и `ShouldRoundViaDwm`), `Services/WindowContentRoundingPolicy.cs`, `Views/MainWindow.xaml.cs`,
  `Views/WindowChromeHelper.cs`.
- Тесты: расширен `Issue195WindowCornerClipTests` (`Policy_OwnRounding_BackdropForbidden`,
  `Policy_OwnRounding_RegionAlwaysApplied`, source-гварды `DWMSBT_NONE`/`DWMWCP_DONOTROUND`
  и диагностики). Windows и Linux.

**2. #197 «Ошибки при создании базы» — проверка привязки к базе ИБ стала действенной, есть
прогресс и лог (Windows/WPF и Linux/Avalonia).**

- Замечание 7OH (2026-12-05): базу с уже занятой привязкой к базе ИБ (`сервер БД` + `имя БД`)
  удавалось добавить в тот же кластер и с запущенной, и без службы RAC; в журнале не было
  ни строки о поиске.
- **Причина.** Привязки существующих баз читались «голым» `rac «infobase info»` **без учётных
  данных** администратора ИБ: на защищённой базе rac отвечает «Недостаточно прав» и привязку
  не отдаёт, а `rac 8.5.x` в `infobase summary list` отдаёт пустые поля СУБД.
- **Исправление.** Привязки читаются достоверно: при пустых полях summary — полные свойства
  через `rac «infobase info»` прямым обращением к кластеру по `RacConnectionParams`
  (без зависимости от службы RAS) и с учётными данными администратора ИБ
  (`ClusterInfobaseCredentialsResolver.InfobaseAdminCredentialsForClusterBase` — новый чистый
  helper, покрыт юнит-тестом). При **явном** совпадении привязки создание блокируется; если
  привязку базы прочитать не удалось — предупреждение в статусе и логе, но создание не
  блокируется. В окне создания виден прогресс (`IsCreating`/`CreateProgressText`: «Поиск
  существующей базы…» → «Проверка привязки к базе ИБ…» → «Создание базы…», WPF и Avalonia).
  В журнал добавлены строка этапа `create-infobase: проверка привязки — сервер=…, БД=…,
  проверено баз=N, не прочитано=M, дубликат=…` и построчные строки
  `create-infobase: база «…» привязка сервер=…, БД=…` (пароли СУБД/ИБ не логируются).
- Файлы: `Services/ClusterInfobaseCredentialsResolver.cs`, `ViewModels/ServerMonitorViewModel.cs`,
  `Views/ServerMonitorWindow.xaml.cs`, `Views/ServerMonitorWindow.Avalonia.cs`,
  `Localization/Languages/ru.json`, `en.json`.
- Тесты: расширен `Issue197ClusterInfobaseDuplicateTests`
  (`CreateInfobaseAsync_UsesCredentialAwareResolution`, `CreateInfobaseAsync_LogsPerBaseLines`,
  `CreateInfobaseAsync_WarnsOnUnreadableBindings`, ключи прогресса RU/EN). Windows и Linux.

**3. #201 «Поиск по настройкам» — в поиске находятся ВСЕ реальные настройки окна «Настройки»,
включая «Шаблон даты и времени» (Windows/WPF и Linux/Avalonia).**

- Замечание 7OH (2026-12-06): «ищу шаблон даты — в настройках есть, в поиске нет».
- **Причина.** Каталог поиска был неполон: в релизе 1.0.1.155 отсутствовала запись про
  шаблон/формат даты, а также ряд других реальных настроек (единица периодичности обновлений,
  канал/получатель/порог уведомлений о длительных операциях, учётная запись ИТС, суффикс
  заголовка окна, часть полей строки состояния, блок горячих клавиш, расписание синхронизации
  `ibases.v8i` и др.).
- **Исправление.** `SettingsSearchIndex.BuildCatalog()` дополнен **48** записями (было 75 →
  стало 123), в т.ч. `ExportTimestampFormatComboBox` (`Settings.Bases.TimestampFormat`, цель
  `Bases.List`, синонимы «шаблон даты»/«формат даты»/«дата и время»/`date`/`date-time`/
  `timestamp`/`format`), `UpdateIntervalUnitCombo`,
  `LongOperationChannelCombo`/`LongOperationTelegramTargetBox`/`LongOperationThresholdBox`/
  `LongOperationThresholdUnitCombo`, `ItsAccountsCombo`, `TitleSuffixEnabledCheck`/
  `TitleSuffixTemplateBox`, `StatusShowPlatformVersionCheck`/`StatusShowLaunchModeCheck`/
  `StatusShowClientTypeCheck`/`StatusShowConnectionTypeCheck`, блок `Hotkey*Box` (29 полей),
  `SyncTriggerComboBox`/`SyncIntervalTextBox`/`SyncScheduleTimePicker`,
  `IbasesSaveAfterEditCheck`/`IbasesBackupEnabledCheck`/`IbasesBackupKeepCountBox`. У каждой
  записи есть цель навигации (`Targets`) и непустой RU/EN-заголовок; новых ключей локализации
  не потребовалось — все `TitleKey` уже есть в `ru.json`/`en.json`.
- Файл: `Services/SettingsSearchIndex.cs`.
- Тесты: расширены `Issue201SettingsSearchTests` (`Search_TimestampFormat_FindsExportTimestampSetting`,
  `Catalog_TimestampFormat_Entry_TargetsBasesList`, `EveryCatalogEntry_TargetsAndLocalizationExist`)
  и `Issue201SettingsSearchUiTests` (страж **«XAML → каталог»** `EveryXamlSetting_IsInCatalogOrAllowList`,
  `AllowList_Entries_ExistInXaml`). Windows и Linux.

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 чистые углы окон без непрозрачной подложки DWM за скруглением | да | да |
| #197 действенная проверка привязки к базе ИБ в кластере, прогресс и лог | да | да |
| #201 полный каталог поиска настроек, включая «Шаблон даты и времени» | да | да |

### Ссылки на issues и релиз

- [#195 — Края окна 2](https://github.com/sivatorov/Workspace1C/issues/195)
- [#197 — Ошибки при создании базы](https://github.com/sivatorov/Workspace1C/issues/197)
- [#201 — Поиск по настройкам](https://github.com/sivatorov/Workspace1C/issues/201)
- Релиз: [`v1.0.1.156`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.156) (публикуется отдельной задачей).

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Размеры и
SHA-256 ниже — по локальной релизной сборке `v1.0.1.156` (задача T7). Ассеты GitHub
Release `v1.0.1.156` собирает CI по тегу, и они могут отличаться побайтово; ориентиром служат
опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 85 793 864 байт (81,8 МиБ) | `AACE364FD9A43D19539C8822CDC1E9654AAB36CBA796FB5C5951A64B21ECC82D` | `FileVersion` = `1.0.1.156`, `--license-info --json` → `proModules=true` |
| Linux x64 | `Workspace1C-linux-x64` | 54 067 821 байт (51,6 МиБ) | `F1422BD237C047FAAE0A76493F7E9DC9DA402ED0CE702669B11393879F614778` | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.156` в метаданных сборки, `HasProModules=true` |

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

### Тесты

- Затронутые тесты: `Issue195WindowCornerClipTests`, `Issue197ClusterInfobaseDuplicateTests`,
  `ClusterInfobaseCredentialsResolverTests`, `Issue201SettingsSearchTests`,
  `Issue201SettingsSearchUiTests`.
- Регрессии: `Issue198*`, `Issue126WindowRegionTests`, `Issue126FrameCornerRadiusTests`,
  `Issue185*` — зелёные.
- Полный прогон: Windows/WPF `dotnet test` и сборка/тесты Linux/Avalonia (`-p:ForceLinux=true`)
  — фиксируются в задаче T4.

### Что проверить

- **#195:** главное и дочерние окна скругляются одинаково; за круглой рамкой в четырёх углах
  ничего не рисуется (нет непрозрачной подложки DWM); в развёрнутом окне углы прямые
  (WPF и Avalonia).
- **#197:** нельзя добавить в один кластер две базы с одинаковой привязкой к базе ИБ (сервер СУБД +
  имя базы, регистронезависимо) — и с запущенной службой RAC, и без неё; в окне виден прогресс,
  в журнале — строка этапа проверки и построчные строки.
- **#201:** поиск находит «Шаблон даты и времени» (по запросам «шаблон даты»/«формат даты»/
  `date`/`timestamp`) и все прочие реальные настройки окна «Настройки» (RU/EN, WPF и Avalonia).

Issues **не закрываются автоматически** — автору (7OH) предлагается подтвердить исправления
на версии 1.0.1.156 и написать в соответствующем issue.

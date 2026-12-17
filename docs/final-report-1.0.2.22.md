# Итоговый отчёт автономного цикла — Workspace 1C 1.0.2.22

> Дата релиза: **2026-12-17**. Ветка `main`. Репозиторий: https://github.com/sivatorov/Workspace1C

## 1. Общая информация

- **Исходная версия:** 1.0.2.21 (последний релиз на момент старта — `v1.0.2.21`, published 2026-12-16T13:30:06Z).
- **Выпущенная версия:** **1.0.2.22** (плановое увеличение BUILD `21 → 22`; MAJOR/MINOR/PATCH не менялись; `BUILD = 22 ∈ [1..99]` — автокоррекция п.9.2 не требовалась). Версия поднята **ровно один раз** (ЭТАП 10) во всех **4 носителях** `Workspace1C/Workspace1C/Workspace1C.csproj` (строки 62–65: `Version`/`AssemblyVersion`/`FileVersion`/`InformationalVersion`).
- **Найдено открытых Issues:** 2.
- **Дата релиза:** 2026-12-17.
- **Итог цикла:** **ЗАВЕРШЁН** (ЭТАПЫ 1–17 — DONE). Обработаны все подходящие Issues (#217, #216); опубликованы релиз `v1.0.2.22`, новость в Telegram; оформлен настоящий итоговый отчёт.

## 2. Обработка Issues

- Всего найдено открытых: **2**.
- Успешно реализовано (DONE): **2** (#217 — подпункты 217.1–217.4; #216 — подпункт 216.1).
- Пропущено (последний комментарий от `sivatorov`): **0**.
- Заблокировано: **0**.
- Требует уточнения: **0**.

| # | Название | Автор | Комм. | Последний автор | Последний комм. | Статус | Вариант |
|---|----------|-------|-------|-----------------|-----------------|--------|---------|
| 217 | окно Серверы 1С — ошибки интерфейса | RafaIS | 9 | RafaIS | 2026-12-17T05:46:20Z | READY → DONE | Б |
| 216 | Запуск и перезапуск | 7OH | 4 | 7OH | 2026-12-16T13:00:09Z | READY → DONE | Б |

- Отбор: последний комментарий в каждом Issue — **не от `sivatorov`** (я) и новее релиза 1.0.2.21 → Вариант Б, **READY**; оба реализованы (DONE).
- Закрытых Issues среди открытых нет. Дубликаты не создавались; статусы на GitHub вручную не менялись; оба Issue остаются **OPEN** (закрытие — за владельцем).

## 3. Реализованные изменения (Issues #217 и #216)

Все подпункты реализованы в **обеих оболочках** — Windows (WPF, `net10.0-windows`) и Linux (Avalonia, `net10.0`).

### #217.1 — Мультивыбор приложений на вкладке «Сеансы»

- **Проблема (репортёр RafaIS):** на вкладке **«Сеансы»** окна «Серверы 1С» нужен отбор по приложениям — по значению колонки «Приложение»/`AppId` (пример репортёра: оставить только `1CV8C`, `1CV8`, `BackgroundJob`).
- **Что изменено:**
  - новый чистый ViewModel-класс `Workspace1C/Workspace1C/ViewModels/SessionAppFilterOption.cs` — опция (`AppId` + `IsSelected`, по умолчанию выбран; `SetProperty`-уведомления);
  - `Workspace1C/Workspace1C/ViewModels/ServerMonitorViewModel.cs` — коллекция `SessionAppFilters` (уникальные `AppId` снимка, по возрастанию; выбор сохраняется при обновлении снимка, новые приложения отмечаются выбранными); `HasSessionApps`/`HasSessionAppFilter`; `ClearSessionAppFilterCommand`/`ClearSessionAppFilter()` («Показать все»); **совместная фильтрация** по базе (`InfobaseId`) **и** по выбранным `AppId` (`ApplyInfobaseFilter()` делегирует в `ApplySessionFilters()`);
  - WPF `Workspace1C/Workspace1C/Views/ServerMonitorWindow.xaml` — панель чекбоксов (`ItemsControl`/`WrapPanel`) над `SessionsGrid` (`DockPanel.Dock="Top"`) и кнопка «Показать все»;
  - Avalonia `Workspace1C/Workspace1C/Views/ServerMonitorWindow.Avalonia.cs` — `BuildTabWithAppFilter` + `BuildSessionAppFilterPanel` (чекбоксы по `_vm.SessionAppFilters`);
  - локализация RU/EN: `ServerMonitor.Sessions.AppFilter` («Приложения:»/«Applications:») и `ServerMonitor.Sessions.AppFilterReset` («Показать все»/«Show all») в `Workspace1C/Workspace1C/Localization/Languages/ru.json` и `en.json`.
- **Результат:** на вкладке «Сеансы» можно оставить только нужные приложения; фильтр работает совместно с фильтром по базе; кнопка «Показать все» снимает отбор; на пустом снимке панель скрыта.

### #217.2 — Изменяемая по высоте панель «Установленные программные лицензии»

- **Проблема (репортёр RafaIS):** на вкладке **«Лицензии»** нижняя панель **«Установленные программные лицензии»** была фиксированной по высоте (жёсткое распределение 50/50) и занимала экран.
- **Что изменено:**
  - WPF `Workspace1C/Workspace1C/Views/ServerMonitorWindow.xaml` — между таблицами «Занятые»/«Установленные» добавлен `GridSplitter` (`ResizeDirection="Rows"`, `ResizeBehavior="PreviousAndNext"`, `Height=6`); жёсткое 50/50 заменено весами `2*`/`1*` (`MinHeight=120`); заголовок «Установленные…» перенесён в `DockPanel Grid.Row="4"`;
  - Avalonia `Workspace1C/Workspace1C/Views/ServerMonitorWindow.Avalonia.cs` — `BuildLicensesPane()` строит `Grid` со `GridSplitter` (`GridResizeDirection.Rows`, `GridResizeBehavior.PreviousAndNext`); у таблиц лицензий убрана жёсткая `fixedHeight: 240/200` (таблицы заполняют свои `*`-строки).
- **Сохранение ранее закрытых требований:** требования issue #83 (заголовки таблиц, кликабельные «Серийный номер»/«Модуль», тултип строки) сохранены; `MinHeight=120` обеих строк исключает «схлопывание».
- **Результат:** нижняя панель «Установленные программные лицензии» меняется по высоте и больше не занимает экран.

### #217.3/#217.4 — Устранение регрессии растяжения таблиц и «размера всей таблицы»

- **Проблема (репортёр RafaIS, регрессия):** таблицы вкладок **«Сеансы», «Соединения», «Блокировки»** перестали растягиваться по ширине окна (предположительно из-за звёздных колонок «Сеансов» из 1.0.2.21 и правки общего стиля заголовка); при изменении ширины столбцов «вся таблица» меняла размеры.
- **Первопричина (подтверждена по коду, обе оболочки):** общий механизм «как в 1С» (issue #75) при начале перетаскивания границы колонки **«замораживал» звёздные колонки в пиксели** (`Width = new DataGridLength(ActualWidth)`), из-за чего суммарная ширина таблицы менялась; подключён к вкладкам «Сеансы/Соединения/Блокировки/Процессы» (у «Лицензий» его нет — отсюда «на Лицензии — нормально»).
- **Что изменено:**
  - WPF `Workspace1C/Workspace1C/Views/ServerMonitorWindow.xaml.cs` — в `StartColumnDrag()` удалена «заморозка» звёздных колонок в пиксели; в `UpdateColumnDrag()` ширины применяются только к **участвующим** колонкам границы (`columns[i]`, и `columns[i+1]` при Ctrl), а не ко всем;
  - Avalonia `Workspace1C/Workspace1C/Views/ServerMonitorWindow.Avalonia.cs` — паритет: удалена заморозка `widths[j] = …ActualWidth…`; обновляются только `widths[dragIndex]` и `widths[dragIndex+1]` (Ctrl).
- **Сохранение ранее закрытых требований:** поведение #75 (колонки не «схлопываются», `MinWidth ≥ AbsoluteMinWidth`, горизонтальная прокрутка при узком окне) и состав колонок/высота строки (#324) сохранены; `CaptureColumnWidths` по-прежнему пишет `0` для `*`/`Auto` (восстанавливаются звёздными).
- **Результат:** таблицы «Сеансы», «Соединения», «Блокировки» снова растягиваются по ширине окна; изменение ширины столбца не меняет суммарную ширину таблицы (нет «размера всей таблицы»).

### #216.1 — Ручное применение обновления не сворачивает окно в трей

- **Проблема (репортёр 7OH):** при **ручном** применении обновления программа не должна сворачиваться в трей — сворачивать следует только при **автообновлении**; дефект сохранялся после 1.0.2.18.
- **Первопричина (подтверждена по коду):** решение о перезапуске со сворачиванием бралось из контекста **запуска** процесса (`StartupLaunchContext.RelaunchArgument`), а не из **триггера** обновления (ручное/авто); общий путь `ApplyRestartNow()` использовался и авто-, и ручным применением.
- **Что изменено:**
  - `Workspace1C/Workspace1C/Services/StartupLaunchContext.cs` — новый `enum UpdateInstallTrigger { Automatic, Manual }` и чистая политика `RelaunchArgumentFor(trigger) = trigger == Automatic && RequestsStartupMinimize ? MinimizeFlag : null`; свойство `RelaunchArgument` сохранено (эквивалент `Automatic`);
  - WPF `Workspace1C/Workspace1C/Services/UpdateService.cs` — `ApplyRestartNow`/`ApplyAfterClose`/`CreateUpdaterScript` принимают триггер; авто-путь (`DownloadAndInstallAutoAsync`) → `Automatic`, ручные точки (`ApplyReadyInstall`) → `Manual` (значение по умолчанию — `Manual`);
  - Avalonia `Workspace1C/Workspace1C/Services/UpdateService.Avalonia.cs` — аналогичный проброс (авто → `Automatic`; диалоги ручного применения → `Manual`);
  - `Workspace1C/Workspace1C/Services/UpdateAvailableWindow.xaml.cs` — «Перезапустить сейчас»/«Обновить после закрытия» → `Manual`.
- **Результат:** ручное применение обновления (в т.ч. из процесса, запущенного автозапуском) окно не прячет; автообновление сохраняет сворачивание; `--startup-minimized` по-прежнему не трактуется как CLI-команда.

### Изменённые/новые тесты

- **Новые:** `Workspace1C.Tests/Issue217AppFilterTests.cs` (VM-логика фильтра приложений + панели обеих оболочек + локализация), `Workspace1C.Tests/Issue217LicenseSplitterTests.cs` (`GridSplitter`/без `fixedHeight` + сохранение #83), `Workspace1C.Tests/Issue216ManualUpdateTests.cs` (чистая политика + проводка обеих оболочек).
- **Дополнен** `Workspace1C.Tests/Issue217SessionsColumnsTests.cs` — инварианты #217.3/#217.4 (нет заморозки звёздных колонок; обновляются только участвующие колонки; панель фильтра приложений).
- **Обновлены** под новую сигнатуру/разметку: `Workspace1C.Tests/Issue116BackgroundDownloadTests.cs`, `Workspace1C.Tests/Release100124Tests.cs`, `Workspace1C.Tests/Release100125Tests.cs`.
- **Целевые тесты:** пройдено **87**, падений **0**. **Полный прогон `Workspace1C.Tests` (Release):** пройдено **9792**, падений **0**, пропущено **0** (было 9762 в 1.0.2.21; +30 новых тестов #217/#216).

## 4. Документация

- **CHANGELOG.md:** под `## [Unreleased]` добавлен раздел `## [1.0.2.22] — 2026-12-17` с пунктами #217 (217.1–217.4) и #216 (216.1). История предыдущих версий не переписывалась.
- **README.md:** бейдж версии и «актуальная версия» → **1.0.2.22**; добавлен раздел «Что нового в 1.0.2.22» со ссылкой на релиз `v1.0.2.22`. Разделы прошлых версий сохранены.
- **docs/_telegram_msg_v1.0.2.22.txt:** новый файл — текст единственного сообщения для Telegram-канала (версия 1.0.2.22, основные изменения #217/#216, платформы, ссылка на GitHub Release `v1.0.2.22`; payload 1116 байт / 662 символа ≤ 4096).
- **RELEASE_PROGRESS.md:** журнал цикла 1.0.2.22 (реестр Issues, этапы 1–17; статус — ЗАВЕРШЁН).
- **docs/final-report-1.0.2.22.md:** настоящий итоговый отчёт (ЭТАП 17).
- Полезная информация прошлых версий не удалялась; отдельный `rel_notes_1.0.2.22.md` в этом цикле не создавался (заметки о релизе сформированы в `CHANGELOG.md`/`README.md`).

## 5. Сборки

Релизные сборки из текущего кода версии **1.0.2.22** (версия поднята на ЭТАПЕ 10; сборка из рабочего дерева, HEAD `1d26ebe4`).

- **Windows** (WPF, `net10.0-windows`, Release, self-contained single-file, win-x64):
  - локальный артефакт `Workspace1C/dist/win-x64/Workspace1C.exe` — **86 213 071 байт (≈82.22 MB)**; локальные артефакты `dist/` **не коммитятся**;
  - `FileVersion = 1.0.2.22`, `ProductVersion = 1.0.2.22+1d26ebe4…` (суффикс — `SourceRevisionId` = HEAD `1d26ebe4`);
  - SHA-256: `C5FAEB17AC4501472348BBA3FE83EF4DB9CACEE7C47265BD8AF0CEF02F4EC454`;
  - smoke-тест: окно `★ Workspace 1C v1.0.2.22` открылось за **4 c** (лимит 30 c) — **SMOKE OK**;
  - ассет GitHub Release: `Workspace1C.exe` — **85 904 871 байт**, `sha256:36a4ec16f15a962dc3dcdef8b053c149b6255f024da1262d6085cfa1f437304b` — https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.22/Workspace1C.exe
- **Linux** (Avalonia, `net10.0`, Release, self-contained single-file, linux-x64, кросс-сборка из Windows, `-p:ForceLinux=true`):
  - локальный артефакт `Workspace1C/dist/linux-x64/Workspace1C` — **54 467 243 байт (≈51.94 MB)**, ELF 64-bit (`7F 45 4C 46`); **не коммитится**;
  - SHA-256: `EBC3EB47BFE6852F5087CD7A65475292045E67B700EFA390EC84ED6AD4652B03`;
  - smoke-тест выполняется CI на Ubuntu (`xvfb-run`) — **success** (см. §6);
  - ассет GitHub Release: `Workspace1C-linux-x64` — **54 184 165 байт**, `sha256:bfdcf12f5d502429d318edb926d3cee1087603a5ba3f8ea53c24ecb059dac45c` — https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.22/Workspace1C-linux-x64

## 6. GitHub

- **Коммит кода/тестов/документации/версии:** `7a438334f2f9a475cbe681f1cc8b53f852abd9f4` (`7a438334`; **23 файла**: 18 изменённых + 5 новых, `+1591/−100`) — https://github.com/sivatorov/Workspace1C/commit/7a438334f2f9a475cbe681f1cc8b53f852abd9f4
  - Состав: продакшн #217/#216 (`ServerMonitorWindow.xaml`, `ServerMonitorWindow.xaml.cs`, `ServerMonitorWindow.Avalonia.cs`, `ServerMonitorViewModel.cs`, новый `SessionAppFilterOption.cs`, `StartupLaunchContext.cs`, `UpdateService.cs`, `UpdateService.Avalonia.cs`, `UpdateAvailableWindow.xaml.cs`, `ru.json`, `en.json`, `Workspace1C.csproj`), тесты (3 новых + 4 обновлённых) и документы цикла (`CHANGELOG.md`, `README.md`, `RELEASE_PROGRESS.md`, новый `docs/_telegram_msg_v1.0.2.22.txt`). Служебные `_*.log`, `plans/`, `dist/` в коммит не вошли.
- **Doc-коммит журнала (ЭТАПЫ 13–16):** `b4eb6cff` — «docs: 1.0.2.22 — журнал цикла (ЭТАПЫ 13–16: публикация, тег v1.0.2.22, GitHub Release Latest, комментарии в #217/#216, Telegram PUBLISHED)» (`RELEASE_PROGRESS.md`, `+47/−3`).
- **Push `main`:** `1d26ebe4..7a438334` — успешно.
- **Git tag:** аннотированный **`v1.0.2.22`** (объект тега `d15a99441c4e0528f0af8012b7c48affdc7972ff`, тип `tag`), указывает на коммит `7a438334`; сообщение `Workspace 1C 1.0.2.22`; запушен в `origin`.
- **CI (`release.yml`) по тегу:** run **`50015388981`** (событие `push` тега) — **`success`**. Jobs: ✓ «Проверка входных параметров сборки», ✓ «Windows (WPF, single-file)», ✓ «Linux (Avalonia, single-file)», ✓ «GitHub Release» (в т.ч. шаг «Новость в Telegram»). URL прогона: https://github.com/sivatorov/Workspace1C/actions/runs/50015388981
- **GitHub Release `v1.0.2.22`:** **Latest** (`/releases/latest` → `v1.0.2.22`), **не draft, не prerelease**; опубликован **2026-12-17T09:00:50Z** — https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.22
  - ассеты: `Workspace1C.exe` — 85 904 871 Б; `Workspace1C-linux-x64` — 54 184 165 Б (оба загружены, ненулевой размер).
- **Комментарии в Issues (ЭТАП 15):** добавлено **ровно по одному** содержательному комментарию (оба начинаются с «**Исправлено в версии 1.0.2.22.**»):
  - **#217** — https://github.com/sivatorov/Workspace1C/issues/217#issuecomment-7800816698 (217.1 мультивыбор приложений; 217.2 ресайз панели лицензий; 217.3/217.4 устранение регрессии растяжения таблиц);
  - **#216** — https://github.com/sivatorov/Workspace1C/issues/216#issuecomment-7800817262 (216.1 ручное применение обновления не сворачивает окно в трей).
  - После добавления: #217 — 9 комментариев, #216 — 4 комментария; **оба Issue остаются OPEN** (не закрывались). Статусы на GitHub вручную не менялись.

## 7. Telegram

- Новость опубликована **ровно один раз** релизным CI (шаг «Новость в Telegram», job «GitHub Release», run `50015388981`) — статус **PUBLISHED**:
  - **`Telegram HTTP 200`**, **`"ok":true`**;
  - источник: `docs/_telegram_msg_v1.0.2.22.txt` (payload **1116 байт / 662 символа** ≤ 4096);
  - канал (chat_id): `-1004425443528`; токен — секрет `TELEGRAM_BOT_TOKEN` (в файлы репозитория не записывается);
  - ручная отправка не выполнялась, дублей нет (в job ровно один вызов `sendMessage`).
- Ссылка на релиз в сообщении: https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.22

## 8. Проблемы и ограничения

- **Запуск Linux-бинаря на Windows недоступен** (нет Linux-рантайма/библиотек): smoke-тест Linux выполняет CI на Ubuntu (`xvfb-run`); прямой readout `FileVersion` из Linux single-file на Windows также недоступен. В текущем цикле Linux-смок-тест CI прошёл успешно (в составе run `50015388981`).
- **Артефакт инкрементальной сборки `CS2001` (ЭТАП 7):** во избежание ошибки `CS2001` (отсутствие сгенерированных XAML `Views/*.g.cs` при смешивании сборок Windows/Linux/тестовых в общем каталоге `obj`) перед полным прогоном очищены `obj`/`bin` проектов приложения и тестов; повторный полный прогон — **0 падений**. Исходный код, тесты и логика #217/#216 при этом не менялись.
- **Локальные артефакты сборок** (`Workspace1C/dist/win-x64/Workspace1C.exe`, `Workspace1C/dist/linux-x64/Workspace1C`) и служебные `_*.log` — не коммитятся (шаблоны `.gitignore`/`.git/info/exclude`); каталог `plans/` — gitignored.
- **Требует участия владельца:** закрытие Issues #217 и #216 (оба остаются OPEN); при необходимости — уточнения от репортёров.

---

_Ограничения раскрыты полностью; релиз `v1.0.2.22` опубликован, новость в Telegram доставлена, рабочее дерево репозитория — чистое._

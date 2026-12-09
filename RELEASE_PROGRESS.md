# RELEASE_PROGRESS — Workspace1C

> Журнал автономного цикла разработки/сопровождения. Секреты (токены, ключи) сюда
> не записываются. При расхождении журнала с фактическим состоянием GitHub/Git
> доверяем сервисам и правим журнал.

## Общая информация

- Репозиторий: https://github.com/sivatorov/Workspace1C
- Текущая версия в исходном коде (`.csproj`): **1.0.1.169**
  (`<Version>` / `<AssemblyVersion>` / `<FileVersion>` / `<InformationalVersion>`).
- Последний опубликованный релиз (GitHub Latest, тег): **1.0.1.169** (2026-12-09T06:36Z).
- Планируемая версия этого цикла: **1.0.1.170** (четырёхзначная MAJOR.MINOR.PATCH.BUILD, BUILD +1).
- Дата цикла: 2026-12-09.
- Статус процесса: **В РАБОТЕ** — реализованы #207, #203 и #206 (этапы 6–7: код, тесты,
  локальные коммиты). Остальные Issues (#195), сборка и публикация релиза —
  следующими задачами.
- Версию НЕ поднимать на этом этапе (отдельный этап).

## Issues — реестр цикла 1.0.1.170

| # | Название | Автор | Комментариев | Последний автор | Статус | Вариант |
|---|----------|-------|--------------|-----------------|--------|---------|
| 195 | Края окна 2 | 7OH | 31 | 7OH | **READY** | Б (регресс) |
| 206 | Заливка поплыла | 7OH | 2 | 7OH | **DONE** | Б (регресс) |
| 203 | Недостаточно прав | 7OH | 16 | 7OH | **DONE** | Б (уточнение) |
| 207 | Кнопка Очистить в поле поиска по настройкам | ArtyoZ | 0 | — | **DONE** | А (по описанию) |

Ни у одного Issue последний комментарий не от `sivatorov` → все 4 подлежат обработке.
Ни один Issue не закрывается (ждут подтверждения репортёров).

### #195 «Края окна 2» — READY

- Последний комментарий до цикла: автор `7OH` (не `sivatorov`) → обработан (Вариант Б).
- Актуальное требование (комментарий 7542775489, 2026-12-09T06:41Z): «Опять стало хуже.
  Теперь все три бага на месте». Предыдущий (7541187959) уточнял: исправлен 1 из 3 —
  верхний угол основного окна стал нормальным; **нижнее скругление в заголовке
  основного окна** всё ещё скругляет (у подчинённых такого нет); **подчинённые окна
  всё ещё с заливкой за скруглением**.
- Суть: остаются 3 дефекта — (H2) лишнее скругление внизу заголовка главного окна,
  (H3) заливка за скруглением у подчинённых окон, (H1) чёрная заливка за границей
  главного окна.
- Корневая причина (предварительная): главное окно и диалоги рисуют скругление
  **разными путями** (главное — `RootContentHost` в `MainWindow.xaml.cs`, диалоги —
  `contentHost`/`ModalWindowBase`), поэтому правка одного пути не помогает другому
  (репортёр прямо спрашивает про «разные классы/наследование»). Нужна унификация.
- Код-кандидаты: `Views/WindowChromeHelper.cs`, `Views/MainWindow.xaml.cs`,
  `Views/MainWindow.xaml`, `Views/MainWindow.Avalonia.cs`, `Views/ModalWindowBase.cs`,
  `Services/WindowContentRoundingPolicy.cs`.
- Причина блокировки: нет (но визуальная приёмка RDP — за репортёром).

### #206 «Заливка поплыла» — DONE

- Последний комментарий до цикла: автор `7OH` (не `sivatorov`) → обработан (Вариант Б).
- Актуальное требование (комментарий 7542735542, 2026-12-09T06:39Z): «Увы — не помогло».
  Заход 1.0.1.169 (пересчёт региона на `DispatcherPriority.Render`) не устранил искажение
  подложки при изменении размера окна; в RDP подложка «скачет».
- Суть: при перетаскивании размера окна «подложка» за скруглением искажается/растягивается
  (в RDP — то искажена, то растянута до края).
- Корневая причина: регион окна (`SetWindowRgn`) задаётся в координатах HWND и должен
  пересоздаваться в тот же момент, что и изменение размера. В `HookFrameCornerMessages`
  обработчик `WM_SIZE` лишь **планировал** пересчёт через `Dispatcher.BeginInvoke` (даже на
  `DispatcherPriority.Render`): в модальном цикле ресайза между `WM_SIZE` и выполнением
  отложенного действия накапливалась задержка — регион «отставал» от фактического размера
  окна, и подложка то искажалась, то растягивалась до края.
- Реализация (паритет WPF/Avalonia):
  - `Views/WindowChromeHelper.cs`: обработчик `WM_SIZE` пересчитывает регион **синхронно**,
    прямо в WndProc — через лёгкий `ResizeWindowRegion(window, redraw)` (только
    `ApplyWindowRegion` с уже вычисленным `region`), без `BeginInvoke` и без повторного
    опроса DWM/DPI. Добавлены обработчики `WM_ENTERSIZEMOVE` (пересчёт без перерисовки,
    `bRedraw=false`) и `WM_EXITSIZEMOVE` (финальный `RefreshFrameCornerRadius("resize-end")`
    + принудительное переприменение региона с перерисовкой, минуя дедупликацию).
  - Единый диаметр скругления: решение о регионе (`WindowSizeMath.ResolveWindowRegion` —
    `Apply` + `DiameterPixels`) сохраняется в `FrameCornerTracking.LastRegion` и
    переиспользуется при ресайзе — формула не дублируется.
  - Защита от реентерабельности: флаг `FrameCornerTracking.RegionUpdateInProgress`
    (WM_SIZE → SetWindowRgn → перерисовка); режим ресайза — `FrameCornerTracking.Resizing`.
  - `ApplyWindowRegion` получил параметры `redraw` (bRedraw) и `force` (обойти дедупликацию
    для финальной перерисовки). Снятие региона (Windows 11/maximized/opt-out) не изменено —
    политика прозрачного фона #195 не затронута.
  - Avalonia (Linux): регион HWND не используется; скруглённый клип контейнера
    (`glass.Clip` → `RectangleGeometry`) пересчитывается на `glass.SizeChanged` в
    `MainWindow.Avalonia.cs` и `ModalWindowBase.cs` — паритет подтверждён страж-тестом.
- Изменённые файлы: `Views/WindowChromeHelper.cs`,
  `Workspace1C.Tests/Issue126WindowRegionTests.cs`.
- Тесты: `Issue126WindowRegionTests` (обновлён `WindowChromeHelper_Wpf_ReappliesRegionOnResize`;
  добавлены `WindowChromeHelper_Wpf_ResizeRegionIsSynchronous`,
  `WindowChromeHelper_Wpf_ResizeUsesSingleRegionDiameter`, `Avalonia_RoundedClip_FollowsWindowResize`),
  `Issue195RdpRoundingTests`, `WindowSizeMathTests`, `Issue126FrameCornerRadiusTests`/
  `WindowFrameTests`/`FrameVisibilityTests` — пройдено 178, упало 0; полный прогон
  `Workspace1C.Tests` — 9533 пройдено, 0 упало.
- Граничные условия: минимальный размер (`GetWindowRect` > 0 → регион строится тем же
  диаметром), быстрый ресайз (синхронный пересчёт в каждом `WM_SIZE`, защита от
  реентерабельности), RDP-флаг (`RemoteSessionDetector` → policy=ContentRadius → регион
  применяется; локально Windows 11 → `Apply=false`, пересчёт — no-op).
- Сборки: WPF (`net10.0-windows`) и Linux (`ForceLinux=true`, `net10.0`) — 0 ошибок.
- Коммит: `main` (локально, без push; хэш — в отчёте задачи).
- Причина блокировки: нет (визуальная приёмка RDP — за репортёром, issue не закрываем).

### #203 «Недостаточно прав» — DONE

- Последний комментарий до цикла: автор `7OH` (не `sivatorov`) → обработан (Вариант Б).
- Актуальное требование (комментарий 7542820793, 2026-12-09T06:43Z): «Раскладка норм.
  Осталось убрать конские отступы вертикальные… Чтобы таблица сопоставления и кнопки под
  ней влазили в окошко. Уверен, оно может влезть без скрола».
- Суть: после 1.0.1.169 раскладка окна ПРО «Роли и права» приемлема, но вертикальные
  отступы избыточны — таблица сопоставления и кнопки под ней не помещаются без прокрутки.
- Корневая причина: `LineSpacing` применялся и к верхнему, и к нижнему `Margin` каждого
  ребёнка `Wrap` (двойной зазор 8+8=16 между строками), плюс `GroupSpacing` = 14 на каждую
  группу, плюс фиксированные высоты списков 130 — суммарно лишний вертикальный объём.
- Реализация (паритет WPF/Avalonia):
  - `GovernanceHelpLayout`: `GroupSpacing` 14 → 8, `LineSpacing` 8 → 4; добавлена
    `ListHeight` = 96 (высота списков ролей/сопоставлений, вместо «магического» 130);
    добавлены константы бюджета (`DefaultWindowHeight`, `WindowChromeHeight`,
    `ContentPadding`) и чистые `AvailableContentHeight` / `EstimatedContentHeight()`
    для оценки «влезает ли без прокрутки».
  - `WithLineSpacing` (WPF и Avalonia): зазор поднимается **только по верхнему** `Margin`
    (`EnsureLineGap(margin.Top)`), нижний сохраняется — между перенесёнными строками
    зазор больше не удваивается.
  - `roles.Height` / `assignments.Height` = `GovernanceHelpLayout.ListHeight` в обеих
    реализациях окна.
  - Визуальная группировка (заголовок / поля / кнопки) сохранена; `ScrollViewer` оставлен
    страховкой для уменьшенного окна.
- Изменённые файлы (ПРО): `Workspace1C.Pro/src/Governance/GovernanceHelpLayout.cs`,
  `Workspace1C.Pro/src/Governance/RolesWindow.cs`,
  `Workspace1C.Pro/src/Governance/RolesWindow.Avalonia.cs`,
  `Workspace1C.Pro/tests/Workspace1C.Pro.Tests/GovernanceTests.cs`.
- Тесты: `GovernanceTests` (классы `Governance*`) — пройдено 33, упало 0 (в т.ч. обновлённые
  `LayoutPolicy_ValuesWithinSpec`, `LineSpacing_AppliedToWrapPanelsAndLists_InBothRoleWindows`
  и новый `EstimatedContentHeight_FitsDefaultWindow`); полный прогон `Workspace1C.Pro.Tests` —
  285 пройдено, 0 упало.
- Бюджет: оценка `EstimatedContentHeight()` = 602 DIP ≤ `AvailableContentHeight` = 636 DIP
  (окно 700 − хром 32 − отступы 2×16) → при дефолтном размере прокрутка не требуется.
- Сборки: WPF (`net10.0-windows`) и Avalonia/Linux (`BuildLinux=true`, `net10.0`) — 0 ошибок.
- Коммит: `Workspace1C.Pro` (локально, без push; хэш — в отчёте задачи).
- Причина блокировки: нет (визуальная приёмка раскладки — за репортёром, issue не закрываем).

### #207 «Кнопка Очистить в поле поиска по настройкам» — DONE

- Последний комментарий до цикла: комментариев нет → обработан по описанию (Вариант А).
- Актуальное требование (описание): добавить в поле поиска по настройкам кнопку очистки.
- Суть: у поля поиска по настройкам (issue #201) не было кнопки сброса текста.
- Реализация (паритет WPF/Avalonia):
  - WPF (`Views/SettingsWindow.xaml`): в ячейку поля поиска добавлена кнопка
    `SettingsSearchClearButton` («✕» через `IconClose`), видимая только при непустом
    тексте; обработчик `OnSettingsSearchClear` (`Views/SettingsWindow.Search.cs`)
    очищает `SettingsSearchBox.Text` и возвращает фокус. Видимость переключается в
    `UpdateSettingsSearchResults`; пустой запрос закрывает попап и «ничего не найдено».
  - Avalonia (`Views/SettingsWindow.Avalonia.Search.cs`, `BuildSettingsSearchBar`):
    поле и кнопка объединены в `searchBoxHost`; кнопка `_settingsSearchClearButton`
    («✕» через `IconHelper.MakeIcon("IconClose", …)`) видна по наличию текста
    (`UpdateSettingsSearchResults`), клик очищает текст и возвращает фокус.
  - Локализация: добавлен ключ `Settings.Search.Clear` (RU «Очистить поиск»,
    EN «Clear search») в `Localization/Languages/ru.json` и `en.json`.
- Изменённые файлы: `Views/SettingsWindow.xaml`, `Views/SettingsWindow.Search.cs`,
  `Views/SettingsWindow.Avalonia.Search.cs`, `Localization/Languages/ru.json`,
  `Localization/Languages/en.json`, `Workspace1C.Tests/Issue207SettingsSearchClearTests.cs`.
- Тесты: новый `Issue207SettingsSearchClearTests` + `Issue201SettingsSearch*` —
  пройдено 69, упало 0; полный прогон `Workspace1C.Tests` — 9530 пройдено, 0 упало.
- Сборки: WPF (`net10.0-windows`) и Linux (`ForceLinux=true`, `net10.0`) — 0 ошибок.
- Коммит: `main` (локально, без push; хэш — в отчёте задачи).
- Причина блокировки: нет.

## Общий прогресс

- Найдено открытых Issues: 4
- Реализовано: 3 (#207, #203, #206)
- DONE: 3 (#207, #203, #206)
- READY: 1 (#195)
- Пропущено (последний комментарий от меня): 0
- Заблокировано: 0
- Требует уточнения (NEEDS_CLARIFICATION): 0

## Ограничения окружения

- Реальный RDP-сеанс для визуальной приёмки скруглений/заливки недоступен — проверка
  по #195/#206 выполняется на уровне чистой политики (юнит-тесты) и сборок; визуальная
  приёмка остаётся за репортёром (issues не закрываются).
- Прогон «Сборка» (build.yml) на Linux падает на платформенно-специфичных тестах — это
  существующее состояние, не связанное с циклом; релиз (release.yml) от него не зависит.

## Предыдущий цикл (1.0.1.169) — ЗАВЕРШЁН

- Версия: 1.0.1.169; опубликован релиз
  https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.169
  (ассеты `Workspace1C.exe`, `Workspace1C-linux-x64`).
- Коммиты: main `343f0379` (#195, #206, #203), ПРО `06b7334` (#203).
- Обработаны: #195, #206, #203; добавлены комментарии; отправлена новость в Telegram.
- Итог: правки по #195/#206 не подтверждены репортёром (регресс), по #203 — частично
  принято (остались «конские» вертикальные отступы). Все три перенесены в цикл 1.0.1.170.

## Восстановление

1. Изучить этот файл и [`plans/plan-1.0.1.170.md`](../plans/plan-1.0.1.170.md).
2. Проверить `git status`, теги и релизы (`gh release list`).
3. Проверить открытые Issues (`gh issue list --state open`).
4. Действия цикла 1.0.1.170 ещё не выполнялись: не публиковать релиз, не закрывать Issues,
   не отправлять Telegram — до отдельного этапа реализации.

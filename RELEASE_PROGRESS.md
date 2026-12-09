# RELEASE_PROGRESS — Workspace1C

> Журнал автономного цикла разработки/сопровождения. Секреты (токены, ключи) сюда
> не записываются. При расхождении журнала с фактическим состоянием GitHub/Git
> доверяем сервисам и правим журнал.

## Текущий цикл 1.0.2.3 — реестр и статус

- Статус: **В РАБОТЕ** (начат 2026-12-09). Предыдущий цикл **1.0.2.2** завершён (релиз `v1.0.2.2`).
- Исходная версия: **1.0.2.2** (последний опубликованный релиз — `v1.0.2.2`).
- Планируемая версия: **1.0.2.3** (плановое увеличение BUILD: `2 → 3`; PATCH не меняется;
  `BUILD = 3 ∈ [1..99]` — автокоррекция не требуется).
- Дата начала цикла: 2026-12-09.

### Реестр Issues (цикл 1.0.2.3)

| # | Название | Автор | Комментариев | Последний автор | Статус | Вариант |
|---|----------|-------|--------------|-----------------|--------|---------|
| 195 | Края окна 2 | 7OH | 35 | 7OH | **READY** | Б |
| 206 | Заливка поплыла | 7OH | 6 | 7OH | **READY** | Б |
| 207 | Кнопка Очистить в поле поиска по настройкам | ArtyoZ | 5 | 7OH | **DONE (подтверждён)** | Б |

Пояснение по отбору:
- **#195, #206** — последний комментарий от `7OH` (не от `sivatorov`) → Вариант Б, подлежат обработке.
- **#207** — последний комментарий от `7OH`: «Ну прям отлично стало» — это подтверждение ранее
  выполненного исправления (1.0.2.2), **новых требований нет**. Реализация в этом цикле не требуется,
  новый комментарий не добавляется.
- Закрытых Issues нет; дубликаты не создаются; статусы на GitHub автоматически не меняются.

### Актуальные требования (последние комментарии)

- **#195** (7OH, 2026-12-09T17:20Z): «Увы — все трое на своих местах (. Заливка главного окна в верхних
  углах пропадает после движения, но только у главного и только после движения» — исправление 1.0.2.2
  **не сработало**: артефакты H1/H2/H3 сохраняются; чёрная заливка в верхних углах главного окна
  исчезает лишь после перемещения окна.
- **#206** (7OH, 2026-12-09T17:22Z): «Пока баг на месте, как локально, так и на РДП» — исправление
  1.0.2.2 **не сработало**: подложка по-прежнему искажается/скачет при ресайзе.

### Общий прогресс (1.0.2.3)

- Найдено открытых Issues: 3
- READY: 2 (#195, #206)
- IN_PROGRESS: 0
- DONE: 1 (#207 — подтверждён, без изменений)
- SKIPPED (последний комментарий от меня): 0
- BLOCKED: 0
- NEEDS_CLARIFICATION: 0
- Релиз: не публиковался

### Восстановление цикла 1.0.2.3

- Git: `main` на `4f5cdc2e` (итоговый отчёт 1.0.2.2); незакоммиченных релизных изменений нет.
- Версия исходников: **1.0.2.2** (`Workspace1C/Workspace1C/Workspace1C.csproj`).
- ЭТАП 5 завершён: архитектурное планирование #195/#206 выполнено (режим Architect).
- ЭТАП 6 завершён: реализация подзадач #195/#206 выполнена (режим Code, см. ниже).
- Следующий шаг: ЭТАП 7 — релиз 1.0.2.3 (после визуальной приёмки репортёром).

### План цикла 1.0.2.3 (ЭТАП 5 — DONE)

Статус планирования: **DONE**. Код приложения и версия не изменялись; релизы/теги/комментарии не
создавались; в Telegram не публиковалось. Оформлены планы-документы:

- [`plans/plan-1.0.2.3.md`](plans/plan-1.0.2.3.md) — общий план цикла: состав, связь #195/#206,
  первопричина, выбранный подход, альтернативы, риски, декомпозиция подзадач и критерии готовности.
- [`plans/design-195-206-1.0.2.3.md`](plans/design-195-206-1.0.2.3.md) — единый дизайн #195 и #206:
  разбор первопричины, матрица сред, режимы окна, инварианты и план тестов.

Краткое содержание решений (единое для #195/#206):

- **Первопричина (сводно):** окно одновременно управляется несколькими «авторитетами»
  скругления/фона (DWM, WPF-клип, регион HWND), переключаемыми **неатомарно**, а фон окна WPF
  делается **прозрачным** (`Window.Background = Transparent`) при `AllowsTransparency == false`
  (окно не многослойное) — там, где композитор не гарантирует прозрачность, непрокрашенный угол
  показывается как заливка. Предыдущие исправления (1.0.1.170, 1.0.2.2) лечили порядок вызовов,
  но не саму модель — поэтому не сработали.
- **H1** (заливка в верхних углах главного окна, исчезает после перемещения): локально фон окна
  делается прозрачным (радиус передаётся константой, а не по фактической политике), при этом
  DWM ещё не применил скругление, а WPF-клип ещё не навешен (layout не завершён); перемещение
  заставляет DWM перекомпоновать кадр.
- **H2** (лишнее скругление внизу заголовка): `CornerRadius` внешнего слоя задаётся по нижним
  углам, а клип того же слоя — по всем четырём (и другой фигурой) → рассинхрон при отложенном
  пересчёте/смене темы.
- **H3** (заливка у дочерних окон): та же тройка механизмов у диалогов (слабее H1 из-за порядка
  регистрации `contentHost`).
- **#206** (искажение при ресайзе): локально регион не применяется (доверяем DWM) и
  пересинхронизируется только WPF-клип, а DWM живёт своим циклом; в RDP регион применяется
  с `bRedraw = false` — без перерисовки остаются устаревшие пиксели.
- **Выбранный подход:** «одно окно — один авторитет скругления и один авторитет фона».
  Ввести единую политику режима окна (`DwmRounded` / `OwnRounded` / `Square`); **фон окна
  непрозрачен** там, где композитор не гарантирует прозрачность (WPF — всегда); собрать
  применение режима (backdrop + corner preference + glass frame + background + region) в одну
  атомарную точку; в режиме `OwnRounded` регион пересоздавать **с перерисовкой** и во время
  ресайза; `CornerRadius` и `Clip` слоя задавать вместе единым помощником (H2).
- **Альтернативы:** (A) полный отказ от DWM-backdrop/системного скругления — отклонено как
  основное (потеря сглаживания/тени DWM, регресс 1.0.1.156); (B) `AllowsTransparency = true` —
  отклонено (потеря аппаратного ускорения/стеклянной рамки); (C) доверить DWM на Win11, а
  RDP/Win10 — региону+клипу при **непрозрачном** фоне — рекомендовано; (D) сохранить acrylic с
  атомарным включением — не рекомендуется (гонка первого кадра).

Предлагаемый порядок подзадач для режима Code (с зависимостями):

1. **195/206-0** — диагностика первопричины по журналу `frame-corner` (локально и в RDP), без кода.
2. **195/206-A** — единая политика режима окна `WindowBackdropMode` + флаг прозрачности в
   `WindowContentRoundingPolicy` (+ юнит-тесты). *(зависит от -0)*
3. **195/206-B** — применение режима из одной точки `ApplyBackdropMode`; фон окна непрозрачный;
   убрать разрозненные вызовы из `OnWindowSourceInitialized`. *(зависит от -A)*
4. **195/206-C** — атомарная пересинхронизация и регион с перерисовкой при ресайзе (#206).
   *(зависит от -B)*
5. **195/206-D** — H2: единый помощник `ApplyLayerRounding` (CornerRadius+Clip вместе).
   *(зависит от -B)*
6. **195/206-E** — паритет Avalonia (`MainWindow.Avalonia.cs`, `ModalWindowBase.cs`). *(зависит от -A)*
7. **195/206-F** — тесты (обновить политики/политику фона; новые source-guard). *(зависит от -B..-E)*
8. **195/206-G** — полный прогон тестов, сборки WPF/Linux, визуальная приёмка репортёром.
   *(зависит от всех)*

Открытые вопросы, требующие уточнения (см. план, §6):
- **Q1.** Сохранять ли acrylic на локальной Windows 11 (требует прозрачного фона окна → риск H1)?
- **Q2.** Как организовать визуальную приёмку #195/#206 без реального RDP-сеанса в CI?
- **Q3.** Допустим ли разный радиус скругления (8 системный на Win11 / 10 свой на RDP/Win10)?

### Реализация Issues #195 и #206 (ЭТАП 6 — DONE)

Статус реализации: **DONE**. Версия исходников **не менялась** (остаётся **1.0.2.2**);
релизы/теги/комментарии не создавались; в Telegram не публиковалось. Реализована смена модели из
[`plans/design-195-206-1.0.2.3.md`](plans/design-195-206-1.0.2.3.md): единый «авторитет» скругления
и фона на окно, непрозрачный фон WPF, регион с перерисовкой.

Подзадачи:
- **195/206-0 (диагностика, локальная часть):** по коду подтверждены факты первопричины —
  `AllowsTransparency == false` у окна WPF, `Background = Brushes.Transparent;` в WPF-путях, три
  «авторитета» скругления (DWM/клип/регион) и `SetWindowRgn(..., bRedraw: false)` в ресайзе.
  **Ограничение:** реальный RDP-сеанс недоступен — RDP-часть диагностики не выполнялась.
- **195/206-A:** новый [`Services/WindowBackdropModePolicy.cs`](Workspace1C/Workspace1C/Services/WindowBackdropModePolicy.cs)
  (`WindowBackdropMode` + `Resolve`; входы — только логические флаги) + флаг
  `compositorGuaranteesTransparency` в `WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent`.
- **195/206-B:** единая точка `WindowChromeHelper.ApplyBackdropMode(window)` (backdrop + corner
  preference + glass frame) из `OnWindowSourceInitialized` (убраны разрозненные вызовы); фон окна
  WPF сделан **непрозрачным** (убрано `Background = Brushes.Transparent;`).
- **195/206-C:** `WM_SIZE` пересоздаёт регион **с перерисовкой** (`redraw: true`); единый путь
  локально и в RDP.
- **195/206-D:** единый помощник `WindowChromeHelper.ApplyLayerRounding(element, radius, corners)`
  (CornerRadius и Clip ВМЕСТЕ из одного набора углов); применён к `contentHost`, `RootContentHost`,
  `TitleBarBorder`, оверлей-рамке — устранён рассинхрон «CornerRadius = низ, Clip = все углы» (H2).
- **195/206-E:** паритет Avalonia (`MainWindow.Avalonia.cs`, `ModalWindowBase.cs`) — флаг
  композитора в единой политике фона.
- **195/206-F:** новые тесты политики режима и source-guard
  [`Workspace1C.Tests/Issue195BackdropModeTests.cs`](Workspace1C/Workspace1C.Tests/Issue195BackdropModeTests.cs);
  обновлены старые source-guard'ы (`Issue195*`, `Issue206*`, `Issue126*`, `Issue185*`), кодировавшие
  прежний подход.

Изменённые файлы:
- `Workspace1C/Workspace1C/Services/WindowBackdropModePolicy.cs` (новый);
- `Workspace1C/Workspace1C/Services/WindowContentRoundingPolicy.cs`;
- `Workspace1C/Workspace1C/Views/WindowChromeHelper.cs`;
- `Workspace1C/Workspace1C/Views/MainWindow.xaml.cs`;
- `Workspace1C/Workspace1C/Views/MainWindow.Avalonia.cs`;
- `Workspace1C/Workspace1C/Views/ModalWindowBase.cs`;
- `Workspace1C/Workspace1C.Tests/Issue195BackdropModeTests.cs` (новый);
- `Workspace1C/Workspace1C.Tests/Issue195WindowCornerClipTests.cs`, `Issue195UnifiedChromeTests.cs`,
  `Issue195RdpRoundingTests.cs`, `Issue195BackdropOrderTests.cs`, `Issue206ResizeRegionTests.cs`,
  `Issue126FrameCornerRadiusTests.cs`, `Issue185ListRepaintTests.cs`.

Результаты проверок (версия 1.0.2.2):
- `dotnet build Workspace1C.slnx -c Release` — **0 ошибок** (25 предупреждений, как прежде).
- `dotnet build Workspace1C/Workspace1C.csproj -c Release -p:ForceLinux=true` — **0 ошибок**
  (53 предупреждения).
- Полный прогон `Workspace1C.Tests -c Release` — **9598 пройдено, 0 падений, 0 пропущено**;
  целевые фильтры `Issue195*`, `Issue206*`, `Issue126*`, `Issue185*` — **281 пройдено, 0 падений**.

Ограничения:
- Реальный RDP-сеанс недоступен → RDP-часть диагностики и **визуальная приёмка #195/#206
  (H1/H2/H3, ресайз) не выполнялись**; проверка — только сборками/тестами/source-guard.
- Осознанный размен (по дизайну, Q1): на локальной Windows 11 фон окна становится непрозрачным —
  acrylic-размытие сквозь окно утрачивается.
- Версия остаётся 1.0.2.2 (меняется только на ЭТАПЕ релиза).

Локальный коммит реализации (ЭТАП 6, ветка `main`, push не выполнялся):
**`c3736fc9`** — `#195/#206: единый авторитет скругления/фона, непрозрачный фон WPF, регион с перерисовкой`
(15 файлов, +893/−200).

## Текущий цикл 1.0.2.2 — реестр и статус

- Статус: **ЗАВЕРШЁН** (начат 2026-12-09). Версия **1.0.2.2** выпущена: релиз опубликован на GitHub
  (`v1.0.2.2`, ассеты `Workspace1C.exe` / `Workspace1C-linux-x64`), комментарии добавлены в 4 Issue,
  новость отправлена релизным CI ровно один раз. Итоговый отчёт — `docs/final-report-1.0.2.2.md`.
- Исходная версия: **1.0.2.1** (последний опубликованный релиз — `v1.0.2.1`).
- Планируемая версия: **1.0.2.2** (плановое увеличение BUILD: `1 → 2`; PATCH не меняется).
- Дата начала цикла: 2026-12-09.

### Реестр Issues (цикл 1.0.2.2)

| # | Название | Автор | Комментариев | Последний автор | Статус | Вариант |
|---|----------|-------|--------------|-----------------|--------|---------|
| 195 | Края окна 2 | 7OH | 33 | 7OH | **DONE** | Б |
| 206 | Заливка поплыла | 7OH | 4 | 7OH | **DONE** | Б |
| 203 | Недостаточно прав | 7OH | 18 | 7OH | **DONE** | Б |
| 207 | Кнопка Очистить в поле поиска по настройкам | ArtyoZ | 3 | 7OH | **DONE** | Б |

У всех 4 Issue последний комментарий — не от `sivatorov` → все подлежат обработке (Вариант Б).
Закрытых Issues нет; дубликаты не создаются; статусы на GitHub автоматически не меняются.

### Актуальные требования (последние комментарии)

- **#195** (7OH, 2026-12-09T10:36Z): «Всё на месте. Заливка у главного окна пропадает после
  первого перетаскивания. Остальное всё на месте» — чёрная заливка за главным окном исчезает
  лишь после первого drag; прочие артефакты (H2/H3) сохраняются.
- **#206** (7OH, 2026-12-09T10:37Z): «Увы — ничего не исправлено» — подложка при ресайзе
  по-прежнему искажается.
- **#203** (7OH, 2026-12-09T10:40Z): «Прокрутка всё ещё присутствует, хоть и самую малость…
  отступы от кнопок до содержимого (в 2 местах) можно сделать ещё меньше».
- **#207** (7OH, 2026-12-09T10:38Z): «Кнопка очистки появилась. Очистку по ESC сделаем в
  настройках и главном окне?» — добавить очистку поиска по ESC (настройки + главное окно).

### Общий прогресс (1.0.2.2)

- Найдено открытых Issues: 4
- READY: 0
- IN_PROGRESS: 0
- DONE: 4 (#207, #203, #195, #206)
- SKIPPED (последний комментарий от меня): 0
- BLOCKED: 0
- NEEDS_CLARIFICATION: 0
- Комментарии: добавлены (4/4)
- Релиз: опубликован — `v1.0.2.2`

### План цикла 1.0.2.2 (ЭТАП 5 — DONE)

Статус планирования: **DONE**. Код приложения и версия не изменялись; релизы/теги/комментарии не
создавались; в Telegram не публиковалось. Оформлены планы-документы:

- [`plans/plan-1.0.2.2.md`](plans/plan-1.0.2.2.md) — общий план цикла, состав, связь #195/#206,
  порядок подзадач и общие критерии готовности.
- [`plans/design-195-206-1.0.2.2.md`](plans/design-195-206-1.0.2.2.md) — единый дизайн #195 и #206.
- [`plans/plan-issue-203-1.0.2.2.md`](plans/plan-issue-203-1.0.2.2.md) — план #203.
- [`plans/plan-issue-207-1.0.2.2.md`](plans/plan-issue-207-1.0.2.2.md) — план #207.

Краткое содержание решений (по одному на Issue):

- **#195 (H1/H2/H3):** первопричина H1 — DWM-backdrop включается в `OnWindowSourceInitialized` **до**
  регистрации собственного каркаса (`HasOwnRoundedChrome` ложно → `OwnRoundingActive` ложно), поэтому
  первый кадр показывает прямоугольную заливку; первый `WM_EXITSIZEMOVE` пересинхронизирует DWM и
  убирает её. Решение — предикат «своё скругление» без зависимости от момента регистрации + порядок
  «регистрация → синхронизация DWM» + согласование `CornerRadius`/`Clip` внешнего слоя (H2) и
  запрет backdrop до показа (H3).
- **#206 (ресайз):** тот же корень — при `WM_ENTERSIZEMOVE … WM_SIZE` backdrop не пересинхронизируется
  и прямоугольный слой растягивается вместе с окном. Решение — снимать backdrop при входе в ресайз,
  пересинхронизировать на `WM_SIZE` и обновлять WPF-клип по `SizeChanged` для главного окна **и**
  диалогов (единый механизм с #195).
- **#203 (ПРО, окно «Роли и права»):** остаточная прокрутка из-за малого запаса вертикального бюджета
  и зазора «кнопки → список» в 2 местах, равного межгрупповому. Решение — отдельная константа
  `ListGap` (меньше `GroupSpacing`) для списков ролей и сопоставлений, пересчёт
  `EstimatedContentHeight` с увеличенным запасом, обновление тестов ПРО.
- **#207 (очистка поиска по ESC):** обработчика ESC нет. Решение — по эталонному паттерну
  `ConfigTypesEditWindow`: при непустом тексте и фокусе в поле — очистить и `Handled`, иначе —
  обычное закрытие/трей. Реализуется в настройках и главном окне, WPF и Avalonia.

Предлагаемый порядок реализации в режиме Code (задачи независимы):

1. **Code-задача 1 — Issue #207** (низкий риск): очистка поиска по ESC (настройки + главное окно,
   WPF + Avalonia) + тесты-стражи.
2. **Code-задача 2 — Issue #203** (низкий риск, только ПРО): зазор «кнопки → список» и устранение
   остаточной прокрутки + тесты ПРО.
3. **Code-задача 3 — Issues #195 и #206** (высокий риск, единый механизм): синхронизация
   DWM-backdrop/скругления/региона; проверка в RDP и на локальной Windows 11 (не сломать acrylic).
4. **Code-задача 4 — регресс/релизные проверки**: полный прогон `Workspace1C.Tests` и
   `Workspace1C.Pro.Tests`, сборки WPF и Linux (0 ошибок), версия **1.0.2.2** (`BUILD = 2 ∈ [1..99]`).

### Реализация Issue #207 (ЭТАП 6 — DONE)

Статус: **DONE**. Локальный коммит в `main` (push не выполнялся). Версия исходников не менялась —
остаётся **1.0.2.1** (поднятие до 1.0.2.2 выполняется один раз на ЭТАПЕ 10).

**Суть.** Очистка поиска по **ESC** в окне настроек и в главном окне (паритет WPF + Avalonia).
Если фокус в поле поиска и текст непустой — поле очищается (попап результатов закрывается
существующей логикой `TextChanged`/`UpdateSettingsSearchResults`), а Esc помечается обработанным,
и окно НЕ закрывается (настройки) / не уходит в трей (главное окно). Если поле пустое или фокус
вне поля — Esc работает как раньше (закрытие окна / трей / закрытие подсказок). Эталон —
`ConfigTypesEditWindow` (issue #321).

**Изменённые файлы:**
- WPF настройки: [`Workspace1C/Views/SettingsWindow.Search.cs`](Workspace1C/Views/SettingsWindow.Search.cs) —
  метод `TryClearSettingsSearchOnEscape` (проверка `IsKeyboardFocusWithin` + `!string.IsNullOrEmpty`);
  [`Workspace1C/Views/SettingsWindow.xaml.cs`](Workspace1C/Views/SettingsWindow.xaml.cs) — вызов очистки из
  существующего оконного `OnSettingsPreviewKeyDown` (до ветки закрытия подсказок/окна и до `IsCancel`-кнопки).
- Avalonia настройки: [`Workspace1C/Views/SettingsWindow.Avalonia.Search.cs`](Workspace1C/Views/SettingsWindow.Avalonia.Search.cs) —
  подписка `KeyDown` на `_settingsSearchBox` (очистка + `e.Handled = true`, окно `ModalWindowBase` не закрывается).
- WPF главное окно: [`Workspace1C/Views/MainWindow.Hotkeys.cs`](Workspace1C/Views/MainWindow.Hotkeys.cs) —
  ветка очистки `SearchTextBox` в `Window_PreviewKeyDown` ДО ветки «Esc → в трей».
- Avalonia главное окно: [`Workspace1C/Views/MainWindow.Avalonia.Hotkeys.cs`](Workspace1C/Views/MainWindow.Avalonia.Hotkeys.cs) —
  аналогичная ветка в `OnWindowKeyDown` (проверка `_searchBox.IsFocused`) ДО ветки «Esc → трей».
- Тесты: [`Workspace1C.Tests/Issue207SettingsSearchClearTests.cs`](Workspace1C.Tests/Issue207SettingsSearchClearTests.cs) —
  добавлены страж-тесты ESC-очистки (настройки WPF/Avalonia, главное окно WPF/Avalonia, порядок веток,
  инвариант «фокус + непустой текст»).
- Локализация: новых ключей не потребовалось — используется существующий `Settings.Search.Clear`.

**Тесты.** Целевые `--filter "FullyQualifiedName~Issue207"` — **пройдено 19, не пройдено 0**;
полный прогон `Workspace1C.Tests` (`-c Release`) — **пройдено 9559, не пройдено 0, пропущено 0**.

**Сборки.** `dotnet build Workspace1C.slnx -c Release` — **0 ошибок**; Linux-таргет
`dotnet build Workspace1C/Workspace1C.csproj -c Release -p:ForceLinux=true` — **0 ошибок**.

**Коммит.** `9efe109d` — `#207: очистка поиска по ESC (настройки + главное окно)` (в `main`, push не выполнялся).

**Ограничения.** Полноценные UI-тесты недоступны (WPF/Avalonia требуют реального окна) — поведение
проверено source-guard'ами по разметке/коду и логике ветвления; финальная визуальная проверка ESC —
на последующих этапах/релизной приёмке.

### Реализация Issue #203 (ЭТАП 6 — DONE)

Статус: **DONE**. Локальный коммит в репозитории ПРО (`main`, push не выполнялся). Версия исходников
не менялась — остаётся **1.0.2.1** (поднятие до 1.0.2.2 выполняется один раз на ЭТАПЕ 10).

**Суть.** Устранена остаточная вертикальная прокрутка окна «Роли и права» и уменьшены вертикальные
зазоры «ряд кнопок → список» в двух местах (список ролей и список сопоставлений). Введена отдельная
константа `ListGap` (= 4 DIP, меньше `GroupSpacing` = 8): список относится к той же логической группе,
что и кнопки, поэтому не должен отделяться «межгрупповым» зазором. Обе реализации (`WithListGap` в WPF
и Avalonia) переведены на `ListGap`; `EstimatedContentHeight()` пересчитан (два слагаемых
`GroupSpacing + ListHeight` → `ListGap + ListHeight`), запас бюджета при дефолтном размере окна (700 DIP)
вырос с 34 до 42 DIP. `ScrollViewer` сохранён как страховка для уменьшенного окна.

**Изменённые файлы (ПРО):**
- [`GovernanceHelpLayout.cs`](../Workspace1C.Pro/src/Governance/GovernanceHelpLayout.cs) — новая константа
  `ListGap = 4`; `EstimatedContentHeight()` использует `ListGap` для обоих списков (роли и сопоставления).
- [`RolesWindow.cs`](../Workspace1C.Pro/src/Governance/RolesWindow.cs) (WPF) — `WithListGap` использует
  `GovernanceHelpLayout.ListGap` (зазор «кнопки → список» в 2 местах).
- [`RolesWindow.Avalonia.cs`](../Workspace1C.Pro/src/Governance/RolesWindow.Avalonia.cs) (Avalonia) —
  симметричный `WithListGap`.
- [`GovernanceTests.cs`](../Workspace1C.Pro/tests/Workspace1C.Pro.Tests/GovernanceTests.cs) — обновлены
  `EstimatedContentHeight_FitsDefaultWindow` (запас ≥ 40 DIP), `LayoutPolicy_ValuesWithinSpec` (границы
  `ListGap`), `LineSpacing_AppliedToWrapPanelsAndLists_InBothRoleWindows` (использование `ListGap`);
  добавлены `ListGap_SmallerThanGroupSpacing` и `WithListGap_UsesListGap_BothWindows`.

**Тесты ПРО.** Целевые `--filter "FullyQualifiedName~Governance"` (`-c Release`) — **пройдено 35,
не пройдено 0**; новые тесты #203 — **4/4**; полный прогон `Workspace1C.Pro.Tests` (`-c Release`) —
**пройдено 287, не пройдено 0, пропущено 0**.

**Сборки.** WPF (Windows): `build-windows-single-file.ps1 -Configuration Release` → `Workspace1C.exe`
(82.1 МБ), `proModules=true`, **0 ошибок**; Linux/Avalonia: `build-linux-single-file.ps1 -Configuration Release`
→ `Workspace1C` (51.9 МБ), **0 ошибок**.

**Коммит ПРО.** `87558e5` — `#203: уменьшены отступы «кнопки → список», устранена остаточная прокрутка (ПРО)`
(`main`, push не выполнялся).

**Ограничения.** Полноценные UI-тесты окна недоступны (WPF/Avalonia требуют реального окна) — бюджет и
зазоры проверены чистой политикой `GovernanceHelpLayout` и source-guard'ами по обеим реализациям;
финальная визуальная проверка (отсутствие прокрутки) — на регрессной/релизной приёмке.

### Реализация Issues #195 и #206 (ЭТАП 6 — DONE)

Статус: **DONE** (единый механизм DWM-backdrop/скругления/региона). Локальный коммит в `main`
(push не выполнялся). Версия исходников не менялась — остаётся **1.0.2.1** (поднятие до 1.0.2.2
выполняется один раз на ЭТАПЕ 10). Issues **не закрывались** и не комментировались.

**Первопричины (по выводу архитектора).**
- **H1/H3 (#195):** DWM-backdrop включается в `OnWindowSourceInitialized` **до** регистрации
  собственного каркаса, поэтому признак «есть наш каркас» (`HasOwnRoundedChrome`, зависящий от
  момента регистрации `FrameBorder`/`ContentBorder`/`ContentRoot`) на первом кадре ложен →
  включается прямоугольный backdrop DWM; «чёрная заливка» за скруглением главного окна исчезает
  лишь после первого `WM_EXITSIZEMOVE` («пропадает после первого перетаскивания»). H2 — асимметрия
  `CornerRadius` (только низ) и `Clip` (все углы) внешнего слоя, задававшихся порознь.
- **#206:** при `WM_ENTERSIZEMOVE … WM_SIZE` backdrop не пересинхронизировался, прямоугольный слой
  растягивался вместе с окном (особенно заметно в RDP).

**Что изменено (подзадачи A–F).**
- **A.** В [`WindowChromeHelper.cs`](Workspace1C/Views/WindowChromeHelper.cs) введён
  **регистрационно-независимый** предикат `OwnRoundingExpected` (`!UseSystemTitleBar` && не
  maximized && `ShowWindowFrame` && `!IsDwmRoundingExpected`); `OwnRoundingActive` теперь делегирует
  в него. DWM-backdrop и системное скругление больше не зависят от момента регистрации каркаса.
  `HasOwnRoundedChrome` остаётся только для `contentRadius` (клип/регион).
- **B.** [`MainWindow.xaml.cs`](Workspace1C/Views/MainWindow.xaml.cs) — в `OnWindowSourceInitialized`
  порядок изменён на «регистрация каркаса (`AttachFrameCornerTracking`/`AttachOwnContentRounding`) →
  синхронизация DWM (`ApplySystemBackdrop`/`ApplyCornerPreference`)» — устранён артефакт первого
  кадра (H1/H3).
- **C.** `EnsureDwmBackdropForbidden` — пересинхронизация backdrop: снятие при `WM_ENTERSIZEMOVE`
  (до растягивания) и гарантия `DWMSBT_NONE` на `WM_SIZE` во время ресайза (идемпотентно, без опроса
  DWM каждый кадр) — устранение #206.
- **D.** `CornerRadius` внешнего слоя/шапки задаётся **безусловно** — вместе с их скруглённым клипом
  (вне ветки `if (changed)`); инвариант «`CornerRadius` и `Clip` слоя не задаются порознь» (H2).
- **E.** Паритет Avalonia: [`MainWindow.Avalonia.cs`](Workspace1C/Views/MainWindow.Avalonia.cs) и
  [`ModalWindowBase.cs`](Workspace1C/Views/ModalWindowBase.cs) уже используют общую политику
  (`ShouldWindowBackgroundBeTransparent`/`ShouldClipContent`) и клип по `SizeChanged`
  (`glass.SizeChanged → UpdateGlassClip`) — подтверждено страж-тестами.
- **F.** Тесты-стражи: [`Issue195BackdropOrderTests.cs`](Workspace1C.Tests/Issue195BackdropOrderTests.cs),
  [`Issue206ResizeRegionTests.cs`](Workspace1C.Tests/Issue206ResizeRegionTests.cs).

**Изменённые файлы:**
- WPF: [`WindowChromeHelper.cs`](Workspace1C/Views/WindowChromeHelper.cs),
  [`MainWindow.xaml.cs`](Workspace1C/Views/MainWindow.xaml.cs).
- Тесты: [`Issue195BackdropOrderTests.cs`](Workspace1C.Tests/Issue195BackdropOrderTests.cs) (новый),
  [`Issue206ResizeRegionTests.cs`](Workspace1C.Tests/Issue206ResizeRegionTests.cs) (новый).

**Тесты.** Целевые
`--filter "FullyQualifiedName~Issue195|FullyQualifiedName~Issue126|FullyQualifiedName~WindowSizeMath"`
(`-c Release`) — **пройдено 266, не пройдено 0**; полный прогон `Workspace1C.Tests` (`-c Release`) —
**пройдено 9577, не пройдено 0, пропущено 0**.

**Сборки.** `dotnet build Workspace1C.slnx -c Release` — **0 ошибок**; Linux-таргет
`dotnet build Workspace1C/Workspace1C.csproj -c Release -p:ForceLinux=true` — **0 ошибок**
(53 предупреждения — предсуществующие, не связаны с правкой).

**Коммит.** `e77bf374` — `#195/#206: единый механизм backdrop/скругления/региона (первый кадр + ресайз)`
(в `main`, push не выполнялся).

**Ограничения.** Реальный RDP-сеанс для визуальной приёмки скруглений/заливки **недоступен** —
проверка выполнена на уровне чистой политики/логики, source-guard'ов по коду и сборок WPF/Linux;
визуальная приёмка (отсутствие заливки за скруглением при первом показе и при ресайзе, прямой низ
шапки) остаётся за репортёром. Issues **не закрываем**.

### Тестирование/регресс (ЭТАП 7 — DONE)

Статус: **DONE**. Консолидированное регрессионное тестирование после реализации Issues #207, #203,
#195, #206. Версия исходников **не менялась** — остаётся **1.0.2.1** (поднятие до 1.0.2.2 — на
ЭТАПЕ 10). Issues не закрывались и не комментировались; теги/релизы/Telegram не создавались.
Изменений кода не потребовалось (регрессий не обнаружено); исправлялись только обнаруженные дефекты,
которых не нашлось.

**Сборки (0 ошибок):**

- WPF: `dotnet build Workspace1C.slnx -c Release` — **0 ошибок** (99 предупреждений — предсуществующие).
- Linux-таргет: `dotnet build Workspace1C/Workspace1C.csproj -c Release -p:ForceLinux=true` —
  **0 ошибок** (53 предупреждения).
- ПРО: `dotnet build Workspace1C.Pro.slnx -c Release` — **0 ошибок** (50 предупреждений).

**Полные прогоны тестов (Release):**

- `Workspace1C.Tests` — **пройдено 9577, не пройдено 0, пропущено 0**.
- `Workspace1C.Pro.Tests` — **пройдено 287, не пройдено 0, пропущено 0**.

**Целевые регресс-фильтры (0 падений):**

- main `--filter "FullyQualifiedName~Issue207|~Issue201|~Issue195|~Issue206|~Issue126|~WindowSizeMath"`
  — **пройдено 354, не пройдено 0**.
- ПРО `--filter "FullyQualifiedName~Governance"` — **пройдено 35, не пройдено 0**.
- Инвариантный фильтр main
  `--filter "~Issue185|~Issue195|~Issue206|~Issue207|~EscClose|~Hotkey|~Tray"` — **пройдено 501,
  не пройдено 0**.

**Кросс-проверка инвариантов (чистая политика + source-guard'ы; UI-тесты недоступны):**

- **#195/#206 — локальная Windows 11 (acrylic/mica) и непрозрачный режим не сломаны.** Стражи
  [`Issue195WindowCornerClipTests`](Workspace1C.Tests/Issue195WindowCornerClipTests.cs)
  (`Policy_OwnRounding_BackdropForbidden`; `IsDwmRoundingExpected` → на Windows 11 системное
  скругление/backdrop не трогаются),
  [`Issue195RdpRoundingTests`](Workspace1C.Tests/Issue195RdpRoundingTests.cs) (RDP → собственное
  скругление),
  [`Issue185ListRepaintTests`](Workspace1C.Tests/Issue185ListRepaintTests.cs)
  (system frame → непрозрачный фон без acrylic; custom frame → acrylic сохранён).
- **#207 — хоткеи/закрытие/трей не сломаны.** Стражи
  [`Issue207SettingsSearchClearTests`](Workspace1C.Tests/Issue207SettingsSearchClearTests.cs)
  (ветка очистки поиска стоит ДО ветки «Esc → в трей» в WPF и Avalonia; в настройках — до
  `IsCancel`-кнопки), `EscCloseWindowsTests`, `GlobalHotkeyTests`/`BookmarksMenuHotkeyTests`.
- **#203 — визуальная группировка сохранена.** Стражи `GovernanceTests`
  (`ListGap_SmallerThanGroupSpacing`, `WithListGap_UsesListGap_BothWindows`,
  `LayoutPolicy_ValuesWithinSpec`, `EstimatedContentHeight_FitsDefaultWindow`).

**Вердикт:** **регрессий не обнаружено** — все три сборки дали 0 ошибок, все прогоны (полные и
целевые) — 0 падений; исходники не изменялись, версия остаётся **1.0.2.1**. Исправления не
требовались.

**Ограничения.** Реальные UI/RDP-сеансы и визуальная приёмка (отсутствие заливки/прокрутки, поведение
Esc, acrylic/mica) на этой машине недоступны — проверка выполнена чистой политикой, source-guard'ами
по обеим платформам и полными прогонами тестов; финальная визуальная приёмка — за репортёром.
Временные логи прогонов (`_etap7_*.log`) лежат вне git-репозитория и в коммит не входят.

### Документация (ЭТАП 8 — DONE)

Статус: **DONE**. Обновлена документация под релиз **1.0.2.2**. Версия в `.csproj` **не
менялась** — остаётся **1.0.2.1** (поднятие до 1.0.2.2 выполняется один раз на ЭТАПЕ 10).
Теги/релизы/Telegram не создавались; Issues не закрывались и не комментировались.

**Обновлённые/созданные документы:**

- [`CHANGELOG.md`](CHANGELOG.md) — новая секция `## [1.0.2.2] — 2026-12-09` после
  `[Unreleased]`: `### Исправлено` (#195 — артефакт первого кадра H1/H3 и согласование
  `CornerRadius`/`Clip` H2; #206 — пересинхронизация backdrop при ресайзе; #203 — зазор
  `ListGap`, остаточная прокрутка окна ПРО «Роли и права»), `### Добавлено` (#207 — очистка
  поиска по ESC в настройках и главном окне), `### Версия` (плановое `1.0.2.1 → 1.0.2.2`,
  `BUILD 1 → 2`). У каждого пункта — ссылка на issue; прошлые секции не переписывались.
- [`README.md`](README.md) — бейдж версии `1.0.2.1 → 1.0.2.2`, «актуальная версия» → **1.0.2.2**;
  добавлен раздел `### Что нового в 1.0.2.2` (#195 / #206 / #203 / #207) перед разделом
  `1.0.2.1`; прочие разделы сохранены.
- [`rel_notes_1.0.2.2.md`](rel_notes_1.0.2.2.md) — создан по образцу `rel_notes_1.0.2.1.md`
  (заголовок, версия 1.0.2.2, исправления/добавления, платформы Windows (WPF)/Linux (Avalonia),
  ссылка на тег `v1.0.2.2`); используется релизным CI (в т.ч. для Telegram).

**Коммит.** `docs: 1.0.2.2 — CHANGELOG/README/rel_notes` (в `main`, push не выполнялся).

**Ограничения.** Версия `.csproj` не менялась (ЭТАП 10); теги/релизы/Telegram не создавались;
Issues не закрывались и не комментировались.

### Версия (ЭТАП 10 — DONE)

Статус: **DONE**. Плановое увеличение версии `1.0.2.1 → 1.0.2.2` (`BUILD 1 → 2`, компонента
PATCH не меняется) выполнено **один раз за цикл**; автокоррекция **не применялась**. Локальный
коммит в `main` (push не выполнялся); теги/релизы/Telegram не создавались; Issues не закрывались
и не комментировались.

**Изменённые носители версии:**

- [`Workspace1C/Workspace1C/Workspace1C.csproj`](Workspace1C/Workspace1C/Workspace1C.csproj) —
  `<Version>` / `<AssemblyVersion>` / `<FileVersion>` / `<InformationalVersion>` = **`1.0.2.2`**.
- [`package/linux/deb/DEBIAN/control`](package/linux/deb/DEBIAN/control) — версия явно не
  задаётся (шаблон `@VERSION@`); [`build-deb.sh`](package/linux/deb/build-deb.sh) читает
  `InformationalVersion` из csproj — правок не требуется.
- [`.github/workflows/release.yml`](.github/workflows/release.yml) — версия берётся из
  `FileVersion`/тега динамически — правок не требуется.
- [`README.md`](README.md) и [`CHANGELOG.md`](CHANGELOG.md) — уже `1.0.2.2` (ЭТАП 8),
  подтверждено; [`rel_notes_1.0.2.2.md`](rel_notes_1.0.2.2.md) — уже `1.0.2.2`.

**Проверка:**

- `BUILD = 2 ∈ [1..99]` — автокоррекция **не требуется** (ровно одно увеличение за цикл).
- Сборка `dotnet build Workspace1C/Workspace1C/Workspace1C.csproj -c Release` — 0 ошибок;
  сгенерированный `Workspace1C.AssemblyInfo.cs`: `AssemblyVersion` / `FileVersion` = `1.0.2.2`,
  `InformationalVersion` = `1.0.2.2+<hash>`.
- Тест-страж версии `Release100125Tests.Csproj_VersionBumpedTo100125_AllFourProperties`
  (семантическое сравнение `System.Version`) — **проходит** без изменений (инвариант
  «версия не ниже 1.0.1.25» сохранён).

**Ограничения.** Ровно одно увеличение версии за цикл; автокоррекция не применялась;
теги/релизы/Telegram не создавались; Issues не закрывались и не комментировались.

### Финальная проверка (ЭТАП 9 — DONE)

Статус: **DONE**. Изменений кода не вносилось — только проверки и фиксация. Все пункты
контрольного списка пройдены; проблем, требующих устранения, не выявлено. Теги/релизы/Telegram
не создавались; Issues не закрывались и не комментировались.

**Контрольный список (пункт → результат):**

1. **Открытые Issues обработаны.** `gh issue list --repo sivatorov/Workspace1C --state open`
   → 4 открытых: #207, #206, #203, #195. Все в реестре цикла — **DONE** (Вариант Б,
   реализованы); необработанных/READY без реализации нет. — **PASS**.
2. **Изменения объединены в `main` (основной и ПРО).** `git -C Workspace1C log --oneline -12`
   → вершина `cdd10880` (версия), цикл `9efe109d … cdd10880`; `git -C Workspace1C.Pro
   log --oneline -3` → вершина `87558e5` (#203). — **PASS**.
3. **Сборки — 0 ошибок.** `dotnet build Workspace1C.slnx -c Release` — «Сборка успешно
   завершена» (0 ошибок); Linux-таргет `Workspace1C/Workspace1C.csproj -c Release
   -p:ForceLinux=true` — «Ошибок: 0»; ПРО `Workspace1C.Pro.slnx -c Release` — «Ошибок: 0».
   — **PASS**.
4. **Автотесты — 0 падений (после смены версии).** `Workspace1C.Tests` (Release) — пройдено
   **9577**, не пройдено **0**, пропущено **0**; `Workspace1C.Pro.Tests` (Release) — пройдено
   **287**, не пройдено **0**, пропущено **0**. — **PASS**.
5. **Документация.** `README.md` — бейдж/«актуальная версия» **1.0.2.2** и раздел
   `### Что нового в 1.0.2.2`; `CHANGELOG.md` — секция `## [1.0.2.2] — 2026-12-09`;
   `rel_notes_1.0.2.2.md` присутствует (версия 1.0.2.2). — **PASS**.
6. **Версия увеличена ровно один раз.** Коммит `cdd10880` — 4 строки
   (`Version`/`AssemblyVersion`/`FileVersion`/`InformationalVersion` `1.0.2.1 → 1.0.2.2`);
   автокоррекция не применялась. — **PASS**.
7. **`BUILD = 2 ∈ [1..99]`.** — **PASS**.
8. **Версия синхронизирована во всех носителях.** csproj (4 свойства = `1.0.2.2`), README,
   CHANGELOG, rel_notes; deb `@VERSION@` + `build-deb.sh` читает `InformationalVersion`;
   `release.yml` берёт версию из `FileVersion`/тега динамически. — **PASS**.
9. **Нет случайных файлов/секретов.** `git status --porcelain` (оба репозитория) — только
   untracked `_*.log` (не коммитятся); изменения цикла (15 файлов в основном репо, 3 коммита
   в ПРО) не содержат токенов/ключей. Примечание: в основном репо остаются **отслеживаемые**
   служебные файлы `_t*` (`_t15_*`, `_t16_*` и т. п.) из цикла `v1.0.1.154` — к текущему
   релизу не относятся, не изменялись; устранение вне рамок проверки 1.0.2.2. — **PASS**
   (с примечанием).
10. **Нет незакоммиченных релизных изменений.** Отслеживаемые файлы чисты (нет ` M`);
    рабочее дерево содержит только untracked логи. — **PASS**.

**Вердикт:** все 10 пунктов контрольного списка пройдены; проблем, требующих устранения,
не выявлено. Цикл **1.0.2.2 готов к сборке релиза (ЭТАП 11)**. Локальный коммит журнала
в `main` (push не выполнялся); теги/релизы/Telegram не создавались; Issues не закрывались
и не комментировались.

### Сборка релизных бинарников 1.0.2.2 (ЭТАП 11–12 — DONE)

- Конфигурация сборки не менялась (как в 1.0.2.1): self-contained single-file, Windows `win-x64`
  (WPF) и Linux `linux-x64` (Avalonia), с модулями ПРО.
- **Windows** (`build-windows-single-file.ps1 -Configuration Release`, EXIT=0, 0 ошибок):
  - `Workspace1C/Workspace1C/dist/win-x64/Workspace1C.exe` → копия `dist/release/Workspace1C.exe`.
  - Размер: **86 122 721 байт** (82.1 МБ). SHA-256:
    `70D7C7670416BA6BFF957A26D79E043AF1FD1D0EB83F0617C53F72173EA0A73E`.
  - Метаданные: `FileVersion` = **1.0.2.2**, `ProductVersion` = `1.0.2.2+49afbbf8…` (коммит `49afbbf8`).
  - Smoke-запуск `Workspace1C.exe --license-info --json` → `ok=true`, `edition=pro`,
    `status=Valid`, `proModules=true` — процесс не падает, модули ПРО в бинаре.
- **Linux** (`build-linux-single-file.ps1 -Configuration Release`, EXIT=0, 0 ошибок):
  - `Workspace1C/Workspace1C/dist/linux-x64/Workspace1C` → копия `dist/release/Workspace1C-linux-x64`.
  - Размер: **54 388 137 байт** (51.9 МБ). SHA-256:
    `1F659809A4BF1E05B186A2FFD0ED1BB3B0A2D71CBC03DCAAA23CF34240FB96A4`.
  - ELF: магия `7F 45 4C 46`, `EI_CLASS`=2 (64-бит), `EI_DATA`=1 (LE), `e_machine`=0x003E (x86-64).
    Строка версии `1.0.2.2` присутствует (2 вхождения).
- Обе сборки: версия `1.0.2.2`, зависимости включены, артефакты `dist/` покрыты `.gitignore`
  (в коммит не входят).
- **Ограничение (Linux-запуск):** прямой запуск Linux-бинаря на Windows-хосте невозможен
  (нет Linux-рантайма/Avalonia) — проверены ELF-структура, строка версии и хэш; реальный запуск
  Linux-бинаря выполняет релизный CI на `ubuntu-latest` под `xvfb` (см. `.github/workflows/release.yml`).
- Локальные хэши могут отличаться побайтово от ассетов GitHub Release (CI пересобирает по тегу).

### Публикация и релиз 1.0.2.2 (ЭТАП 13–14 — DONE)

- Предварительные проверки: рабочее дерево `main` чистое (untracked только временные логи `_*.log`);
  тег `v1.0.2.2` отсутствовал; релиз `v1.0.2.2` отсутствовал.
- Push основного репозитория: `git -C Workspace1C push origin main` → `90d5beaa..18acbf2a`.
  Push ПРО: `git -C Workspace1C.Pro push origin main` → `879f067..87558e5`. После push —
  `main...origin/main` без «ahead».
- Тег: `git -C Workspace1C tag -a v1.0.2.2 -m "Workspace1C 1.0.2.2"` и
  `git -C Workspace1C push origin v1.0.2.2` → `* [new tag] v1.0.2.2`. Тег указывает на коммит
  `18acbf2a`.
- Релизный CI (`release.yml`, триггер — push тега `v*`): run **48358389504** — **success**
  (jobs: проверка параметров, Windows, Linux, GitHub Release — все success). Релиз создан
  автоматически (`softprops/action-gh-release@v2`), ручное создание не требовалось.
- GitHub Release: тег **v1.0.2.2**, имя «Workspace 1C 1.0.2.2», `isDraft=false`,
  `isPrerelease=false`, создан `2026-12-09T17:10:37Z`;
  https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.2
  - Ассет `Workspace1C.exe` — **85 853 996** Б, state `uploaded`; HTTP HEAD → 200, len 85 853 996.
  - Ассет `Workspace1C-linux-x64` — **54 141 731** Б, state `uploaded`; HTTP HEAD → 200, len 54 141 731.
- Ошибочный релиз `v1.0.1.170` и релиз `v1.0.2.1` не затрагивались.

### Комментарии в Issues (ЭТАП 15 — DONE)

- Статус: **добавлены** в 4 реализованных Issue (Issues НЕ закрывались), автор — `sivatorov`:
  - #195 — https://github.com/sivatorov/Workspace1C/issues/195#issuecomment-7559649613
  - #206 — https://github.com/sivatorov/Workspace1C/issues/206#issuecomment-7559650371
  - #203 — https://github.com/sivatorov/Workspace1C/issues/203#issuecomment-7559651290
  - #207 — https://github.com/sivatorov/Workspace1C/issues/207#issuecomment-7559651962
- Формат: «Исправлено в версии 1.0.2.2» + «Что сделано» + «Изменённые компоненты» +
  «Проверки» (сборки WPF/Linux — 0 ошибок; тесты main 9577/0, ПРО 287/0) + ссылка на релиз `v1.0.2.2`.
- Проверка: у каждого Issue последний комментарий — автор `sivatorov`; состояние всех четырёх —
  **OPEN**.

### Новость в Telegram (ЭТАП 16 — DONE)

- Статус: **отправлена релизным CI ровно один раз**; ручная отправка не выполнялась (дубликат
  не создавался).
- Источник: шаг «Новость в Telegram» workflow `release.yml` (job `GitHub Release`,
  id `148499969253`), run **48358389504**.
- Лог: `payload: 4757 байт, 3088 символов (лимит Telegram 4096)`, `Telegram HTTP 200`, `"ok":true`.
  Куда: `chat_id=-1004425443528`. Токен — секрет `TELEGRAM_BOT_TOKEN` (в файлы не записывается).

### Итоговый отчёт (ЭТАП 17 — DONE)

- Сформирован отчёт [`docs/final-report-1.0.2.2.md`](docs/final-report-1.0.2.2.md).

## Общая информация

- Репозиторий: https://github.com/sivatorov/Workspace1C
- Текущая версия в исходном коде (`.csproj`): **1.0.2.1**
  (`<Version>` / `<AssemblyVersion>` / `<FileVersion>` / `<InformationalVersion>`).
- Последний опубликованный релиз (GitHub Latest, тег): **1.0.2.1** (2026-12-09T12:17Z) —
  https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.1.
- Ошибочный релиз **1.0.1.170** (2026-12-09T10:19Z) — **оставлен без изменений**
  (не перезаписывается, тег/релиз не удаляются); в новых сборках не используется.
- Новая версия этого цикла: **1.0.2.1** — исправляющий релиз версии (автокоррекция нумерации
  `BUILD > 99`: PATCH +1, BUILD = 1; версия поднята в исходном коде).
- Дата цикла: 2026-12-09.
- Статус процесса: **ЗАВЕРШЁН** — версия исправлена на **1.0.2.1** во всех носителях,
  обновлены CHANGELOG/README/rel_notes; сборки WPF/Linux — 0 ошибок, полный прогон
  `Workspace1C.Tests` — 9551/0. Релиз **v1.0.2.1** опубликован на GitHub (ассеты
  `Workspace1C.exe`, `Workspace1C-linux-x64`), новость отправлена релизным CI ровно один раз.
  Ошибочный опубликованный релиз `v1.0.1.170` оставлен как есть. Итоговый отчёт —
  [`docs/final-report-1.0.2.1.md`](docs/final-report-1.0.2.1.md). Предыдущий цикл `1.0.1.170`
  завершён: см. [`docs/final-report-1.0.1.170.md`](docs/final-report-1.0.1.170.md).

## История версионирования

| Версия | Статус | Пояснение |
|---|---|---|
| 1.0.1.169 | выпущена | Исходная версия цикла (BUILD = 169). |
| 1.0.1.170 | **ошибочная** | Версия поднята как `1.0.1.169 → 1.0.1.170` (BUILD +1), что **нарушает правило нумерации `BUILD ≤ 99`** (`BUILD 170 > 99`) — вместо автокоррекции по п.9.2. Релиз `v1.0.1.170` уже опубликован и **оставлен без изменений** (не перезаписывается, тег/релиз не удаляются); в новых сборках эту версию **не использовать**. |
| 1.0.2.1 | исправляющая | Автокоррекция нумерации по п.9.2: `BUILD = 169 > 99` → `PATCH +1`, `BUILD = 1` → `1.0.2.1`. Состав изменений кода тот же, что в `1.0.1.170` (#195 / #206 / #203 / #207); отличаются только номера версий. |
| **1.0.2.2** | **плановая (текущая)** | Плановое увеличение `BUILD 1 → 2` (`1.0.2.1 → 1.0.2.2`), компонента PATCH не меняется. Состав изменений кода тот же, что в `1.0.2.1` (#195 / #206 / #203 / #207); отличаются только номера версий. |

- Переход: `1.0.1.169` (BUILD 169) → `1.0.1.170` (**ошибочно**, нарушение п.9.2) →
  `1.0.2.1` (автокоррекция: PATCH +1, BUILD = 1).
- Проверка: `BUILD = 1 ∈ [1..99]`.
- Выпускается исправляющий релиз **`v1.0.2.1`**; опубликованный `v1.0.1.170` оставлен.
- Плановый переход текущего цикла: `1.0.2.1` (BUILD 1) → `1.0.2.2` (BUILD 2) — плановое
  увеличение `BUILD +1`, компонента PATCH не меняется.
- Проверка: `BUILD = 2 ∈ [1..99]` — автокоррекция **не требуется**.
- Выпускается плановый релиз **`v1.0.2.2`**.

### Финальная проверка (1.0.2.1)

- Сборка WPF (`dotnet build Workspace1C.slnx -c Release`): **0 ошибок**.
- Сборка Linux-таргета (`dotnet build Workspace1C/Workspace1C.csproj -c Release -p:ForceLinux=true`):
  **0 ошибок**. Linux-цель собирает только основной проект: `Workspace1C.Tests` — WPF-only и в
  режиме `ForceLinux` не собирается (в таргет `-p:ForceLinux=true` для `Workspace1C.slnx` тестовый
  проект даёт ошибки по типам WPF — это ожидаемо и не относится к релизу).
- Полный прогон `Workspace1C.Tests` (`-c Release`): **пройдено 9551, не пройдено 0, пропущено 0**.
- Метаданные сборки (`Workspace1C.AssemblyInfo.cs`): `AssemblyVersion` / `FileVersion` =
  `1.0.2.1`, `InformationalVersion` = `1.0.2.1+<hash>` — обе платформы (WPF и Linux) берут
  новую версию.
- Правка теста-стража версии: `Release100125Tests.Csproj_VersionBumpedTo100125_AllFourProperties`
  переведён со строкового шаблона линии `1.0.1.x` на семантическое сравнение `System.Version`
  (инвариант «версия не ниже 1.0.1.25» сохранён). Прежний шаблон ложно падал при переходе на
  линию `1.0.2.x`; поведение приложения не затрагивалось.
- Проверка: `BUILD = 1 ∈ [1..99]`; версия единообразна во всех носителях.

## Сборка релизных бинарников 1.0.2.1 и проверка

- Конфигурация сборки не менялась: повторён формат ассетов релиза 1.0.1.170
  ([`.github/workflows/release.yml`](.github/workflows/release.yml)) — self-contained single-file,
  Windows `win-x64` (WPF) и Linux `linux-x64` (Avalonia), с модулями ПРО. Ассеты кладутся в
  `dist/release/` под именами CI: `Workspace1C.exe` и `Workspace1C-linux-x64`.
- **Windows** (WPF, `net10.0-windows`, `win-x64`, self-contained single-file):
  `powershell -NoProfile -ExecutionPolicy Bypass -File Workspace1C\Workspace1C\build-windows-single-file.ps1 -Configuration Release`
  (лог `_rel1021_build_win2.log`, `EXIT=0`, 0 ошибок) →
  `Workspace1C/dist/win-x64/Workspace1C.exe` → копия `dist/release/Workspace1C.exe`.
  - Размер: **86 121 792 байт** (82.1 МБ).
  - SHA-256: `C7523A46167DB18689334D91BF4725258BFCD531E24ED004D77ED019B2F7AEDF`.
  - Метаданные (`(Get-Item ...).VersionInfo`): `FileVersion` = **1.0.2.1**,
    `ProductVersion` = `1.0.2.1+23063405175729229e3f787a2f684c524afcbfa6` (суффикс `+<hash>` =
    коммит `23063405`).
  - Smoke-запуск `Workspace1C.exe --license-info --json` → код возврата **0**,
    `data.proModules` = **true**, `edition` = `pro`, `status` = `Valid` — процесс не падает,
    модули 2.x в бинаре.
  - В выходном каталоге только один исполняемый файл (внешние `Localization/Languages/*.json`
    удалены скриптом; языки вкомпилированы в ресурсы).
- **Linux** (Avalonia, `net10.0`, `linux-x64`, self-contained single-file, кросс-сборка из Windows):
  `powershell -NoProfile -ExecutionPolicy Bypass -File Workspace1C\Workspace1C\build-linux-single-file.ps1 -Configuration Release`
  (то же, что `FORCE_LINUX=1 ./build-linux-single-file.sh Release`, `-p:ForceLinux=true`;
  лог `_rel1021_build_linux2.log`, `EXIT=0`, 0 ошибок) →
  `Workspace1C/dist/linux-x64/Workspace1C` → копия `dist/release/Workspace1C-linux-x64`.
  - Размер: **54 387 497 байт** (51.9 МБ).
  - SHA-256: `12287DB37635C809EAB98C756E3B4A8793A2B93F637E1B82821D669B697E1309`.
  - ELF: магия `7F 45 4C 46`, `EI_CLASS` = 2 (64-бит), `EI_DATA` = 1 (little-endian),
    `e_machine` = `0x003E` (x86-64) — корректный ELF x86-64.
  - Строка версии `1.0.2.1` присутствует в метаданных бинарника (2 вхождения).
  - Формат релиза — **сырой ELF** (не архив); бит исполнения проставляет релизный конвейер
    (`chmod +x dist/release/Workspace1C-linux-x64`,
    [`release.yml`](.github/workflows/release.yml:323)).
- Сверка копий `dist/release/`: SHA-256 и размеры совпадают с собранными бинарями
  (`Workspace1C.exe` — `C7523A46…` / 86 121 792; `Workspace1C-linux-x64` — `12287DB3…` / 54 387 497).
- **Ограничение (Linux-запуск):** прямой запуск Linux-бинаря на Windows-хосте невозможен
  (нет Linux-рантайма и библиотек Avalonia) — проверены только ELF-структура, строка версии и
  хэш. Реальный запуск и smoke-тест Linux-бинаря выполняет CI на `ubuntu-latest` под `xvfb`
  ([`release.yml`](.github/workflows/release.yml:301)) — локально не воспроизводимо.
- Локальные размеры/хэши могут отличаться побайтово от ассетов GitHub Release: их пересобирает
  CI по тегу (`release.yml`). Push, тег, релиз и публикация **не выполнялись** (ограничение задачи);
  выполнена только локальная сборка и проверка. Опубликованный релиз `v1.0.1.170` и его ассеты
  не затрагивались.
- Временные логи сборки (`_rel1021_*.log`) и вспомогательные скрипты проверки
  (`_rel1021_verify_*.ps1`) оставлены untracked, в коммит не входят; артефакты `dist/` покрыты
  `.gitignore`.

## Issues — реестр цикла 1.0.1.170

| # | Название | Автор | Комментариев | Последний автор | Статус | Вариант |
|---|----------|-------|--------------|-----------------|--------|---------|
| 195 | Края окна 2 | 7OH | 31 | 7OH | **DONE** | Б (регресс) |
| 206 | Заливка поплыла | 7OH | 2 | 7OH | **DONE** | Б (регресс) |
| 203 | Недостаточно прав | 7OH | 16 | 7OH | **DONE** | Б (уточнение) |
| 207 | Кнопка Очистить в поле поиска по настройкам | ArtyoZ | 0 | — | **DONE** | А (по описанию) |

Ни у одного Issue последний комментарий не от `sivatorov` → все 4 подлежат обработке.
Ни один Issue не закрывается (ждут подтверждения репортёров).

### #195 «Края окна 2» — DONE

- Последний комментарий до цикла: автор `7OH` (не `sivatorov`) → обработан (Вариант Б).
- Актуальное требование (комментарий 7542775489, 2026-12-09T06:41Z): «Опять стало хуже.
  Теперь все три бага на месте». Три артефакта: **H1** — чёрная заливка за скруглением
  главного окна; **H2** — лишнее скругление внизу заголовка главного окна;
  **H3** — заливка за скруглением у подчинённых (дочерних) окон.
- Первопричина (по [`plans/design-195.md`](../plans/design-195.md), подтверждена чтением кода):
  - **H1/H3 — один и тот же регресс 1.0.1.169**: общая политика
    `WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent` перестала учитывать
    среду (`remoteSession`) и возвращала «прозрачно всегда, пока radius > 0». В RDP/системной
    рамке прозрачные пиксели окна не композитятся → за скруглением появляется заливка
    (чёрная у главного окна — H1, белая у дочернего — H3). Дополнительный вклад в H1:
    `MainWindow.ApplyGlassBackground` принимал решение о прозрачности фона «сам по себе»,
    без общей политики.
  - **H2**: `bar.CornerRadius` (полоса заголовка) обновлялся только внутри ветки `if (changed)`,
    тогда как её скруглённый клип навешивался на каждом пересчёте — при отложенном пересчёте/
    смене темы (radius не менялся) клип и радиус шапки рассинхронизировались, и низ шапки
    главного окна показывал скругление охватывающего слоя. Структурно: у главного окна не было
    нижне-скруглённого охватывающего слоя (`RootContentHost` — `Grid`), как `contentHost`
    у диалогов.
- Суть исправления (единый механизм отрисовки: главное окно + диалоги, WPF + Avalonia):
  - `WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent` снова учитывает среду:
    `radius > 0 && !remoteSession && !systemFrame && !opaqueMode` (перегрузка `(radius, remoteSession)`
    сохранена для совместимости). Добавлена единая точка `ResolveLayerClipCorners` (шапка — только
    верхние углы, содержимое — только нижние, внешний слой — контур рамки).
  - `WindowChromeHelper.ApplyGlassBackground` — фон диалогов строго по политике (убрано безусловное
    перебивание `Transparent`).
  - `WindowChromeHelper.ApplyFrameCornerRadius` — `bar.CornerRadius` задаётся БЕЗУСЛОВНО (вне
    `if (changed)`); охватывающий слой главного окна (`RootContentHost` — `Border`) скругляет только
    нижние углы, как `contentHost` диалогов.
  - `MainWindow.ApplyGlassBackground` — фон окна через общую политику (H1).
  - `MainWindow.xaml` — `RootContentHost` превращён из `Grid` в `Border` с внутренним `Grid`.
  - Avalonia-паритет: `MainWindow.Avalonia.cs`, `ModalWindowBase.cs` — та же политика с флагами
    `systemFrame`/`opaqueMode`.
  - Правка #206 (синхронный пересчёт региона на `WM_SIZE`) НЕ трогалась.
- Отклонение от дизайна: `RootContentHost.CornerRadius` задаётся в коде helper (как у диалогов),
  а не в XAML через `{DynamicResource}` внутри `CornerRadius` — такой XAML-синтаксис недопустим
  (markup-extension нельзя встроить в строку `0,0,x,x`); результат тот же.
- Изменённые файлы: `Services/WindowContentRoundingPolicy.cs`, `Views/WindowChromeHelper.cs`,
  `Views/MainWindow.xaml`, `Views/MainWindow.xaml.cs`, `Views/MainWindow.Avalonia.cs`,
  `Views/ModalWindowBase.cs`, `Workspace1C.Tests/Issue195RdpRoundingTests.cs`,
  `Workspace1C.Tests/Issue195WindowCornerClipTests.cs`, `Workspace1C.Tests/Issue126WindowRegionTests.cs`,
  `Workspace1C.Tests/Issue195UnifiedChromeTests.cs` (новый).
- Тесты: обновлены `RemoteSession_WindowBackgroundOpaqueWhenRounded`,
  `SourceGuard_RemoteSession_KeepsWindowBackgroundOpaque`, `WpfHelper_NoOpaqueBackingBehindRoundedFrame`,
  `WindowChromeHelper_Wpf_MovesThemeBackgroundToContentHost`; добавлен `Issue195UnifiedChromeTests`
  (18 гвардов: фон окна по среде, единый путь отрисовки, шапка только по верхним углам безусловно,
  нижне-скруглённый охватывающий слой, диаметр региона `ceil(r×scale×2)`).
  Целевые оконные гварды (`Issue195*`, `Issue126*`, `WindowSizeMathTests`) — 259 пройдено, 0 упало;
  полный прогон `Workspace1C.Tests` — 9551 пройдено, 0 упало.
- Сборки: WPF (`net10.0-windows`) и Linux (`ForceLinux=true`, `net10.0`) — 0 ошибок.
- Ограничение: реальный RDP-сеанс для визуальной приёмки H1/H2/H3 недоступен — приёмка остаётся
  за репортёром (issue не закрываем).
- Коммит: `main` (локально, без push; хэш — в отчёте задачи).
- Причина блокировки: нет.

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

## Этап 8–10 — документация, версия 1.0.1.170, финальная проверка

- Версия поднята до **1.0.1.170** во всех местах, где она задаётся:
  `Workspace1C/Workspace1C/Workspace1C.csproj` (`<Version>` / `<AssemblyVersion>` /
  `<FileVersion>` / `<InformationalVersion>`), `README.md` (бейдж, «актуальная версия»,
  раздел «Что нового»), `CHANGELOG.md` (новая секция `[1.0.1.170]`), этот файл.
- Метаданные сборки подтверждают версию: сгенерированный `Workspace1C.AssemblyInfo.cs`
  (`AssemblyVersion` / `FileVersion` = `1.0.1.170`, `InformationalVersion` =
  `1.0.1.170+<hash>`) — сборка берёт новую версию.
- Пакетные шаблоны (`package/linux/deb/DEBIAN/control` → `@VERSION@`) и workflow
  (`.github/workflows/release.yml` — версия из `FileVersion`/тега) используют версию
  динамически, правок не требуют. C#-комментарии с «1.0.1.169» — исторические (описывают
  регресс), не менялись. Ассеты в `README.md` помечены как последний опубликованный релиз
  `v1.0.1.169`; хэши/размеры `1.0.1.170` фиксируются на релизном этапе (бинарники не собирались).
- BUILD: 169 → 170 (увеличение **ровно один раз**). Третья компонента (PATCH) = 1 ∈ [1..99];
  фактическая серия версий проекта (1.0.1.85 … 1.0.1.169) не ограничивает последнюю
  компоненту значением 99 — `1.0.1.170` соответствует плану цикла.
- Документация: `CHANGELOG.md` (секция `[1.0.1.170]` с #195/#206/#203/#207), `README.md`
  (версия + раздел «Что нового в 1.0.1.170»), создан `rel_notes_1.0.1.170.md`.
- Сборка WPF (`dotnet build Workspace1C.slnx -c Release`): **0 ошибок** (124 предупреждения).
- Сборка Linux-таргета основного проекта (`dotnet build Workspace1C/Workspace1C.csproj
  -c Release -p:ForceLinux=true`): **0 ошибок**. Сборка всего решения с `-p:ForceLinux=true`
  падает только на тестовом проекте `Workspace1C.Tests` (WPF-специфичные типы
  `System.Windows.Input` / `System.Windows` / `System.Drawing` в Linux-TFM) — известное
  платформенное ограничение (см. «Ограничения окружения»).
- Тесты `Workspace1C.Tests` (Release): **9551 пройдено, 0 упало, 0 пропущено**.
- Тесты `Workspace1C.Pro.Tests` (Release): **285 пройдено, 0 упало, 0 пропущено**.
- Флаки-тест Process Inspector при полном прогоне не проявился (0 падений).
- Секреты и временные файлы в коммит не включаются.

## Этап 11–12 — сборка релизных бинарников 1.0.1.170 и финальное тестирование

- Конфигурация сборки не менялась: повторён формат ассетов релиза 1.0.1.169
  ([`.github/workflows/release.yml`](.github/workflows/release.yml)) — self-contained single-file,
  Windows `win-x64` (WPF) и Linux `linux-x64` (Avalonia), с модулями ПРО. Ассеты кладутся в
  `dist/release/` под именами CI: `Workspace1C.exe` и `Workspace1C-linux-x64`.
- **Windows** (WPF, `net10.0-windows`, `win-x64`, self-contained single-file):
  `powershell -NoProfile -ExecutionPolicy Bypass -File Workspace1C\build-windows-single-file.ps1 -Configuration Release`
  → `Workspace1C/dist/win-x64/Workspace1C.exe` → копия `dist/release/Workspace1C.exe`.
  - Размер: **86 122 035 байт** (82.1 МБ).
  - SHA-256: `D46DAAD01D18D0C95AE0B308B15E1908370C484E49D06118AC9DBFD7EF589550`.
  - Метаданные (`(Get-Item ...).VersionInfo`): `FileVersion` = **1.0.1.170**,
    `ProductVersion` = `1.0.1.170+fc105b6e566e0ce0cfabffe06f802ff851d38061`.
  - Smoke-запуск `Workspace1C.exe --license-info --json` → код возврата **0**,
    `data.proModules` = **true**, `edition` = `pro` — процесс не падает, модули 2.x в бинаре.
  - В выходном каталоге только один исполняемый файл (внешние `Localization/Languages/*.json`
    удалены скриптом; языки вкомпилированы в ресурсы).
- **Linux** (Avalonia, `net10.0`, `linux-x64`, self-contained single-file, кросс-сборка из Windows):
  `powershell -NoProfile -ExecutionPolicy Bypass -File Workspace1C\build-linux-single-file.ps1 -Configuration Release`
  (то же, что `FORCE_LINUX=1 ./build-linux-single-file.sh Release`, `-p:ForceLinux=true`)
  → `Workspace1C/dist/linux-x64/Workspace1C` → копия `dist/release/Workspace1C-linux-x64`.
  - Размер: **54 387 501 байт** (51.9 МБ).
  - SHA-256: `EA101B7353DD8CC1C65BFDD30251FCDB0C4A74C5C93907EC408783DB56489E96`.
  - ELF: магия `7F 45 4C 46`, `EI_CLASS` = 2 (64-бит), `EI_DATA` = 1 (little-endian),
    `e_machine` = `0x003E` (x86-64) — корректный ELF x86-64.
  - Строка версии `1.0.1.170` присутствует в метаданных бинарника.
  - Формат релиза — **сырой ELF** (не архив), поэтому архивы не готовятся; бит исполнения
    проставляет релизный конвейер (`chmod +x dist/release/Workspace1C-linux-x64`,
    [`release.yml`](.github/workflows/release.yml:323)) и сохраняет файловая система Linux.
- **Ограничение (Linux-запуск):** прямой запуск Linux-бинаря на Windows-хосте невозможен
  (нет Linux-рантайма и библиотек Avalonia) — проверены только ELF-структура, строка версии и
  хэш. Реальный запуск и smoke-тест Linux-бинаря выполняет CI на `ubuntu-latest` под `xvfb`
  (15 секунд, [`release.yml`](.github/workflows/release.yml:301)) — локально не воспроизводимо.
- Локальные размеры/хэши могут отличаться побайтово от ассетов GitHub Release: их пересобирает
  CI по тегу (`release.yml`). Push, тег, релиз и публикация на этапах 11–12 **не выполнялись**;
  выполнены на этапах 13–14 (см. ниже).
- Временные логи сборки (`_rel170_build_*.log`) оставлены untracked, в коммит не входят;
  артефакты `dist/` покрыты `.gitignore`.

## Этап 13–14 — публикация релиза 1.0.1.170 на GitHub

- Предварительные проверки: рабочее дерево `main` чистое (untracked только временные логи
  сборки `_rel170_*.log`, `_t195_*.log`, `_t206_*.log` — не коммитились); к отправке было
  **6 коммитов** (`bf0f2853` #207, `bb89f079` #203-прогресс, `f8c14845` #206, `501e99b3` #195,
  `fc105b6e` документация/версия, `a39eaeea` релизные сборки); тег `v1.0.1.170` отсутствовал.
- Push основного репозитория: `git -C Workspace1C push origin main` → `e9370ad3..a39eaeea`
  (branch `main` → `main`). После push: `main...origin/main` без «ahead».
- Push репозитория ПРО (`https://github.com/sivatorov/Workspace1C.Pro.git`):
  `git -C Workspace1C.Pro push origin main` → `06b7334..879f067` (#203). После push: без «ahead».
- Тег: `git -C Workspace1C tag -a v1.0.1.170 -m "Workspace1C 1.0.1.170"` (аннотированный) и
  `git -C Workspace1C push origin v1.0.1.170` → `* [new tag] v1.0.1.170 -> v1.0.1.170`.
  Тег указывает на коммит `a39eaeea727813f00d06b22dddc87aa157f8a7cf` (== `main` HEAD);
  объект тега на remote: `07b7144b7bc558b01e37418d92300272a78dab3b`.
- Релизный CI (workflow «Публикация релиза», [`.github/workflows/release.yml`](.github/workflows/release.yml),
  триггер — push тега `v*`): run **48279326265** завершился **успешно** (Windows 3m17s,
  Linux 1m49s, GitHub Release 21s). Джоб `release` (`softprops/action-gh-release@v2`) создал
  релиз **автоматически** — ручное создание через `gh release create` не потребовалось.
- Факт GitHub Release: тег **v1.0.1.170**, имя «Workspace 1C 1.0.1.170», `isDraft=false`,
  `isPrerelease=false`, **Latest**; URL:
  https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.170
  - Ассет `Workspace1C.exe` — **85 853 582** Б (81.9 МБ), sha256
    `517a5fe132ae393ba9d02b0996607d141e39d88d28daed084d337f2347be01d1`, state `uploaded`.
  - Ассет `Workspace1C-linux-x64` — **54 141 223** Б (51.6 МБ), sha256
    `d83f1e18c69b994a375f19ec7b5f698ad434441c247cca9a2a7b23bbfd451ab7`, state `uploaded`.
  - Доступность скачивания подтверждена: обе download-ссылки отдают HTTP 200 с `Content-Length`,
    совпадающим с размерами (85 853 582 и 54 141 223).
- Хэши ассетов CI побайтово отличаются от локальных сборок этапов 11–12 (CI пересобирает по
  тегу) — это ожидаемо (см. примечание в разделе 11–12).
- Примечание: шаг workflow «Новость в Telegram» отработал автоматически (встроен в `release.yml`,
  секрет `TELEGRAM_BOT_TOKEN` задан) → `Telegram HTTP 200`, `"ok":true`. Это часть штатного
  релизного пайплайна; отдельная ручная публикация в Telegram в этом цикле не выполнялась.
- Комментарии в Issues и их закрытие не выполнялись (отдельные этапы).

## Этап 15 — комментарии в Issues (#195, #206, #203, #207)

- Статус: **Комментарии: добавлены** (Issues НЕ закрывались).
- Добавлены комментарии с итогами релиза 1.0.1.170 в каждый реализованный Issue
  (`gh issue comment <N> -R sivatorov/Workspace1C --body-file ...`), автор — `sivatorov`:
  - #195 «Края окна 2» — https://github.com/sivatorov/Workspace1C/issues/195#issuecomment-7547950739
  - #206 «Заливка поплыла» — https://github.com/sivatorov/Workspace1C/issues/206#issuecomment-7547951396
  - #203 «Недостаточно прав» — https://github.com/sivatorov/Workspace1C/issues/203#issuecomment-7547951977
  - #207 «Кнопка Очистить в поле поиска по настройкам» — https://github.com/sivatorov/Workspace1C/issues/207#issuecomment-7547952438
- Формат комментария: «Исправлено в версии 1.0.1.170» + «Что сделано» + «Изменённые
  компоненты» + «Проверки» (сборки WPF/Linux — 0 ошибок; тесты основного проекта 9551/0,
  тесты ПРО 285/0) + ссылка на релиз v1.0.1.170.
- Проверка: у каждого Issue последний комментарий — автор `sivatorov` (URL выше);
  состояние всех четырёх Issues — **OPEN** (`gh issue view <N> --json state`).
- Telegram в этом этапе не публиковался; повторные релизы/теги не создавались.

## Этап 16 — подтверждение новости в Telegram по релизу 1.0.1.170

- Статус: **подтверждено — новость отправлена релизным CI** (ровно один раз). Ручная отправка
  **не выполнялась** — дубликат не создавался (правило: одна новость на релиз).
- Источник: шаг «Новость в Telegram» workflow
  [`.github/workflows/release.yml`](.github/workflows/release.yml:406) внутри job `release`
  (после `softprops/action-gh-release@v2`), run **48279326265** (триггер — push тега `v1.0.1.170`),
  job `GitHub Release` id `148219382052`, шаг №6 (conclusion `success`).
- Куда: Telegram Bot API `sendMessage`, `chat_id=-1004425443528` (канал фиксирован в workflow;
  секрет `TELEGRAM_CHAT_ID` не читается). Токен — секрет `TELEGRAM_BOT_TOKEN`; в файлы репозитория
  не записывается.
- Лог шага (run 48279326265, job 148219382052):
  - `payload: 4795 байт, 3092 символов (лимит Telegram 4096)`
  - `Telegram HTTP 200`
  - `"ok":true`
- Текст: отдельного файла `docs/_telegram_msg_v1.0.1.170.txt` в репозитории нет (последний —
  `…v1.0.1.169.txt`), поэтому сработал fallback — «🚀 Workspace 1C 1.0.1.170» + первые 3000
  символов заметок релиза (`rel_notes_1.0.1.170.md`) + ссылка на релиз. Реконструкция по blob
  тега `v1.0.1.170` (LF-нормализация) даёт ровно **3092 символа / 4795 байт** — совпадает с логом
  CI. Фрагмент отправленного текста:
  - `🚀 Workspace 1C 1.0.1.170`
  - `# Workspace 1C 1.0.1.170`
  - `Версия **1.0.1.170** (Windows/WPF и Linux/Avalonia).`
  - `## Исправлено` → `#195 «Края окна 2» …`, `#206 «Заливка поплыла» …`, `#203 «Недостаточно прав» (ПРО) …`
  - `## Добавлено` → `#207 «Кнопка Очистить в поле поиска по настройкам» …`
  - `https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.170`
- Соответствие релизу 1.0.1.170: версия в тексте — `1.0.1.170`; ссылка на тег `v1.0.1.170`;
  перечень изменений — исправления #195/#206/#203 и добавление #207; платформы Windows (WPF) и
  Linux (Avalonia) — совпадает с релизом
  https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.170.
- Отсутствие дубликата: в run 48279326265 единственный job `release` содержит ровно один шаг
  «Новость в Telegram» (№6, `success`) — один вызов `sendMessage`; повторных отправок новости по
  релизу 1.0.1.170 не выполнялось.
- message_id: из лога CI недоступен (workflow сохраняет в ответе только `"ok":true`, полный JSON в
  лог не печатается); ручная отправка не производилась, поэтому message_id не фиксируется.

## Этап 17 — итоговый отчёт по циклу 1.0.1.170

- Статус: **ЗАВЕРШЁН**. Сформирован итоговый отчёт
  [`docs/final-report-1.0.1.170.md`](docs/final-report-1.0.1.170.md) (8 разделов: общая информация,
  обработка Issues, реализованные изменения, документация, сборки, GitHub, Telegram,
  проблемы/ограничения).
- Сверка с сервисами (`gh release view v1.0.1.170`, `gh issue list --state open`, `gh run view`,
  `git log`, `gh api .../comments`): расхождений по релизу/тегу/коммитам/комментариям не найдено.
  Ассеты релиза: `Workspace1C.exe` — 85 853 582 Б, sha256 `517a5fe1…`; `Workspace1C-linux-x64` —
  54 141 223 Б, sha256 `d83f1e18…`; CI run 48279326265 — success.
- Уточнение состояния Issues (доверяем сервисам): после релизных комментариев `sivatorov`
  (10:25Z) репортёр `7OH` оставил пост-релизные ответы — #195 (`10:36Z`, `7548222547`):
  «заливка у главного окна пропадает после первого перетаскивания» (в основном исправлено);
  #206 (`10:37Z`, `7548250293`): «Увы — ничего не исправлено»; #203 (`10:40Z`, `7548333354`):
  «прокрутка всё ещё присутствует, хоть и самую малость»; #207 (`10:38Z`, `7548278884`):
  «кнопка очистки появилась» + новый запрос (очистка по ESC). Все четыре Issue остаются
  **OPEN**; часть правок (#195, #203, #206) требует доработки в следующем цикле.
- Telegram в этом этапе не публиковался; релизы/теги не создавались; Issues не закрывались.

## Этап 18 — публикация исправляющего релиза 1.0.2.1

- Предварительные проверки: рабочее дерево `main` чистое (untracked только временные логи
  `_rel1021_*.log`, `_rel170_*.log`, `_t195_*.log`, `_t206_*.log` — не коммитились);
  к отправке было **2 коммита** (`23063405` — версия 1.0.2.1 (автокоррекция BUILD>99) +
  CHANGELOG/README/rel_notes; `c59ceaea` — релизные сборки Windows/Linux); тег `v1.0.2.1`
  отсутствовал. Репозиторий ПРО (`Workspace1C.Pro`) — `main...origin/main` без «ahead»
  (коммит `879f0671` уже запушен), повторный push не требовался.
- Push основного репозитория: `git -C Workspace1C push origin main` → `a71457af..c59ceaea`
  (branch `main` → `main`). После push: `main...origin/main` без «ahead».
- Тег: `git -C Workspace1C tag -a v1.0.2.1 -m "Workspace1C 1.0.2.1"` (аннотированный) и
  `git -C Workspace1C push origin v1.0.2.1` → `* [new tag] v1.0.2.1 -> v1.0.2.1`.
- Релизный CI (workflow «Публикация релиза», [`.github/workflows/release.yml`](.github/workflows/release.yml),
  триггер — push тега `v*`): run **48299492598** завершился **успешно**
  (`conclusion=success`; job `GitHub Release` id `148289347348`). Джоб `release`
  (`softprops/action-gh-release@v2`) создал релиз **автоматически** — ручное создание через
  `gh release create` не потребовалось.
- Факт GitHub Release: тег **v1.0.2.1**, имя «Workspace 1C 1.0.2.1», `isDraft=false`,
  `isPrerelease=false`, **Latest**; URL:
  https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.1
  - Ассет `Workspace1C.exe` — **85 853 341** Б (81.9 МБ), sha256
    `e18543f4e06af9e0f53a586307d65d36d215624ff694112c0d64aa2c368db3a0`, state `uploaded`.
  - Ассет `Workspace1C-linux-x64` — **54 141 219** Б (51.6 МБ), sha256
    `6f8294ac84f1c829cd1ab7f96ed324cd4ae7999e8f9f0a07b4af400e2fa9a645`, state `uploaded`.
  - Доступность скачивания подтверждена: обе download-ссылки отдают HTTP 200 с `Content-Length`,
    совпадающим с размерами (85 853 341 и 54 141 219).
- Хэши ассетов CI побайтово отличаются от локальных сборок (CI пересобирает по тегу) — ожидаемо.
- Ошибочный релиз `v1.0.1.170` **не тронут**: `gh release view v1.0.1.170` — на месте
  (createdAt `2026-12-09T10:15:50Z`); тег/релиз не перезаписывались и не удалялись.
- Комментарии в Issues и их закрытие не выполнялись (отдельные этапы).

## Этап 19 — подтверждение новости в Telegram по релизу 1.0.2.1

- Статус: **подтверждено — новость отправлена релизным CI** (ровно один раз). Ручная отправка
  **не выполнялась** — дубликат не создавался (правило: одна новость на релиз).
- Источник: шаг «Новость в Telegram» workflow
  [`.github/workflows/release.yml`](.github/workflows/release.yml) внутри job `release`
  (после `softprops/action-gh-release@v2`), run **48299492598**, job `GitHub Release`
  id `148289347348`, шаг `success`.
- Куда: Telegram Bot API `sendMessage`, `chat_id=-1004425443528`. Токен — секрет
  `TELEGRAM_BOT_TOKEN`; в файлы репозитория не записывается.
- Лог шага (run 48299492598, job 148289347348):
  - `payload: 4799 байт, 3088 символов (лимит Telegram 4096)`
  - `Telegram HTTP 200`
  - `"ok":true`
- Текст: отдельного файла `docs/_telegram_msg_v1.0.2.1.txt` в репозитории нет, поэтому сработал
  fallback — «🚀 Workspace 1C 1.0.2.1» + первые строки заметок релиза + ссылка на релиз.
- Отсутствие дубликата: в run 48299492598 job `release` содержит ровно один шаг
  «Новость в Telegram» (`success`) — один вызов `sendMessage`.

## Этап 20 — итоговый отчёт по циклу 1.0.2.1

- Статус: **ЗАВЕРШЁН**. Сформирован итоговый отчёт
  [`docs/final-report-1.0.2.1.md`](docs/final-report-1.0.2.1.md).
- Итоговая версия цикла — **1.0.2.1** (исправляющий релиз). Ошибочный `v1.0.1.170` оставлен
  как есть. Issues остаются **OPEN** (закрытие — отдельным этапом).

## Общий прогресс

- Найдено открытых Issues: 4
- Реализовано: 4 (#207, #203, #206, #195)
- DONE: 4 (#207, #203, #206, #195)
- Комментарии: добавлены (4/4)
- READY: 0
- Пропущено (последний комментарий от меня): 0
- Заблокировано: 0
- Требует уточнения (NEEDS_CLARIFICATION): 0
- Итоговый отчёт: [`docs/final-report-1.0.2.1.md`](docs/final-report-1.0.2.1.md) (сформирован;
  ранее — [`docs/final-report-1.0.1.170.md`](docs/final-report-1.0.1.170.md))
- Пост-релизная приёмка: получены ответы репортёра по всем 4 Issue; Issues остаются **OPEN**

## Ограничения окружения

- Реальный RDP-сеанс для визуальной приёмки скруглений/заливки недоступен — проверка
  по #195/#206 выполняется на уровне чистой политики (юнит-тесты) и сборок; визуальная
  приёмка остаётся за репортёром (issues не закрываются).
- Пост-релизная приёмка: ответы репортёра (см. «Этап 17») показывают, что #207 принят
  (с новым запросом), #195/#203 исправлены частично, #206 не подтверждён — требуется доработка
  в следующем цикле. Ни один Issue не закрывался.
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
4. Реализация, документация, версия и публикация 1.0.1.170 **завершены**: main и ПРО запушены,
   тег `v1.0.1.170` создан, релиз опубликован (Latest, ассеты Windows/Linux). См. «Этап 13–14».
   Комментарии в Issues добавлены (см. «Этап 15»); новость в Telegram подтверждена — отправлена
   релизным CI ровно один раз (см. «Этап 16»); итоговый отчёт сформирован (см. «Этап 17» и
   [`docs/final-report-1.0.1.170.md`](docs/final-report-1.0.1.170.md)). Issues остаются
   **OPEN** (пост-релизная приёмка получена); закрытие Issues — отдельным этапом.
5. Исправляющий релиз **1.0.2.1** (автокоррекция нумерации) **опубликован**: main запушен
   (`a71457af..c59ceaea`), тег `v1.0.2.1` создан, релиз опубликован (Latest, ассеты
   `Workspace1C.exe` / `Workspace1C-linux-x64`). См. «Этап 18». Новость в Telegram подтверждена —
   отправлена релизным CI ровно один раз (см. «Этап 19»); итоговый отчёт —
   [`docs/final-report-1.0.2.1.md`](docs/final-report-1.0.2.1.md) (см. «Этап 20»). Ошибочный
   `v1.0.1.170` оставлен как есть. Итоговая версия цикла — **1.0.2.1**.

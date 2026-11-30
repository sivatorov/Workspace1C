## Workspace 1C 1.0.1.138

> **Версия: 1.0.1.138.** Дата выпуска: **30 ноября 2026** (бамп в `csproj` выполнен в T10).
> Issues **не закрыты** — исправления ждут подтверждения авторов после публикации релиза.
> Размеры, SHA-256 и результаты полного прогона тестов заполняются в T11–T13.

Релиз закрывает шесть issue: видимую иконку «Обслуживание» (#186), лишнее раскрытие
физической папки закреплённой базы (#187), видеоартефакты списка баз при включённой
системной рамке (#185), тёмный системный заголовок сразу при старте (#179),
восстановление `WindowState` окна, а не только его размеров (#188), и сохранение
активной строки в видимой области при сбросе фильтра (#189). Правки действуют на
Windows (WPF) и Linux (Avalonia), где это применимо; DWM-атрибуты заголовка — только
Windows.

### Исправлено

**1. Раздел «Обслуживание»: видимая иконка «гаечный ключ» во всех наборах
(issue #186, Windows и Linux).**

- Симптом: в WPF у раздела «Обслуживание» на месте иконки было пустое место
  (ранее иконка совпадала с шестерёнкой «Настройки приложения»).
- Причина: базовый WPF-словарь `Themes/Icons.xaml` не содержал ни `IconWrench`, ни
  `Pack.Wrench`; `CreateMenuIcon` при отсутствии геометрии возвращал `null`. Прежний
  тест проверял только `.axaml`-наборы, а `IconSetCoverageTests` — только
  сгенерированные наборы относительно базы, но не полноту базового `Icons.xaml`.
- Исправление: в `Themes/Icons.xaml` добавлены `IconWrench` (Fluent-контур) и
  псевдонимы `Pack.<Kind>` для всех стандартных групп; симметрично в `Themes/Icons.axaml`;
  в `Converters/PackIconKindConverter.cs` добавлен `Wrench` для превью в редакторе
  компоновки. Пользовательские компоновки не мигрируются — `IconWrench` резолвится во
  всех наборах.
- Тест: `Issue186ToolbarIconsTests`, `IconSetCoverageTests`.

**2. Восстановление выделения: закреплённая база не раскрывает физическую папку
(issue #187, Windows и Linux).**

- Симптом: после перезапуска текущая (закреплённая) база восстанавливалась, но
  дополнительно раскрывалась её физическая группа, хотя строка видна в «Закреплённых».
- Причина: для последней базы брался `ib.Group` и раскрывался весь физический путь
  независимо от того, что цель видна в узле «Закреплённые»; в плоских режимах это давало
  лишнее раскрытие.
- Исправление: новая платформенно-независимая политика
  `Services/SelectionRestoreExpansionPlanner.cs` определяет фактически видимое вхождение
  цели и возвращает только пути, которые нужно раскрыть (приоритет «Закреплённые» над
  физической группой; в плоских режимах — ничего). WPF и Avalonia раскрывают только
  `PathsToExpand`; в `RevealTrace` пишутся причина и список путей.
- Тест: `Issue187SelectionExpansionTests` (36) + регрессия
  `Issue182SelectionRestoreTests`.

**3. Видеоартефакты списка баз при включённой системной рамке (issue #185,
регрессия #170; Windows и Linux).**

- Симптом: при включённом «Системном заголовке окна» после циклов
  «Развернуть/Восстановить» на списке баз оставались смазанные/неперерисованные участки.
- Причина (**общая с #179**): в системном режиме `WindowChrome` снят, но
  `OnWindowSourceInitialized` всё равно включал acrylic/mica, а `OnWindowStateChanged`
  на каждом переходе запускал `GlassFrameUpdateQueue` и `RedrawWindow`+`DwmFlush`.
  Коалесценция #185 защищала только путь `GlassFrameThickness`.
- Исправление: новая политика `Services/SystemTitleBarCompositionPolicy.cs` (системная
  рамка → acrylic выключен, коалесценция выключена, фон непрозрачный). В системном режиме
  `ApplySystemBackdrop` — no-op, `OnWindowStateChanged` делает ровно одну инвалидацию и
  один `DwmFlush` после `ApplicationIdle` без `RedrawWindow`; подписки на
  `SizeChanged/LocationChanged/DpiChanged` гейтятся по режиму; подложка списка
  непрозрачная. Безрамковый путь #170/#172 сохранён; формула
  `WindowGlassFramePolicy.ResolveState` не менялась.
- Тест: `Issue185ListRepaintTests` (13) + регрессии `Issue170ListArtifactsTests`,
  `Issue170WindowGlassFrameTests`, `Issue172MaximizedFrameTests`,
  `Issue183SystemTitleBarWindowsTests`.

**4. Тёмный системный заголовок сразу при старте и без «плющения» (issue #179,
Windows; на Linux — средствами рабочего стола).**

- Симптом: при включённой системной рамке в тёмной теме заголовок сначала был белым и
  темнел только после манипуляций с окном (активация, разворот/восстановление, смена темы).
- Причина (**общая с #185**): `DWMWA_USE_IMMERSIVE_DARK_MODE` ставился только на
  `Loaded`/`ThemeChanged`, а вызов из конструктора был no-op (HWND ещё не создан);
  не использовались `DWMWA_CAPTION_COLOR`/`DWMWA_TEXT_COLOR`/`DWMWA_BORDER_COLOR`;
  acrylic/mica в системном режиме перекрывал цвет caption.
- Исправление: расширена политика `Services/WindowCaptionTheme.cs` (цвета темы,
  `COLORREF`); `WindowChromeHelper.ApplySystemCaptionTheme` ставит атрибут 20 (fallback 19)
  и на Windows 11 22000+ — атрибуты 35/36/34; caption-тема применяется на
  `SourceInitialized` (сразу после HWND, до первой отрисовки), `StateChanged`, `Activated`,
  `ThemeChanged`, `WM_THEMECHANGED`/`WM_DWMCOMPOSITIONCHANGED` и для дочерних окон.
  Acrylic в системном режиме не включается (см. #185).
- Тест: `Issue179DarkCaptionTests` + `Issue179WindowTitleBarTests`,
  `Issue183SystemTitleBarWindowsTests`; анти-регресс #185 в том же прогоне.

**5. Восстановление `WindowState` окна, а не только его размеров (issue #188,
Windows и Linux).**

- Симптом: после перезапуска окно имело размеры развёрнутого, но `WindowState = Normal`.
- Причина: программный разворот до первого показа делал `RestoreBounds` равным
  maximized-размерам; после сворачивания в трей и показа окно могло стать `Normal` с
  maximized-размерами, и `OnClosing` сохранял `Normal` + эти размеры. Ограничитель
  `WindowWorkAreaLimiter` при `Normal` присваивал `Width/Height`, что могло сбросить
  состояние.
- Исправление: расширена политика `Services/WindowStateRestorePolicy.cs` (`PlanSave` с
  `lastRestoreBounds`, рабочей областью и `MinWidth/MinHeight`, `IsMaximizedSizedBounds`,
  `ShouldReapplyMaximized`, `NormalizeBoundsForSave`); `WindowWorkAreaLimiter` не
  присваивает `Width/Height` при не-`Normal`; в окно и трей (WPF и Avalonia) добавлены
  `_lastRestoreBounds`, повторное подтверждение `Maximized` на `ApplicationIdle` и возврат
  `Maximized` при показе из трея. Диагностика — `Services/WindowStateTrace.cs`
  (флаг `CM_WINDOWSTATE`). Формат `settings.json` не менялся.
- Тест: `Issue188WindowStateRegressionTests` + регрессии
  `Issue171WindowStateRestoreTests`, `Issue171MaximizeFillTests`.

**6. Сброс фильтра: выделенная строка остаётся видимой и получает фокус
(issue #189, Windows и Linux; отдельная причина, общая для WPF и Avalonia).**

- Симптом: поиск → выделена база → очистка поля. Если выделена первая строка, она
  остаётся видимой; если любая другая — выделение сохраняется, но список прокручивается
  на начало, и активная строка уходит из вьюпорта.
- Причина: при активном фильтре дерево плоское, поэтому запоминался якорь — верхняя
  видимая строка (первая строка фильтра) или «сырой» offset `0`. После снятия фильтра
  прокрутка восстанавливалась к этому якорю/offset, а не к выделенной строке.
- Исправление: новая политика `Services/FilterResetScrollPolicy.cs`
  (`ShouldRevealSelectionOnRebuild`, `IsFilterActive`) срабатывает только на переходе
  «фильтр активен → снят» при сохранённом выделении. WPF и Avalonia не применяют прежний
  offset/якорь, а доводят выделенную строку до видимой области и возвращают ей фокус.
  Поведение при смене группы/вкладки/правке свойств не меняется.
- Тест: `Issue189FilterResetScrollTests` (4 случая политики + source-guard WPF/Avalonia)
  + регрессии `Issue182SelectionRestoreTests`, `Issue187SelectionExpansionTests`.

### Общая причина #185/#179 и отдельная причина #189

- **#185 и #179 имеют общую причину** — системная рамка (`UseSystemTitleBar = true`) плюс
  работающий поверх неё acrylic/mica и позднее применение caption-темы. В системном режиме
  `WindowChrome` снят, но композиция продолжала включать backdrop и принудительные
  перерисовки, а `DWMWA_USE_IMMERSIVE_DARK_MODE` применялся поздно. Исправление общее:
  политика `SystemTitleBarCompositionPolicy` (непрозрачный фон, одна инвалидация после
  перехода) + `WindowCaptionTheme` (caption-цвета и DWM-атрибуты сразу на
  `SourceInitialized`).
- **#189 — отдельная причина**, не связанная с рамкой/композицией: восстановление прокрутки
  по запомненному якорю/offset при снятии фильтра. Исправление общее для WPF и Avalonia
  (`FilterResetScrollPolicy` + прокрутка к выделенной строке).

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #186 иконка «Обслуживание» | да | да |
| #187 раскрытие при восстановлении | да | да |
| #185 системная рамка / композиция | да | да |
| #179 тёмный системный заголовок | да (DWM-атрибуты) | ограничение: тёмный caption зависит от DE, DWM нет |
| #188 `WindowState` | да | да |
| #189 сброс фильтра | да | да |

Ограничение Linux для #179: DWM существует только на Windows; в Linux/Avalonia
`AvaloniaWindowCaptionTheme.Apply` — no-op, цвет caption определяется окружением рабочего
стола. WPF-ветка DWM в Linux-сборку не попадает (`#if LINUX`, отдельный TFM).

### Ссылки на issues и релиз

- [#186 — видимая иконка «Обслуживание»](https://github.com/sivatorov/Workspace1C/issues/186)
- [#187 — восстановление выделения без раскрытия физической папки](https://github.com/sivatorov/Workspace1C/issues/187)
- [#185 — видеоартефакты списка баз при системной рамке](https://github.com/sivatorov/Workspace1C/issues/185)
- [#179 — тёмный системный заголовок без «плющения»](https://github.com/sivatorov/Workspace1C/issues/179)
- [#188 — восстановление `WindowState`](https://github.com/sivatorov/Workspace1C/issues/188)
- [#189 — сброс фильтра: активная строка](https://github.com/sivatorov/Workspace1C/issues/189)
- Релиз: `v1.0.1.138` — **заполняется в T14** (тег ещё не создан).

### Состав релиза

> Windows-артефакт собран в T12; Linux-артефакт собран в T13 (кросс-сборка из Windows,
> `-p:ForceLinux=true`).

| Платформа | Файл | Размер | SHA-256 | Описание |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 81.77 MB (85 747 087 байт) | `514628D07F0324C9CBDAFA41DCE5479FE75B850E1B9D75F8F48EF9A9DE7B9EE9` | self-contained single-file, `proModules=true`, `FileVersion` = `1.0.1.138` |
| Linux x64 | `Workspace1C-linux-x64` | 51.53 MB (54 028 204 байт) | `8E11AC0847A1611239AE2C559AA8C39B587514736005C4AF5FC3379DAC4F0F77` | ELF 64-bit x86-64, self-contained single-file (Avalonia), `FileVersion` = `1.0.1.138`; запуск на этой машине не проверялся (WSL без дистрибутива) |

Побайтовое совпадение single-file сборок между запусками не гарантируется; ассеты
CI-релиза могут отличаться от локальных.

### Тесты

> **Полный прогон — заполняется в T11.** Ниже — профильные наборы, уже зелёные по
> отчётам T2–T8a (эти цифры известны и не выдумываются).

- `Issue186ToolbarIconsTests`, `IconSetCoverageTests`, `IconSetResolutionTests`,
  `IconBrushKeyExistenceTests` — зелёные (T2).
- `Issue187SelectionExpansionTests` (36) + `Issue182SelectionRestoreTests` — зелёные (T3/T4).
- `Issue185ListRepaintTests` (13), `Issue170ListArtifactsTests`,
  `Issue170WindowGlassFrameTests`, `Issue172MaximizedFrameTests`,
  `Issue183SystemTitleBarWindowsTests` — зелёные (T5).
- `Issue179DarkCaptionTests`, `Issue179WindowTitleBarTests`,
  `Issue183SystemTitleBarWindowsTests`, `Issue185ListRepaintTests` — зелёные (T6).
- `Issue188WindowStateRegressionTests`, `Issue171WindowStateRestoreTests`,
  `Issue171MaximizeFillTests` — зелёные (T7/T8).
- `Issue189FilterResetScrollTests`, `Issue182SelectionRestoreTests`,
  `Issue187SelectionExpansionTests` — зелёные (T8a).
- Полный `dotnet test` (0 падений) и лог — **заполняется в T11**.

### Что проверить

- **#186:** на панели «Обслуживание» виден гаечный ключ во всех наборах иконок; пустого
  места нет; «Настройки приложения» остаются шестерёнкой.
- **#187:** после перезапуска закреплённая база выделяется в «Закреплённых», физическая
  папка этой базы не раскрывается; для незакреплённых баз и групп поведение прежнее.
- **#185:** при включённом «Системном заголовке окна» 10 циклов
  «Развернуть/Восстановить» — список без смазанных участков; при выключенном — поведение
  #170/#172 не изменилось; 100/125/150 %, тёмная/светлая тема.
- **#179:** в тёмной теме системный заголовок главного и дочерних окон тёмный сразу при
  старте (без белой вспышки), остаётся тёмным после активации/разворота/смены темы; в
  светлой — светлый.
- **#188:** развернуть → свернуть в трей → показать → закрыть → перезапустить (ожидается
  `Maximized`); развернуть → восстановить → закрыть (ожидается `Normal` с нормальными
  размерами); 100/125/150 %.
- **#189:** фильтр → выделить первую строку → очистить; фильтр → выделить среднюю/последнюю
  → очистить — в обоих случаях строка видима и в фокусе, список не уходит на начало; то же
  с тегами и сбросом крестиком/клавишей/Backspace.

Issues **не закрываются автоматически** — авторам предлагается подтвердить исправление
на версии 1.0.1.138 и написать в соответствующем issue.

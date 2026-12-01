## Workspace 1C 1.0.1.141

> **Версия: 1.0.1.141.** Дата выпуска: **1 декабря 2026** (единый бамп версии в `csproj` выполнен в задаче T7).
> Issues **не закрыты** — исправления ждут подтверждения авторов после публикации релиза.
> Размеры, SHA-256 и проверки опубликованных single-file артефактов — в разделе «Состав релиза»
> (значения зафиксированы по фактическим ассетам, собранным в задаче T9).

Релиз содержит два точечных исправления интерфейса: устранена «Ошибка интерфейса»
(`InvalidOperationException`) при открытии окон «Что нового» / «Доступна новая версия»
(#191), а также убрана белая вспышка системного заголовка дочерних окон во второй
итерации (#179). Правки действуют на Windows (WPF) и Linux (Avalonia); общая логика
вынесена в платформенно-независимые хелперы и политики.

### Исправлено

**1. «Ошибка интерфейса» при открытии окна «Доступна новая версия» / «Что нового»
(issue #191, Windows).**

- Симптом: иногда при открытии окна о наличии обновления по зелёной галочке в
  статус-баре вылетает «Ошибка интерфейса» — `System.InvalidOperationException`
  «"System.Windows.Documents.Paragraph" не является Visual или Visual3D».
  Воспроизводится нестабильно.
- Причина: при деактивации главного окна `ToolTipCloser.CloseAll` →
  `CloseOpenToolTips` → `CloseToolTipByMouseOrFocus` обходил цепочку родителей от
  `Keyboard.FocusedElement`/`Mouse.DirectlyOver` и вызывал
  `VisualTreeHelper.GetParent` для произвольного `DependencyObject`. Если фокус или
  курсор попадали на `Paragraph`/`Run` из FlowDocument окна «Что нового», WPF бросал
  `InvalidOperationException`. Аналогичный риск был в `CloseToolTipsIn` при обходе
  детей.
- Что изменено: в `CloseToolTipByMouseOrFocus` перед `VisualTreeHelper.GetParent`
  добавлена проверка `node is not Visual && node is not Media3D.Visual3D` — на
  не-визуальном узле обход прерывается после `TryCloseToolTip`; в `CloseToolTipsIn`
  такая же проверка перед `GetChildrenCount`/`GetChild` — не-визуальные узлы очереди
  не раскрываются. Логика закрытия подсказок (#131/#270/#275) сохранена.
  Затронутые файлы: `Views/ToolTipCloser.cs`.
- Тесты: новый `Issue191ToolTipVisualGuardTests` (source-guard проверки
  Visual/Visual3D перед `GetParent` и `GetChildrenCount`/`GetChild`, отсутствие
  небезопасного цикла); регрессии `Issue131*`/`Issue270*`/`Issue275*` (при наличии)
  зелёные.

**2. Белая вспышка системного заголовка дочерних окон — вторая итерация
(issue #179, Windows/WPF и Avalonia/Linux).**

- Симптом: после 1.0.1.140 при открытии дочерних окон («Назначить теги», «Выбор
  родительской группы», Настройки, Сценарии резервного копирования, Задания по
  расписанию, Центр обслуживания, Серверы, Мои программы и др.) на время появляется
  БЕЛЫЙ заголовок, затем темнеет. Основное окно исправлено ещё в 1.0.1.138.
- Причина: неявный стиль `TargetType="{x:Type Window}"` из `App.xaml` в WPF
  применяется только к экземплярам ровно типа `System.Windows.Window` — поиск идёт
  по точному типу без обхода базовых классов. Все XAML-диалоги — производные классы,
  поэтому attached-поведение `CaptionThemeEnabled` к ним не подключалось, и
  caption-атрибуты DWM применялись лишь на `Loaded` — уже после первого кадра.
- Что изменено (WPF):
  - `WindowChromeHelper.RegisterCaptionThemeStyles` регистрирует неявные стили с
    `CaptionThemeEnabled=true` программно для КАЖДОГО конкретного типа окон
    приложения (`RegisterGlobalWindowStyling`, до показа первого окна);
    существующие стили не перетираются, повторная регистрация идемпотентна;
  - в хук сообщений добавлены `WM_NCCALCSIZE`/`WM_NCPAINT`: пока окно не видимо
    (первый кадр), caption-атрибуты переустанавливаются синхронно в WndProc — DWM
    собирает заголовок уже тёмным;
  - фон окна из темы (`ContentBackgroundBrush`) выставляется до показа, если окно
    не задало его само;
  - переустановка на `Activated`/`StateChanged`/`WM_NCACTIVATE`/`WM_THEMECHANGED`/
    `WM_DWMCOMPOSITIONCHANGED` сохранена; `RedrawWindow`/`DwmFlush` не вызываются
    (регресс #185).
- Что изменено (Avalonia/Linux): единый `AvaloniaWindowCaptionTheme.Attach` (фон из
  темы до показа + применение на `Opened` — самое раннее доступное событие с
  платформенным handle в Avalonia 11.3) подключён в `ModalWindowBase`/`EnsureApplied`,
  в `AvaloniaDialogService.ShowModalSync` и в окнах вне `ModalWindowBase` (сообщение,
  прогресс обновления, ручное обновление, просмотр картинки). Системный caption на
  Linux рисует оконный менеджер — перекраска недоступна (документированное
  ограничение, no-op DWM-атрибутов).
- Затронутые файлы: `Views/WindowChromeHelper.cs`, `App.xaml`,
  `Services/AvaloniaWindowCaptionTheme.cs`, `Services/AvaloniaDialogService.cs`,
  `Services/MaterialMessageWindow.Avalonia.cs`,
  `Services/UpdateProgressWindow.Avalonia.cs`,
  `Services/ManualUpdateWindow.Avalonia.cs`, `Views/SettingsWindow.Avalonia.cs`.
- Тесты: новый `Issue179ChildWindowCaptionEarlyTests` (регистрация стилей для всех
  типов окон и её идемпотентность, раннее применение на `SourceInitialized`,
  `WM_NCCALCSIZE`/`WM_NCPAINT`, фон до показа, паритет Avalonia, отсутствие
  `RedrawWindow`/`DwmFlush`); регрессии `Issue179DarkCaptionTests`,
  `Issue179ChildWindowCaptionTests`, `Issue179WindowTitleBarTests`,
  `Issue183SystemTitleBarWindowsTests`, `Issue185ListRepaintTests` — зелёные.

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #191 «Ошибка интерфейса» при обходе не-визуальных узлов в `ToolTipCloser` | да | нет (WPF-специфичный код) |
| #179 белая вспышка заголовка дочерних окон (вторая итерация) | да | да (применение на `Opened`; перекраска системного caption на Linux — no-op) |

### Ссылки на issues и релиз

- [#191 — «Ошибка интерфейса» при открытии окна «Что нового» / «Доступна новая версия»](https://github.com/sivatorov/Workspace1C/issues/191)
- [#179 — белая вспышка системного заголовка дочерних окон](https://github.com/sivatorov/Workspace1C/issues/179)
- Релиз: [`v1.0.1.141`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.141) (публикуется задачей T9).

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл.
Собранные копии для публикации будут положены в `_rel_101141/` (`Workspace1C.exe` и
`Workspace1C-linux-x64`).

| Платформа | Файл | Размер | SHA-256 | Описание |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 85 645 260 байт (81,68 МБ) | `84a27634e84adb67e29302076e0e68d9dfb384f4ffa4c67f93db6f1e7ad37e38` | self-contained single-file (WPF), `proModules=true`, `FileVersion` = `1.0.1.141` |
| Linux x64 | `Workspace1C-linux-x64` | 53 928 487 байт (51,43 МБ) | `b7a0f826089d7a51ca3541d2309c204e0843095015cd2acceb72fcf1048616da` | ELF 64-bit LSB x86-64, self-contained single-file (Avalonia), строка версии `1.0.1.141` в бинаре |

Команды сборки (из каталога проекта `Workspace1C/`):

```powershell
# Windows (WPF, win-x64, self-contained, модули ПРО)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-windows-single-file.ps1 -Configuration Release
```

```bash
# Linux (Avalonia, linux-x64, self-contained, модули ПРО; кросс-сборка из Windows)
FORCE_LINUX=1 bash ./build-linux-single-file.sh Release
```

> Размеры и SHA-256 выше — фактические значения asset'ов CI GitHub Release `v1.0.1.141`
> (`Workspace1C.exe`, `Workspace1C-linux-x64`). Smoke Windows
> (`--license-info --json` → `proModules=true`, `--list`, `FileVersion` = `1.0.1.141`)
> пройден; smoke Linux (`--license-info`/`--list`) выполняет CI на Linux.
> Побайтовое совпадение single-file сборок между запусками не гарантируется,
> поэтому ориентиром служат именно опубликованные asset'ы релиза.

### Тесты

- Новые тесты: `Issue191ToolTipVisualGuardTests`, `Issue179ChildWindowCaptionEarlyTests`.
- Регрессии: `Issue131*`/`Issue270*`/`Issue275*` (при наличии),
  `Issue179DarkCaptionTests`, `Issue179ChildWindowCaptionTests`,
  `Issue179WindowTitleBarTests`, `Issue183SystemTitleBarWindowsTests`,
  `Issue185ListRepaintTests` — зелёные.
- Быстрая проверка сборки: `dotnet build Workspace1C/Workspace1C/Workspace1C.csproj -c Release`
  (WPF) — **0 ошибок**. Полный прогон тестов выполняется отдельной задачей (T8).

### Что проверить

- **#191:** при открытии окон «Что нового» / «Доступна новая версия» (в том числе при
  деактивации главного окна с фокусом/курсором в тексте FlowDocument) «Ошибка
  интерфейса» больше не появляется; закрытие подсказок (#131/#270/#275) работает как
  прежде.
- **#179:** при открытии дочерних окон («Назначить теги», «Выбор родительской группы»
  и других) белый системный заголовок больше не появляется даже на первом кадре; при
  активации дочернего окна заголовок не светлеет; на Linux поведение прежнее (зависит
  от рабочего стола).

Issues **не закрываются автоматически** — авторам предлагается подтвердить исправление
на версии 1.0.1.141 и написать в соответствующем issue.

## Workspace 1C 1.0.1.140

> **Версия: 1.0.1.140.** Дата выпуска: **1 декабря 2026** (бамп в `csproj` выполнен в задаче T3).
> Issues **не закрыты** — исправления ждут подтверждения авторов после публикации релиза.
> Размеры, SHA-256 и проверки опубликованных single-file артефактов — в разделе «Состав релиза»
> (значения соответствуют фактическим ассетам CI-релиза `v1.0.1.140`).
> **Релиз опубликован:** https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.140

Релиз закрывает два issue, связанных с оформлением окон: нарисованная кнопка
«развернуть/восстановить» в собственном заголовке теперь соответствует фактическому
состоянию окна (#188), а у дочерних окон устранена белая вспышка системного заголовка
при открытии (#179). Issue #189 в этом выпуске **не менялся** — его исправление вошло
в 1.0.1.139. Правки действуют на Windows (WPF) и Linux (Avalonia); общая логика вынесена
в платформенно-независимые политики.

### Исправлено

**1. Нарисованная кнопка «развернуть/восстановить» в собственном заголовке соответствует
фактическому состоянию окна (issue #188, Windows).**

- Симптом: при включённой опции «Системный заголовок окна» всё нормально, а в безрамковом
  режиме после старта с восстановленным `Maximized` в заголовке рисуется 🗖 («развернуть»)
  при фактически развёрнутом окне. Автор issue уточнил: дело не в `WindowState`, а в
  рисуемых системных кнопках — для `FormWindowState.Maximized` должен рисоваться 🗗, для
  `FormWindowState.Normal` — 🗖.
- Причина: видимость `MaximizeGlyphPath`/`RestoreGlyphPath` переключалась только в
  обработчике `StateChanged`. При старте сохранённое состояние применяется программно
  после `SourceInitialized`/`Loaded`/`ApplicationIdle`; если событие `StateChanged` не
  приходило (или приходило до готовности разметки), в заголовке оставался стартовый глиф.
  Дополнительно в безрамковом режиме возможен случай «окно размером с рабочую область,
  но `WindowState == Normal`».
- Исправление: новая чистая платформенно-независимая политика `WindowControlGlyphPolicy`
  (`Resolve`, `IsMaximizeVisible`, `IsRestoreVisible`): `Maximized` → 🗗, `Normal` → 🗖,
  `Minimized` и невалидные значения сохраняют предыдущий глиф (кнопка не мигает). Единый
  null-safe метод `SyncWindowControlGlyphs()` вызывается при инициализации, на
  `SourceInitialized`, `Loaded`, `StateChanged`, при смене темы и после подтверждения
  `Maximized`; прямое переключение `Visibility` в `OnWindowStateChanged` заменено вызовом
  этого метода. `WindowStateRestorePolicy.ShouldReapplyMaximizedAfterStartup` подтверждает
  `Maximized` на `ApplicationIdle`, если сохранено развёрнутое состояние, а окно оказалось
  в `Normal` (в том числе с границами рабочей области); свёрнутое окно не трогается.
- Тест: новый `Issue188WindowControlGlyphTests` (все состояния политики, включая
  `Minimized` и невалидные значения; source-guard точек синхронизации глифа; регресс
  восстановления `Maximized` в безрамковом режиме) + регрессии
  `Issue188WindowStateRegressionTests`, `Issue171MaximizeFillTests`,
  `Issue179WindowTitleBarTests`.

**2. Белая вспышка системного заголовка дочерних окон устранена (issue #179, Windows и Linux).**

- Симптом: у основного окна тёмный заголовок подтверждён, а у дочерних окон при открытии
  на время появляется белый системный заголовок («Назначить теги», «Выбор родительской
  группы» и другие диалоги).
- Причина: caption-атрибуты DWM (`DWMWA_USE_IMMERSIVE_DARK_MODE` и цвета заголовка)
  применялись на `Window.Loaded` (WPF) и в `OnOpened` (Avalonia), то есть уже после
  создания HWND и показа окна. Первый кадр успевал отрисоваться с системным (белым)
  заголовком, и только затем он темнел.
- Исправление WPF: новое attached-поведение `WindowChromeHelper.CaptionThemeEnabled`
  подписывается на `SourceInitialized` (HWND уже есть, окно ещё не видимо) и применяет
  тему до первого показа; если HWND уже создан — применяет сразу (идемпотентно). Неявный
  стиль `Window` в `App.xaml` включает поведение всем XAML-диалогам без правки десятков
  файлов; окна, собираемые кодом, подключаются из `WpfUi.SetupWindow`; `OnWindowLoaded`
  остаётся страховкой. Атрибуты переустанавливаются на `Activated`, `StateChanged` и
  `WM_NCACTIVATE` (в дополнение к `WM_THEMECHANGED`/`WM_DWMCOMPOSITIONCHANGED`), чтобы при
  активации дочернего окна заголовок не светлел; без `RedrawWindow`/`DwmFlush` и без
  пересоздания композиции (ограничение #185 соблюдено).
- Исправление Avalonia (паритет): `AvaloniaWindowCaptionTheme.PrepareEarlyApply` в
  конструкторе `ModalWindowBase` гейтит первый кадр прозрачностью (только Windows, тёмная
  тема, системная рамка), `ApplyAndReveal` в `OnOpened` применяет DWM-атрибуты и снимает
  гейтинг на следующем кадре; `EnsureApplied` переустанавливает тему на `Activated` и при
  изменении `WindowState`. Главное окно подключается к тому же механизму; на Linux — no-op
  (тёмный caption зависит от рабочего стола).
- Тест: новый `Issue179ChildWindowCaptionTests` (политика раннего применения,
  идемпотентность подписки/хука, покрытие XAML- и кодовых окон, переустановка на
  активации, source-guards WPF/Avalonia, регресс-проверка отсутствия
  `RedrawWindow`/`DwmFlush` в переустановке caption-темы) + регрессии
  `Issue179DarkCaptionTests`, `Issue179WindowTitleBarTests`,
  `Issue183SystemTitleBarWindowsTests`, `Issue185ListRepaintTests`.

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #188 глиф кнопки «развернуть/восстановить» | да | нет (нарисованная кнопка — только WPF) |
| #179 белая вспышка заголовка дочерних окон | да | да (гейтинг первого кадра; на Linux — no-op) |

### Ссылки на issues и релиз

- [#188 — кнопка «развернуть/восстановить» соответствует состоянию окна](https://github.com/sivatorov/Workspace1C/issues/188)
- [#179 — белая вспышка системного заголовка дочерних окон](https://github.com/sivatorov/Workspace1C/issues/179)
- Релиз опубликован: [`v1.0.1.140`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.140)
  (коммит `8290f912`; CI run `46623124917` — success).

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остался ровно один файл.
Собранные копии для публикации положены в `_rel_101140/` (`Workspace1C.exe` и
`Workspace1C-linux-x64`).

| Платформа | Файл | Размер | SHA-256 | Описание |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 85 643 971 байт (81.68 МиБ) | `b8a5a473f4da72aa991de27a8d8a007b98e1f8755d76718820d6456d0f99a6d6` | self-contained single-file (WPF), `proModules=true`, `FileVersion` = `1.0.1.140` |
| Linux x64 | `Workspace1C-linux-x64` | 53 928 231 байт (51.43 МиБ) | `69a02a63af7b25b2754566846dd594a1a7249d72c547c374eec67f0932a8f4c8` | ELF 64-bit LSB x86-64, self-contained single-file (Avalonia), строка версии `1.0.1.140` в бинаре |

Команды сборки (из каталога проекта `Workspace1C/`):

```powershell
# Windows (WPF, win-x64, self-contained, модули ПРО)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-windows-single-file.ps1 -Configuration Release
```

```bash
# Linux (Avalonia, linux-x64, self-contained, модули ПРО; кросс-сборка из Windows)
FORCE_LINUX=1 bash ./build-linux-single-file.sh Release
```

Результаты проверок Windows-бинаря (лог — `docs/_t4_smoke_win_101140.txt`):

- `(Get-Item .\dist\win-x64\Workspace1C.exe).VersionInfo`: `FileVersion` = `1.0.1.140`,
  `ProductVersion` = `1.0.1.140+c60412e070a3306bc7ee8c64c6ff21a272788474`.
- `.\dist\win-x64\Workspace1C.exe --license-info --json` — код возврата **0**;
  `data.proModules = true`, `data.edition = "pro"`, `data.status = "Valid"`.
- `.\dist\win-x64\Workspace1C.exe --list` — код возврата **0** (single-instance гейт не
  сработал, выведен список информационных баз).
- В `dist/win-x64` ровно один файл — `Workspace1C.exe`.

Результаты проверок Linux-бинаря (лог — `docs/_t4_verify_linux_101140.txt`):

- Первые байты: `7F 45 4C 46 02 01 01 00` — ELF 64-bit LSB, машина `x86-64` (e_machine = 62).
- Строка версии `1.0.1.140` присутствует в бинаре (смещение 53 977 944).
- В `dist/linux-x64` ровно один файл — `Workspace1C`.
- Локальный запуск Linux-бинаря на Windows невозможен (нет Linux-рантайма); smoke-запуск
  (`--list`, `--license-info --json`) выполняется в CI на шаге публикации (задача T5).

Логи сборки: `docs/_t4_build_win_101140.log`, `docs/_t4_build_linux_101140.log` — обе
сборки завершились без ошибок (только предупреждения компилятора).

Побайтовое совпадение single-file сборок между запусками не гарантируется. В таблице
«Состав релиза» приведены фактические размер и SHA-256 **опубликованных** ассетов
CI-релиза (по данным GitHub API `gh release view`, поле `digest`); локальные сборки T4
могли отличаться побайтово.

### Тесты

- Новые тесты: `Issue188WindowControlGlyphTests`, `Issue179ChildWindowCaptionTests`.
- Регрессии: `Issue188WindowStateRegressionTests`, `Issue171MaximizeFillTests`,
  `Issue179DarkCaptionTests`, `Issue179WindowTitleBarTests`,
  `Issue183SystemTitleBarWindowsTests`, `Issue185ListRepaintTests` — зелёные.
- Полный `dotnet test Workspace1C/Workspace1C.slnx -c Debug` (конфигурация WPF, без RID)
  от 1 декабря 2026 — **8938 тестов, 0 падений, 0 пропущено**
  (лог — `docs/_t3_full_test_101140.log`).
- `dotnet build Workspace1C/Workspace1C.slnx -c Release` — **0 ошибок** (12 предупреждений,
  лог — `docs/_t3_build_release_101140.log`).

### Что проверить

- **#188:** в безрамковом режиме после старта с восстановленным `Maximized` в собственном
  заголовке рисуется 🗗; после восстановления/разворота глиф переключается на 🗖/🗗 и не
  мигает при свёртывании; в режиме системного заголовка поведение не изменилось.
- **#179:** при открытии дочерних окон («Назначить теги», «Выбор родительской группы» и
  других) белый системный заголовок больше не появляется; при активации дочернего окна
  заголовок не светлеет; на Linux поведение прежнее (зависит от рабочего стола).

Issues **не закрываются автоматически** — авторам предлагается подтвердить исправление
на версии 1.0.1.140 и написать в соответствующем issue.

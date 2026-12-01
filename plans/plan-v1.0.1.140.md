# План релиза 1.0.1.140 — issues #188 и #179 (#189 — без изменений)

## 1. Исходное состояние (проверено через GitHub API 01.12.2026)

Репозиторий: `sivatorov/Workspace1C`, ветка `main`.
Последний релиз: **v1.0.1.139** (опубликован 01.12.2026, assets `Workspace1C.exe` и
`Workspace1C-linux-x64`). Версия в [`Workspace1C.csproj`](../Workspace1C/Workspace1C/Workspace1C.csproj:62)
— **1.0.1.139**.

Открытых issues три:

| Issue | Комментариев | Последний автор | Последний комментарий (не мой) | Решение |
|---|---|---|---|---|
| #189 Сброс фильтра. Активная строка | 5 | 7OH (01.12 06:32) | «После фикса #187 — вроде норм стало. @RizvanShikhammatov — у Вас как?» | кода не менять: исправление уже в 1.0.1.139, ждём подтверждения автора |
| #188 WindowState/кнопка окна (2) | 2 | ArtyoZ (01.12 06:11) | «Нет, не исправлено… дело не в WindowState, а в рисуемых системных кнопках: для `Maximized` должен рисоваться 🗗, для `Normal` — 🗖» | исправить |
| #179 Разные рамки заголовка у окон | 27 | ArtyoZ (01.12 06:19) | «Подтверждаю исправление для основного окна. А в дочерних проблема остаётся: белый заголовок появляется на некоторое время при открытии дочерних окон» | исправить |

Issues **не закрываются** — после релиза добавляются комментарии с версией.

## 2. Анализ причин

### #188 — глиф кнопки «развернуть/восстановить» не соответствует состоянию

- В [`MainWindow.xaml`](../Workspace1C/Workspace1C/Views/MainWindow.xaml:328) два пути:
  `MaximizeGlyphPath` (видим по умолчанию) и `RestoreGlyphPath` (`Collapsed`).
- Видимость переключается только в
  [`OnWindowStateChanged`](../Workspace1C/Workspace1C/Views/MainWindow.xaml.cs:1805) —
  по событию `StateChanged`.
- При старте состояние применяется в
  [`ApplySavedWindowLayout`](../Workspace1C/Workspace1C/Views/MainWindow.Events.cs:97)
  (границы → `_pendingWindowState`), затем подтверждается в
  [`EnsureSavedWindowState`](../Workspace1C/Workspace1C/Views/MainWindow.Events.cs:257)
  на `SourceInitialized`/`Loaded` и ещё раз на `ApplicationIdle`
  ([`ReconfirmMaximizedState`](../Workspace1C/Workspace1C/Views/MainWindow.Events.cs:311)).
  Если финальное состояние выставляется без события `StateChanged` (или событие
  приходит, когда разметка ещё не готова), глиф остаётся стартовым — «развернуть»
  при фактически развёрнутом окне.
- Дополнительно в безрамковом режиме возможен случай «окно размером с рабочую
  область, но `WindowState == Normal`» — тогда и системная кнопка, и глиф
  показывают «развернуть».

Исправление:
1. Чистая политика `WindowControlGlyphPolicy` (платформенно-независимая):
   `Maximized → Restore видим, Maximize скрыт`; `Normal → Maximize видим, Restore скрыт`;
   для `Minimized` — сохраняется предыдущее отображение (окно свёрнуто, глиф не мигает).
2. Единый метод `SyncWindowControlGlyphs()` в главном окне, вызываемый из:
   инициализации (`UpdateWindowControlGlyphs`), `SourceInitialized`, `Loaded`
   (`ContentRendered`), `StateChanged`, после `ReconfirmMaximizedState` и при смене темы.
3. Диагностика/подтверждение состояния: если после `ApplicationIdle` границы окна
   совпадают с рабочей областью, а `WindowState == Normal`, — повторно применить
   `Maximized` (расширить существующую политику `WindowStateRestorePolicy`, не
   дублировать логику).
4. Тесты: `Issue188WindowControlGlyphTests` — политика (все состояния), источник
   синхронизации (source-guard), регресс `Issue188WindowStateRegressionTests`,
   `Issue171*`.

### #179 — белая вспышка системного заголовка дочерних окон

- WPF: заголовок DWM настраивается в
  [`OnWindowLoaded`](../Workspace1C/Workspace1C/Views/WindowChromeHelper.cs:768) —
  глобальный обработчик класса `Window.LoadedEvent`. `Loaded` наступает после
  создания HWND и показа окна, поэтому дочернее окно успевает отрисоваться с белой
  системной рамкой; через мгновение атрибуты применяются и заголовок темнеет.
- Avalonia: [`ModalWindowBase.OnOpened`](../Workspace1C/Workspace1C/Views/ModalWindowBase.cs:993)
  вызывает `AvaloniaWindowCaptionTheme.Apply` — тот же поздний момент (окно уже
  показано).

Исправление:
1. Применять caption-атрибуты **до первого показа** — на `SourceInitialized`
   (HWND уже есть, окно ещё не видимо).
2. Глобальное подключение без правки десятков диалогов: attached-поведение
   `WindowChromeHelper.CaptionThemeEnabled` (или общий `CaptionThemeWindowHook`),
   выставляемое неявным стилем `Window` в [`App.xaml`](../Workspace1C/Workspace1C/App.xaml:1);
   в callback — подписка на `SourceInitialized` + немедленное применение, если HWND
   уже создан. Для окон, собираемых кодом, — вызов из
   [`WpfUi.SetupWindow`](../Workspace1C/Workspace1C/Views/WpfUi.cs:26).
3. Переустанавливать атрибуты на `Activated`, `StateChanged`, `WM_NCACTIVATE`
   (в дополнение к существующим `WM_THEMECHANGED`/`WM_DWMCOMPOSITIONCHANGED`),
   чтобы заголовок не «светлел» при активации дочернего окна.
4. Avalonia-паритет: применять тему на самом раннем доступном событии создания
   платформенного handle (проверить `HandleCreated` в Avalonia 11; иначе — в
   `OnOpened` до отрисовки, с гейтингом прозрачности на один кадр), плюс
   `Activated`/`StateChanged`/смена темы.
5. Тесты: `Issue179ChildWindowCaptionTests` — политика раннего применения,
   идемпотентность подписки, source-guard WPF/Avalonia; регресс
   `Issue179DarkCaptionTests`, `Issue179WindowTitleBarTests`,
   `Issue183SystemTitleBarWindowsTests`.

### #189 — изменений не требуется

Последний комментарий (7OH) подтверждает, что после #187 поведение корректно;
исправление выпущено в 1.0.1.139. Код не меняем, issue не закрываем.
Решение по комментарию: новый комментарий не добавляем (последнее сообщение —
вопрос автору issue), чтобы не создавать шум.

## 3. Архитектура исправлений

```mermaid
flowchart TD
    A[Окно создаётся] --> B[HWND создан SourceInitialized]
    B --> C[Применить caption-тему до показа]
    C --> D[Показать окно без белой вспышки]
    E[Состояние окна меняется] --> F[WindowControlGlyphPolicy]
    F --> G[SyncWindowControlGlyphs]
    G --> H[Глиф Maximize или Restore]
    I[Старт приложения] --> J[ApplySavedWindowLayout]
    J --> K[SourceInitialized Loaded ApplicationIdle]
    K --> L[Подтвердить Maximized]
    L --> F
    M[Смена темы] --> C
    M --> G
```

## 4. Декомпозиция на отдельные задачи (каждый пункт — новая задача)

1. **#188** — политика глифа + синхронизация во всех точках жизненного цикла +
   подтверждение `Maximized`; тесты `Issue188WindowControlGlyphTests`; запись в
   CHANGELOG/README под готовящийся выпуск 1.0.1.140.
2. **#179** — раннее применение caption-темы для дочерних окон (WPF и Avalonia),
   переустановка на активации; тесты `Issue179ChildWindowCaptionTests`; запись в
   CHANGELOG/README под 1.0.1.140.
3. **Версия** — после всех изменений: `1.0.1.139 → 1.0.1.140` в
   `Workspace1C.csproj` (`Version`, `AssemblyVersion`, `FileVersion`,
   `InformationalVersion`), бейдж и таблица README, заголовок `[1.0.1.140]` в
   CHANGELOG, `rel_notes_1.0.1.140.md`; полный прогон `dotnet test`.
4. **Сборка** — ровно один исполняемый файл Windows
   (`build-windows-single-file.ps1 -Configuration Release`, модули ПРО обязательны)
   и один Linux (`FORCE_LINUX=1 ./build-linux-single-file.sh Release` или
   `build-linux-single-file.ps1`); smoke `--list`, `--license-info --json`
   (`proModules=true`), проверка `FileVersion`; зафиксировать размеры и SHA-256.
5. **Публикация** — коммит, push в `main`, тег `v1.0.1.140`; CI
   [`.github/workflows/release.yml`](../Workspace1C/.github/workflows/release.yml:29)
   собирает оба файла и создаёт GitHub Release; проверить `/releases/latest` и
   наличие обоих asset'ов.
6. **Telegram** — новость о релизе в канал `-1004425443528` (токен из профиля
   `notifications.json`, как в существующих скриптах `_t16_tg_send_*`); сохранить
   подтверждение отправки.
7. **Комментарии в issues** — #188 и #179: что исправлено и в какой версии, что
   проверить; issues не закрывать. #189 — без изменений.
8. **Финальная сверка** — все три issues открыты, версия в `csproj`/README/теге
   совпадает, релиз и пост опубликованы, комментарии добавлены.

## 5. Политика версии

- Меняется только последнее число: **1.0.1.139 → 1.0.1.140**.
- Записи CHANGELOG/README по #188 и #179 добавляются в задачах 1–2 под заголовком
  готовящегося выпуска; фактическая смена версии в проекте, бейджах и теге — в
  задачах 3–5 после всех исправлений.

## 6. Ограничения

- Issues не закрываются.
- Каждый пункт раздела 4 выполняется отдельной задачей.
- Сборка — только с модулями ПРО (как в релизе 1.0.1.139); Community-вариант не
  выпускается.
- Linux-бинарь локально не запускается (нет Linux-рантайма) — smoke выполняется в CI.

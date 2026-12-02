## Workspace 1C 1.0.1.142

> **Версия: 1.0.1.142.** Дата выпуска: **2 декабря 2026** (единый бамп версии в `csproj` выполнен в задаче T4).
> Issues **не закрыты** — исправление ждёт подтверждения автора после публикации релиза.
> Размеры и SHA-256 single-file артефактов зафиксированы в разделе «Состав релиза»
> по фактически собранным локально файлам (задача T6).

Релиз содержит одно точечное исправление интерфейса: подсказка кнопки 🗗 в собственном
заголовке окна теперь соответствует состоянию окна («Развернуть» / «Свернуть в окно»)
в главном и дочерних окнах на Windows (WPF) и Linux (Avalonia).

### Исправлено

**1. Неверная подсказка кнопки 🗗 в собственном заголовке окна (issue #192,
Windows/WPF и Linux/Avalonia).**

- Симптом (ArtyoZ): в главном окне WPF на кнопке 🗗 в развёрнутом состоянии
  подсказка «Развернуть»; в дочерних окнах — «Восстановить».
- Причина: в `Views/MainWindow.xaml` у `MaximizeButton` статический
  `ToolTip="Window.Maximize"`, который не обновлялся по `WindowState`;
  в Avalonia `WindowControlButton` менял только глиф; дочерние окна
  использовали ключ `Window.Restore` со значением «Восстановить».
- Что изменено:
  - новый ключ локализации `Window.RestoreInWindow` — «Свернуть в окно» (ru),
    «Restore Down» (en);
  - WPF: `SyncWindowControlGlyphs` обновляет `ToolTip` у `MaximizeButton`
    по `WindowState` (`Maximized` → «Свернуть в окно», `Normal` → «Развернуть»,
    `Minimized` не сбрасывает подсказку);
  - Avalonia: `WindowControlButton.UpdateGlyph` обновляет подсказку аналогично;
  - дочерние окна: `ModalWindowBase.UpdateMaximizeTooltip` и
    `WindowChromeHelper` (`StateChanged`) используют `Window.RestoreInWindow`
    вместо `Window.Restore`;
  - ключи `Window.Restore`/`Window.Maximize` сохранены для других контекстов.
- Затронутые файлы: `Localization/Languages/ru.json`, `en.json`,
  `Views/MainWindow.xaml.cs`, `Views/MainWindow.Avalonia.Controls.cs`,
  `Views/ModalWindowBase.cs`, `Views/WindowChromeHelper.cs`.
- Тесты: новый `Issue192WindowTooltipTests` (7 проверок), регрессии
  `Issue188WindowControlGlyphTests` и `Issue179*` — 116/116.

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #192 подсказка кнопки 🗗 по состоянию окна (главное и дочерние окна) | да | да |

### Ссылки

- [#192 — неверная подсказка кнопки 🗗 в собственном заголовке окна](https://github.com/sivatorov/Workspace1C/issues/192)
- Релиз: [`v1.0.1.142`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.142) (публикуется задачей T7).

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл.
Собранные копии для публикации положены в `_rel_101142/` (`Workspace1C.exe` и
`Workspace1C-linux-x64`).

| Платформа | Файл | Размер | SHA-256 | Описание |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 85 755 278 байт (81,78 МБ) | `745E9EF78F2CECDCCCDA9A25203637BAE5ED656344D54E818E319D43611A5615` | self-contained single-file (WPF), `proModules=true`, `FileVersion` = `1.0.1.142` |
| Linux x64 | `Workspace1C-linux-x64` | 54 034 093 байта (51,53 МБ) | `F57DA5FEB9393BD3E243F60D81BD806E7A9DFCAF8442EA8B962AE81E95AB6403` | ELF 64-bit LSB x86-64, self-contained single-file (Avalonia), строка версии `1.0.1.142` в бинаре |

Команды сборки (из каталога проекта `Workspace1C/`):

```powershell
# Windows (WPF, win-x64, self-contained, модули ПРО)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-windows-single-file.ps1 -Configuration Release
```

```bash
# Linux (Avalonia, linux-x64, self-contained, модули ПРО; кросс-сборка из Windows)
FORCE_LINUX=1 bash ./build-linux-single-file.sh Release
```

> Размеры и SHA-256 выше сняты с фактически собранных локально single-file артефактов
> `v1.0.1.142` (`Workspace1C.exe`, `Workspace1C-linux-x64`; задача T6).
> Windows: `FileVersion` = `1.0.1.142`, `--license-info --json` → `proModules=true`,
> `--list` — без ошибок. Linux: ELF 64-bit LSB x86-64, строка версии `1.0.1.142`
> в бинаре; smoke-запуск выполняет CI. Побайтовое совпадение single-file сборок
> между запусками не гарантируется, поэтому ориентиром служат именно опубликованные
> asset'ы релиза.

### Что проверить

- **Главное окно:** в развёрнутом состоянии подсказка кнопки 🗗 — «Свернуть в окно»,
  в обычном — «Развернуть»; развернуть/свернуть в окно работает корректно (WPF и Avalonia).
- **Дочерние окна:** подсказка кнопки 🗗 соответствует состоянию («Развернуть» /
  «Свернуть в окно») вместо прежнего «Восстановить»; развернуть/свернуть в окно
  работает корректно (WPF и Avalonia).
- **Обе платформы:** поведение одинаково на Windows (WPF) и Linux (Avalonia).

Issues **не закрываются автоматически** — автору предлагается подтвердить исправление
на версии 1.0.1.142 и написать в соответствующем issue.

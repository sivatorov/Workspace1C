## Workspace 1C 1.0.1.142

> **Версия: 1.0.1.142.** Дата выпуска: **2 декабря 2026** (единый бамп версии в `csproj` выполнен в задаче T4).
> Issues **не закрыты** — исправление ждёт подтверждения автора после публикации релиза.
> Размеры и SHA-256 в разделе «Состав релиза» соответствуют опубликованным asset'ам
> GitHub Release `v1.0.1.142` (сборка CI).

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
Опубликованные asset'ы релиза собирает CI; локальные копии в `_rel_101142/`
(`Workspace1C.exe` и `Workspace1C-linux-x64`) могут отличаться побайтово.

| Платформа | Файл | Размер | SHA-256 | Описание |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 85 645 224 байта (81,68 МБ) | `C38EAB99D62A5053577BA80DB7FF1FE466BA5DD81BE7FC803A877F0F7D696C9D` | self-contained single-file (WPF), `proModules=true`, `FileVersion` = `1.0.1.142` |
| Linux x64 | `Workspace1C-linux-x64` | 53 928 295 байт (51,43 МБ) | `8C5266C2635AE1EBBE9F44CBDDE932EA937B2459C84301D7DF71FFFA5BCFDA1D` | ELF 64-bit LSB x86-64, self-contained single-file (Avalonia), строка версии `1.0.1.142` в бинаре |

Размеры и SHA-256 соответствуют опубликованным asset'ам GitHub Release
`v1.0.1.142` (сборка CI, опубликованы 2026-12-02T06:57:00Z); локальные копии
в `_rel_101142/` могут отличаться побайтово.

Команды сборки (из каталога проекта `Workspace1C/`):

```powershell
# Windows (WPF, win-x64, self-contained, модули ПРО)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-windows-single-file.ps1 -Configuration Release
```

```bash
# Linux (Avalonia, linux-x64, self-contained, модули ПРО; кросс-сборка из Windows)
FORCE_LINUX=1 bash ./build-linux-single-file.sh Release
```

> Размеры и SHA-256 выше сняты с опубликованных asset'ов GitHub Release `v1.0.1.142`
> (сборка CI): `Workspace1C.exe` и `Workspace1C-linux-x64`. Локальная сборка T6
> в `_rel_101142/` может отличаться побайтово.
> Windows: `FileVersion` = `1.0.1.142`, `--license-info --json` → `proModules=true`,
> `--list` — без ошибок. Linux: ELF 64-bit LSB x86-64, строка версии `1.0.1.142`
> в бинаре; smoke-запуск выполняет CI. Побайтовое совпадение single-file сборок
> между запусками не гарантируется.

### Что проверить

- **Главное окно:** в развёрнутом состоянии подсказка кнопки 🗗 — «Свернуть в окно»,
  в обычном — «Развернуть»; развернуть/свернуть в окно работает корректно (WPF и Avalonia).
- **Дочерние окна:** подсказка кнопки 🗗 соответствует состоянию («Развернуть» /
  «Свернуть в окно») вместо прежнего «Восстановить»; развернуть/свернуть в окно
  работает корректно (WPF и Avalonia).
- **Обе платформы:** поведение одинаково на Windows (WPF) и Linux (Avalonia).

Issues **не закрываются автоматически** — автору предлагается подтвердить исправление
на версии 1.0.1.142 и написать в соответствующем issue.

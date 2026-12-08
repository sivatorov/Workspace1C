## Workspace 1C 1.0.1.164

> **Версия: 1.0.1.164.** Дата выпуска: **8 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» проставляет локальная релизная сборка
> (задача «е»); ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово.

Релиз — устранение регрессии скругления углов окон, внесённой в 1.0.1.163 (#195), и справка в
окне ролей ПРО (#203). Дополнительно исправлена автоотправка новости в Telegram в CI
(UTF-8-безопасная обрезка текста). Мажор/минор/сборка версии не менялись.

### Исправлено

- **#195 «Края окна 2» — устранена регрессия 1.0.1.163 и добита исходная проблема.**
  **Причина.** В 1.0.1.163 контейнер содержимого скруглял все 4 угла (включая верхние,
  примыкающие к шапке), а радиус клипа/рамки/шапки расходился, из-за чего за круглой рамкой в
  углах просвечивали слои разного цвета («разноцветные заплатки») и появлялось скругление в
  нижней части заголовка; плюс подложка окна стала непрозрачной. **Исправление.** Контейнер
  содержимого скругляет только внешние (нижние) углы, верхние даёт шапка; единый радиус
  рамки/шапки/контейнера/клипа; в развёрнутом окне углы прямые; главное и дочерние окна
  одинаково; Windows (WPF) и Linux (Avalonia). Файлы: `Views/WindowChromeHelper.cs`,
  `Views/MainWindow.xaml.cs`, `Views/MainWindow.Avalonia.cs`. Тесты: `Issue195WindowCornerClipTests`,
  `Issue195RdpRoundingTests`, `Issue126FrameCornerRadiusTests`.
  ([issue #195](https://github.com/sivatorov/Workspace1C/issues/195))
- **#203 «Недостаточно прав» (ПРО) — в окне «Роли и разграничение прав» добавлена справка.**
  **Причина.** Пользователю неясно, что «пользователь» — это учётная запись ОС, и как второй
  участник узнаёт о запросе 4-eyes. **Исправление.** В окне ПРО добавлен блок «Справка» (учётные
  записи ОС, назначение ролей и роль по умолчанию, принцип 4-eyes, где второй участник видит
  запрос — окно «Утилиты → Согласование операций…»); текст локализован `ProGov.Help.*` (RU/EN).
  Файлы ПРО: `RolesWindow.cs`, `RolesWindow.Avalonia.cs`, `GovernanceModule.cs`. Тесты ПРО:
  `GovernanceHelpTests`.
  ([issue #203](https://github.com/sivatorov/Workspace1C/issues/203))
- **Новость в Telegram (CI) — обрезка текста новости сделана UTF-8-безопасной, добавлена
  валидация кодировки.** **Причина.** Fallback обрезал заметки релиза по байтам и рвал
  многобайтовый символ UTF-8 (эмодзи/кириллица) на границе, из-за чего Telegram отвечал HTTP 400
  «strings must be encoded in UTF-8». **Исправление.** Текст новости читается и декодируется как
  UTF-8, обрезается по символам (лимит Telegram 4096), перед отправкой добавлена валидация
  кодировки. Файл: `.github/workflows/release.yml`.

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 — регрессия скругления углов окон (только нижние углы, единый радиус, прямые углы в развёрнутом окне) | да | да |
| #203 — справка в окне «Роли и разграничение прав» (ПРО) | да | да |
| Новость в Telegram (CI) — UTF-8-безопасная обрезка и валидация кодировки | да | да |

Исправления применяются единообразно на Windows (WPF) и Linux (Avalonia); изменения #203 лежат в
общем модуле ПРО `Workspace1C.Pro`.

### Ссылки

- Исправления: [issue #195](https://github.com/sivatorov/Workspace1C/issues/195),
  [issue #203](https://github.com/sivatorov/Workspace1C/issues/203).
- Релиз: [`v1.0.1.164`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.164)
  (публикуется отдельной задачей).

### Тесты

- `Issue195WindowCornerClipTests` — контейнер содержимого скругляет только нижние углы, единый
  радиус рамки/шапки/контейнера/клипа.
- `Issue195RdpRoundingTests` — скругление углов окон в RDP (фильтр `Issue195|Issue126`).
- `Issue126FrameCornerRadiusTests` — единый радиус рамки и содержимого окна.
- Тесты модуля ПРО `Workspace1C.Pro`: `GovernanceHelpTests` — справка в окне ролей (#203).
- Полный прогон Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia — фиксируются в
  задаче «е».

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Точные
размеры и SHA-256 для `v1.0.1.164` проставляет релизная сборка (задача «е»); ассеты GitHub
Release `v1.0.1.164` собирает CI по тегу, и они могут отличаться побайтово — ориентиром
служат опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | заполняется релизной сборкой | заполняется релизной сборкой | `FileVersion` = `1.0.1.164`, `--license-info --json` → `proModules=true` (`edition=pro`) |
| Linux x64 | `Workspace1C-linux-x64` | заполняется релизной сборкой | заполняется релизной сборкой | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.164` в метаданных сборки, модули ПРО вкомпилированы (`PRO_MODULES`: `Workspace1C.Pro`; `HasProModules=true`) |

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

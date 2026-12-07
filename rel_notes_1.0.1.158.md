## Workspace 1C 1.0.1.158

> **Версия: 1.0.1.158.** Дата выпуска: **7 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Issue **#195 не закрыт** — исправление ждёт подтверждения автора (7OH) после публикации
> релиза.
> Размеры и SHA-256 в разделе «Состав релиза» относятся к опубликованным ассетам релиза и
> обновляются релизной сборкой (задача T7); ассеты GitHub Release собирает CI по тегу, и они
> могут отличаться побайтово.

Релиз устраняет регрессию скругления углов окон, привнесённую заходом 1.0.1.156 (#195):
после него за круглой рамкой в четырёх углах появлялись «белый край» и цветная заливка «до
угла» — и на локальной машине, и на RDP. Правка действует одинаково для главного и дочерних
окон, на Windows (WPF) и Linux (Avalonia); Avalonia-код не менялся (там нет DWM).

### Исправлено

**#195 «Края окна 2» — устранена регрессия скругления: больше нет белого края рамки и цветной
заливки за рамкой до угла (Windows/WPF и Linux/Avalonia).**

- Замечание 7OH (последний комментарий автора): «рамка местами с белым краем и появилась
  заливка цветная за рамкой до угла» — стало хуже и на локальной машине, и на RDP.
- **Причина.** Заход 1.0.1.156 принудительно выключал системное скругление DWM
  (`DWMWCP_DONOTROUND`), **всегда** применял жёсткий регион HWND (`SetWindowRgn`) и делал фон
  окна прозрачным. Жёсткий GDI-регион резал сглаженную кромку (отсюда «белый край»), а
  отключённый backdrop и прозрачный фон поверх прямоугольного HWND давали «цветную заливку за
  рамкой до угла».
- **Исправление.** «Собственное скругление» теперь означает только случай, когда DWM окно
  реально **не** скругляет (Windows 10/RDP, выключенная композиция). На Windows 11 скругление
  и сглаживание отданы DWM; регион `SetWindowRgn` применяется, только когда DWM не скругляет.
  Удалены форсирующие предикаты `ShouldClipWindowRegionDespiteOsRounding` и
  `ShouldClipWindowRegionForOwnRounding`; добавлен предикат
  `WindowChromeHelper.IsDwmRoundingExpected`. Едино для главного и дочерних окон.
- Файлы: `Services/WindowSizeMath.cs`, `Services/WindowContentRoundingPolicy.cs`,
  `Services/SystemTitleBarCompositionPolicy.cs`, `Views/WindowChromeHelper.cs`,
  `Views/MainWindow.xaml.cs`.
- Тесты: `Issue195WindowCornerClipTests.cs` — 152/152 целевых зелёные; полный прогон
  9373 passed / 2 flaky вне темы; кросс-сборка Linux — ок.

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 скругление углов без белого края и заливки за рамкой | да | да |

### Ссылки на issues и релиз

- [#195 — Края окна 2](https://github.com/sivatorov/Workspace1C/issues/195)
- Релиз: [`v1.0.1.158`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.158) (публикуется отдельной задачей).

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Точные
размеры и SHA-256 для `v1.0.1.158` проставляет релизная сборка (задача T7); ассеты GitHub
Release `v1.0.1.158` собирает CI по тегу, и они могут отличаться побайтово — ориентиром
служат опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | обновляется релизной сборкой | обновляется релизной сборкой | `FileVersion` = `1.0.1.158`, `--license-info --json` → `proModules=true` |
| Linux x64 | `Workspace1C-linux-x64` | обновляется релизной сборкой | обновляется релизной сборкой | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.158` в метаданных сборки, `HasProModules=true` |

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

### Тесты

- Затронутые тесты: `Issue195WindowCornerClipTests`.
- Регрессии: `Issue126WindowRegionTests`, `Issue126FrameCornerRadiusTests`, `Issue185*`,
  `Issue198*` — зелёные.
- Полный прогон: Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia (`-p:ForceLinux=true`)
  — фиксируются в задаче T4.

### Что проверить

- **#195:** главное и дочерние окна скругляются одинаково; за круглой рамкой в четырёх углах
  нет белого края и цветной заливки; в развёрнутом окне углы прямые (WPF и Avalonia, локально
  и на RDP).

Issues **не закрываются автоматически** — автору (7OH) предлагается подтвердить исправление
на версии 1.0.1.158 и написать в issue.

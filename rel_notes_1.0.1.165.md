## Workspace 1C 1.0.1.165

> **Версия: 1.0.1.165.** Дата выпуска: **8 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» зафиксированы локальной релизной сборкой
> (подзадача C); ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово.

Релиз — доработка окна «Серверы 1С» по замечаниям issue #205: постоянные рамки списков,
оптимистичное удаление базы из списка и отражение удаления без полного перечитывания
`infobase summary list` из RAC. Мажор/минор/сборка версии не менялись.

### Исправлено

- **#205 «Попап при удалении базы из кластера» (пожелание 1) — постоянные рамки списков в окне
  «Серверы 1С».** **Причина.** Рамка списков отображалась только при блокирующем окне прогресса:
  цвет темы брался из ссылки на несуществующий ресурс `BorderBrush`, поэтому вне окна прогресса
  рамка пропадала. **Исправление.** Рамка цвета темы видна всегда; ссылка на несуществующий
  ресурс устранена. Windows (WPF) и Linux (Avalonia). Файлы: `Views/ServerMonitorWindow.xaml`,
  `Views/ServerMonitorWindow.Avalonia.cs`, `Themes/Controls.axaml`. Тесты:
  `Issue205DropProgressTests`.
  ([issue #205](https://github.com/sivatorov/Workspace1C/issues/205))
- **#205 «Попап при удалении базы из кластера» (пожелание 2) — база удаляется из списка
  оптимистично.** **Причина.** Список обновлялся уже после закрытия диалога прогресса, поэтому
  удалённая база продолжала отображаться в «Базы» до полного завершения операции.
  **Исправление.** Запись удаляется из списка оптимистично — база исчезает из «Базы» не позже
  закрытия окна прогресса. Файлы: `ViewModels/ServerMonitorViewModel.cs`,
  `Views/ServerMonitorWindow.xaml`. Тесты: `Issue205DropProgressTests`.
  ([issue #205](https://github.com/sivatorov/Workspace1C/issues/205))
- **#205 «Попап при удалении базы из кластера» (пожелание 3) — отражение удаления без полного
  перечитывания `infobase summary list` из RAC.** **Причина.** После удаления выполнялось полное
  перечитывание списка баз из RAC, что замедляло отражение результата. **Исправление.** Удаление
  отражается в списке без полного перечитывания `infobase summary list` из RAC. Файлы:
  `ViewModels/ServerMonitorViewModel.cs`. Тесты: `Issue205DropProgressTests`.
  ([issue #205](https://github.com/sivatorov/Workspace1C/issues/205))

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #205 (пожелание 1) — постоянные рамки списков в окне «Серверы 1С» | да | да |
| #205 (пожелание 2) — оптимистичное удаление базы из списка | да | да |
| #205 (пожелание 3) — отражение удаления без полного перечитывания RAC | да | да |

Исправления применяются единообразно на Windows (WPF) и Linux (Avalonia).

### Ссылки

- Исправления: [issue #205](https://github.com/sivatorov/Workspace1C/issues/205).
- Релиз: [`v1.0.1.165`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.165)
  (публикуется отдельной задачей).

### Тесты

- `Issue205DropProgressTests` — удаление базы из кластера: окно прогресса и оптимистичное
  удаление записи из списка (#205).
- `ServerMonitorViewModelTests` — модель окна «Серверы 1С»: списки, удаление базы, отсутствие
  полного перечитывания RAC.
- Полный прогон Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia — фиксируются в
  подзадаче C.

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Точные
размеры и SHA-256 для `v1.0.1.165` зафиксированы релизной сборкой (подзадача C); ассеты GitHub
Release `v1.0.1.165` собирает CI по тегу, и они могут отличаться побайтово — ориентиром
служат опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 86 103 578 байт | `81E6893B9058F3373CCA7BF96474A4B82AE1BC0BF729AD4DFB2B8715E48436DF` | `FileVersion` = `1.0.1.165`, `--license-info --json` → `proModules=true` (`edition=pro`) |
| Linux x64 | `Workspace1C-linux-x64` | 54 375 533 байт | `6AF2B18FC92BEC3B3B0A50104E679CF49E3507BC3A1283D70BBBC9789E44650C` | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.165` в метаданных сборки, модули ПРО вкомпилированы (`PRO_MODULES`: `Workspace1C.Pro`; `HasProModules=true`) |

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

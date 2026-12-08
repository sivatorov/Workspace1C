## Workspace 1C 1.0.1.168

> **Версия: 1.0.1.168.** Дата выпуска: **8 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» зафиксированы локальной релизной сборкой;
> ассеты GitHub Release собирает CI по тегу, и они могут отличаться
> побайтово — ориентиром служат локальные значения.

Релиз — два исправления: **#195** (скругления окон в удалённом сеансе, RDP) и **#203**
(окно «Роли и права» в ПРО — слияние перенесённых строк, отступы, отделение списков от
шапок). Мажор/минор/сборка версии не менялись.

### Исправлено

- **#195 «Края окна 2» (RDP) — в удалённом сеансе фон окна остаётся непрозрачным, поэтому
  «разные заливки» за скруглённой рамкой главного и дочерних окон больше не возникают.**
  **Причина.** При собственном скруглении (RDP/Windows 10) фон окна делался прозрачным
  (`Colors.Transparent`), а клиент удалённого рабочего стола не композитит прозрачные пиксели
  окна корректно — за скруглением появлялись «заливки» и «белый край». **Исправление.** Единая
  политика `WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent` получила параметр
  `remoteSession`: в RDP фон окна прозрачным НЕ делается — скругление даёт регион HWND, а
  непрозрачный фон совпадает с подложкой (так устроено окно обновления, в котором артефакта
  нет). Локально (Windows 11) поведение прежнее. Windows (WPF) и Linux (Avalonia). Файлы:
  `Services/WindowContentRoundingPolicy.cs`, `Views/WindowChromeHelper.cs`,
  `Views/MainWindow.Avalonia.cs`, `Views/ModalWindowBase.cs`. Тесты: `Issue195RdpRoundingTests`,
  `Issue126WindowRegionTests`.
  ([issue #195](https://github.com/sivatorov/Workspace1C/issues/195))
- **#203 «Недостаточно прав» (ПРО) — устранено слияние перенесённых строк матрицы прав и
  секции сопоставлений в окне «Роли и права»; увеличен отступ между группами; списки
  отделены от шапок.** **Причина.** При узком окне сгруппированные элементы переносились на
  вторую строку, и между перенесёнными строками внутри группы не было вертикального зазора —
  строки матрицы прав и секции сопоставлений сливались (`GroupSpacing` задавал отступ только
  между группами, а не внутри панели). **Исправление.** Введена константа
  `GovernanceHelpLayout.LineSpacing` и функция-политика `EnsureLineGap`; в обеих реализациях
  окна ролей вертикальный зазор применён ко всем детям каждой панели `Wrap` (перенесённые
  строки больше не сливаются); `GroupSpacing` поднят до 12; списки ролей и сопоставлений
  отделены от своих шапок верхним отступом. Логику справки не меняли. Windows (WPF) и
  Linux (Avalonia). Файлы ПРО: `GovernanceHelpLayout.cs`, `RolesWindow.cs`,
  `RolesWindow.Avalonia.cs`. Тесты ПРО: `GovernanceHelpTests`, `GovernanceSelfElevationTests`.
  ([issue #203](https://github.com/sivatorov/Workspace1C/issues/203))

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 — непрозрачный фон окна в удалённом сеансе (RDP), «заливки» за скруглением | да | да |
| #203 — вертикальный зазор между перенесёнными строками, отступ между группами, отделение списков от шапок (ПРО) | да | да |

Исправления применяются единообразно на Windows (WPF) и Linux (Avalonia).

### Ссылки

- Исправление: [issue #195](https://github.com/sivatorov/Workspace1C/issues/195).
- Исправление: [issue #203](https://github.com/sivatorov/Workspace1C/issues/203).
- Релиз: [`v1.0.1.168`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.168)
  (публикуется отдельной задачей).

### Тесты

- `Issue195RdpRoundingTests` — в удалённом сеансе фон окна не делается прозрачным
  (`ShouldWindowBackgroundBeTransparent(..., remoteSession: true)` = false), локально —
  прежнее поведение; source-guard на передачу детектора RDP во все ветки (#195).
- `Issue126WindowRegionTests` — перенос подложки темы на контейнер содержимого с учётом
  удалённого сеанса (#195/#126).
- `GovernanceHelpTests`, `GovernanceSelfElevationTests` — вертикальный зазор между
  перенесёнными строками (`LineSpacing`/`EnsureLineGap`), отступ между группами
  (`GroupSpacing`) и отделение списков от шапок (#203, ПРО).
- Целевой прогон `Issue195*` + `Issue126*` — 208 passed / 0 failed; полный прогон
  Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia — фиксируются в журнале прогресса.

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Размеры и
SHA-256 для `v1.0.1.168` зафиксированы локальной релизной сборкой; ассеты GitHub
Release `v1.0.1.168` собирает CI по тегу, и они могут отличаться побайтово — ориентиром
служат локальные значения.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 86 118 289 байт | `1FE5A3014880889BB2058E573D38ED0FACC30BF476E693A64AA03C8BA6AC6583` | `FileVersion` = `1.0.1.168`, `--license-info --json` → `proModules=true` (`edition=pro`) |
| Linux x64 | `Workspace1C-linux-x64` | 54 384 365 байт | `9C470C88C958072EB7E774647971BB0EFF26A82F5EA1765B7D8084EBFC71868A` | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.168` в метаданных сборки, модули ПРО вкомпилированы (`PRO_MODULES`: `Workspace1C.Pro`; `HasProModules=true`) |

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

## Workspace 1C 1.0.1.166

> **Версия: 1.0.1.166.** Дата выпуска: **8 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» зафиксированы локальной релизной сборкой;
> ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово — ориентиром
> служат локальные значения.

Релиз — исправление issue #195 (надёжная рамка/скругление окон в RDP на Windows и Linux) и
issue #203 (справка в «(?)», запрет самоповышения роли и пояснение модели ролей при
распределённых машинах, ПРО). Мажор/минор/сборка версии не менялись.

### Исправлено

- **#195 «Края окна 2» (RDP) — устранены чёрная заливка за границей главного окна, лишнее
  скругление внизу заголовка и белая заливка подчинённых окон.** **Причина.** Радиус рамки,
  шапки, содержимого, скруглённого клипа и региона HWND расходился; клип внешнего слоя
  скруглял все четыре угла, из-за чего в нижней части заголовка появлялся лишний радиус; в
  удалённом сеансе (RDP) шапка брала системный радиус DWM (8) вместо собственного.
  **Исправление.** Единый радиус рамки/шапки/содержимого/клипа/региона; corner-aware клип
  (шапка скругляет только верхние углы, содержимое — только нижние, внешний слой — все
  четыре); системный радиус DWM (8) больше не используется в шапке. Windows (WPF) и Linux
  (Avalonia). Файлы: `Views/WindowChromeHelper.cs`,
  `Services/WindowContentRoundingPolicy.cs`. Тесты: `Issue195RdpRoundingTests`,
  `Issue195WindowCornerClipTests`, `Issue126FrameCornerRadiusTests`.
  ([issue #195](https://github.com/sivatorov/Workspace1C/issues/195))
- **#203 «Недостаточно прав» (ПРО) — справка окна «Роли и права» спрятана в кнопку «(?)»,
  добавлен запрет самоповышения роли и пояснена модель ролей при распределённых машинах.**
  **Причина.** Постоянный блок справки занимал много места; окно ролей можно было открыть и
  сохранить без права «Управление ролями» (самоповышение); оставался неясным принцип
  взаимодействия ролей при работе на разных машинах и базах в сетевой папке.
  **Исправление.** Справка вынесена в компактную кнопку «(?)» в шапке окна; при открытии и
  сохранении окна ролей проверяется право `ManageRoles` (без него изменения не сохраняются);
  пояснена модель ролей — общий сетевой каталог профиля (единая настройка) либо локальные
  профили, роль по умолчанию и 4-eyes. Ключи `ProGov.Help.*` (RU/EN) сохранены. Файлы ПРО:
  `GovernanceModule.cs`, `RolesViewModel.cs`, `RolePermissionEngine.cs`, `RolesWindow.cs`,
  `RolesWindow.Avalonia.cs`. Тесты ПРО: `GovernanceHelpTests`, `GovernanceSelfElevationTests`.
  ([issue #203](https://github.com/sivatorov/Workspace1C/issues/203))

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 — рамка/скругление окон в RDP (главное и подчинённые окна) | да | да |
| #203 — справка «(?)», запрет самоповышения роли, модель ролей (ПРО) | да | да |

Исправления применяются единообразно на Windows (WPF) и Linux (Avalonia).

### Ссылки

- Исправления: [issue #195](https://github.com/sivatorov/Workspace1C/issues/195),
  [issue #203](https://github.com/sivatorov/Workspace1C/issues/203).
- Релиз: [`v1.0.1.166`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.166)
  (публикуется отдельной задачей).

### Тесты

- `Issue195RdpRoundingTests`, `Issue195WindowCornerClipTests`, `Issue126FrameCornerRadiusTests` —
  рамка/скругление окон в RDP: единый радиус, corner-aware клип, отсутствие системного
  радиуса DWM в шапке (#195). Полный прогон `dotnet test` — 9511 пройдено, 0 не пройдено.
- `GovernanceHelpTests`, `GovernanceSelfElevationTests` — справка «(?)» и запрет самоповышения
  роли (#203, ПРО). Тесты ПРО — 280/280.
- Полный прогон Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia — фиксируются в
  подзадаче C.

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Размеры и
SHA-256 для `v1.0.1.166` зафиксированы локальной релизной сборкой; ассеты GitHub Release
`v1.0.1.166` собирает CI по тегу, и они могут отличаться побайтово — ориентиром служат
локальные значения.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 86 110 990 байт | `53D2589E09D53D88891E0FC6C9EB9F672684FC7211AE4CF65C2AEF5DD60F435E` | `FileVersion` = `1.0.1.166`, `--license-info --json` → `proModules=true` (`edition=pro`) |
| Linux x64 | `Workspace1C-linux-x64` | 54 380 845 байт | `5D27E880AC6039A60B23CF2E89DA45EF0A12BE3ECEB5ECD2898700FCBC862B90` | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.166` в метаданных сборки, модули ПРО вкомпилированы (`PRO_MODULES`: `Workspace1C.Pro`; `HasProModules=true`) |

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

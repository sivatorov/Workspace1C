## Workspace 1C 1.0.1.167

> **Версия: 1.0.1.167.** Дата выпуска: **8 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» зафиксированы локальной релизной сборкой;
> ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово — ориентиром
> служат локальные значения.

Релиз — исправление issue #195 (единый радиус скругления окна обновления и диалога сообщений
в RDP на Windows и Linux) и issue #203 (круглая иконка «?» с подписью «Описание механизма»,
широкая подсказка и отступы между группами в окне «Роли и права», ПРО).
Мажор/минор/сборка версии не менялись.

### Исправлено

- **#195 «Края окна 2» (RDP) — окно обновления и диалог сообщений приведены к единому
  радиусу скругления (10); снят жёстко зашитый радиус 12.** **Причина.** Радиус окна
  обновления (жёстко зашитый `CornerRadius="12"`) отличался от радиуса главного и
  подчинённых окон (10), а у диалога сообщений оставался собственный радиус.
  **Исправление.** Введён общий ресурс `WindowContentCornerRadius` = 10 в `App.xaml`;
  главное окно, дочерние окна и окно обновления используют один радиус и единый механизм
  скругления. Windows (WPF) и Linux (Avalonia). Файлы: `Views/WindowChromeHelper.cs`,
  `Services/UpdateAvailableWindow.xaml`, `Services/MaterialMessageWindow.xaml`, `App.xaml`,
  `Services/WindowContentRoundingPolicy.cs`. Тесты: `Issue195RdpRoundingTests`,
  `Issue195WindowCornerClipTests`, `Issue126FrameCornerRadiusTests`.
  ([issue #195](https://github.com/sivatorov/Workspace1C/issues/195))
- **#203 «Недостаточно прав» (ПРО) — справка окна «Роли и права» оформлена круглой иконкой
  «?» с подписью «Описание механизма», подсказка стала шире, добавлены отступы между
  группами элементов.** **Причина.** Справка была прямоугольной кнопкой; подсказка была
  слишком узкой и обрезала текст; сгруппированные элементы окна сливались в кучу.
  **Исправление.** Справка — круглая иконка «?» с подписью «Описание механизма»; подсказка
  сделана шире (текст не обрезается и переносится); добавлены отступы между группами
  элементов окна. Файлы ПРО: `GovernanceHelpLayout.cs` (новый), `RolesWindow.cs`,
  `RolesWindow.Avalonia.cs`, `GovernanceModule.cs`. Тесты ПРО: `GovernanceHelpTests`,
  `GovernanceSelfElevationTests`.
  ([issue #203](https://github.com/sivatorov/Workspace1C/issues/203))

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 — единый радиус окна обновления и диалога сообщений (RDP) | да | да |
| #203 — круглая «?» с подписью, широкая подсказка, отступы (ПРО) | да | да |

Исправления применяются единообразно на Windows (WPF) и Linux (Avalonia).

### Ссылки

- Исправления: [issue #195](https://github.com/sivatorov/Workspace1C/issues/195),
  [issue #203](https://github.com/sivatorov/Workspace1C/issues/203).
- Релиз: [`v1.0.1.167`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.167)
  (публикуется отдельной задачей).

### Тесты

- `Issue195RdpRoundingTests`, `Issue195WindowCornerClipTests`, `Issue126FrameCornerRadiusTests` —
  единый радиус скругления главного окна, дочерних окон и окна обновления, corner-aware
  клип, отсутствие жёстко зашитого радиуса 12 (#195). Полный прогон `dotnet test` — результат
  фиксируется в подзадаче C.
- `GovernanceHelpTests`, `GovernanceSelfElevationTests` — круглая иконка «?» с подписью,
  широкая подсказка и отступы (#203, ПРО). Результат прогона тестов ПРО — фиксируется в
  подзадаче C.
- Полный прогон Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia — фиксируются в
  подзадаче C.

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Размеры и
SHA-256 для `v1.0.1.167` зафиксированы локальной релизной сборкой; ассеты GitHub Release
`v1.0.1.167` собирает CI по тегу, и они могут отличаться побайтово — ориентиром служат
локальные значения.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 86 116 236 байт | `152BBAAB428F4954796C2889764C89C7E0762923D307D32F61B8F68F5E0410C5` | `FileVersion` = `1.0.1.167`, `--license-info --json` → `proModules=true` (`edition=pro`) |
| Linux x64 | `Workspace1C-linux-x64` | 54 382 637 байт | `755C6E72607CD19857963E3AF3C2D56BBBDCFF3F67A58A496D1BD99E09923BAD` | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.167` в метаданных сборки, модули ПРО вкомпилированы (`PRO_MODULES`: `Workspace1C.Pro`; `HasProModules=true`) |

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

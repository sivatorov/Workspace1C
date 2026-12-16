# Workspace 1C 1.0.2.18

Версия **1.0.2.18** (Windows/WPF и Linux/Avalonia). Исправляющий выпуск цикла сопровождения.

## Исправлено

### #216 «Запуск и перезапуск» — свёртывание в трей только по ключу запуска

Раньше настройка «Сворачивать после запуска» действовала на **любой** запуск: при ручном старте
(клик по ярлыку) и при ручном применении обновления окно сразу уходило в трей, что было неудобно.
Теперь свёртывание при старте определяется **ключом командной строки** `--startup-minimized`
(алиасы `--minimized`, `--tray`):

- при включённой галочке «Сворачивать после запуска» запись автозапуска ОС содержит этот ключ —
  запуск из автозапуска сворачивается в трей;
- ручной запуск без ключа окно **не прячет** (в т.ч. ручное применение обновления);
- при смене галочки запись автозапуска перерегистрируется; старые записи без ключа мигрируются
  при первом старте;
- перезапуск после обновления передаёт ключ только если исходный запуск был с ним.

Windows (реестр `HKCU\...\Run`) и Linux (`~/.config/autostart/*.desktop`).

Файлы: `Services/StartupLaunchContext.cs` (новый), `Services/AutoStartCommandLine.cs` (новый),
`Services/IAutoStartService.cs`, `Services/AutoStartService.cs`, `Services/AutoStartService.Avalonia.cs`,
`Services/UpdateRestartScriptBuilder.cs`, `Services/UpdateService.cs`, `Services/UpdateService.Avalonia.cs`,
`ViewModels/MainViewModel.AutoStart.cs`, `ViewModels/MainViewModel.Avalonia.AutoStart.cs`,
`Views/MainWindow.Tray.cs`, `Views/MainWindow.Avalonia.Tray.cs`, `Views/MainWindow.xaml.cs`,
`Views/MainWindow.Avalonia.Events.cs`, `Program.cs`, `Localization/Languages/ru.json`,
`Localization/Languages/en.json`.

### #214 «Окно „Лицензия“» — аккуратная компоновка при минимальном размере

При уменьшении окна лицензии содержимое выглядело неаккуратно, а кнопка «Закрыть» уезжала в самый
низ. Теперь ряд кнопок вынесен в **фиксированный футер** вне области прокрутки: «Активировать»,
«Удалить ключ» и «Закрыть» находятся в одном ряду и **всегда видны** при любом размере окна. Блок
«Функции ПРО» сделан **сворачиваемым** и по умолчанию свёрнут — при минимальном размере содержимое
остаётся компактным.

Файлы: `Views/LicenseWindow.cs`, `Views/LicenseWindow.Avalonia.cs`.

## Версия

- `Workspace1C/Workspace1C/Workspace1C.csproj`: `<Version>` / `<AssemblyVersion>` / `<FileVersion>` /
  `<InformationalVersion>` = `1.0.2.18`.
- Правило нумерации: плановое увеличение `BUILD 17 → 18`; `BUILD = 18 ∈ [1..99]` (автокоррекция
  по п.9.2 не требуется).

## Проверки

- Сборка Windows (WPF) и Linux (Avalonia): 0 ошибок.
- Тесты `Workspace1C.Tests`: полный прогон — все зелёные (см. [`RELEASE_PROGRESS.md`](RELEASE_PROGRESS.md)).
- Ассеты GitHub Release собирает CI по тегу ([`.github/workflows/release.yml`](.github/workflows/release.yml))
  и они могут отличаться от локальных побайтово.

## Платформы

- Windows 10/11 x64 (WPF, .NET 10)
- Linux x64 (Avalonia 11, .NET 10)

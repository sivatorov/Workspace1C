# Workspace 1C 1.0.1.170

Версия **1.0.1.170** (Windows/WPF и Linux/Avalonia).

## Исправлено

### #195 «Края окна 2» — единый механизм отрисовки скруглений окон (главное окно + диалоги)

Устранены регрессы 1.0.1.169: **чёрная заливка** за главным окном, **лишнее скругление внизу
заголовка** главного окна и **заливка за скруглением** у подчинённых (дочерних) окон. Причина —
главное окно и диалоги рисовали скругление **разными путями** (у диалогов — контейнер
содержимого через `WindowChromeHelper`, у главного окна — дублирующая логика в
`MainWindow.xaml.cs`), а единая политика `WindowContentRoundingPolicy.ShouldWindowBackgroundBeTransparent`
перестала учитывать среду (`remoteSession`) и возвращала «прозрачно всегда, пока radius > 0»;
в RDP/системной рамке прозрачные пиксели окна не композитятся — за скруглением появлялась
заливка. Теперь главное окно и диалоги используют **один путь** скругления и единую политику:
шапка клипуется только по верхним углам, содержимое — только по нижним, внешний слой — по
контуру рамки. Windows (WPF) и Linux (Avalonia).

Файлы: `Services/WindowContentRoundingPolicy.cs`, `Views/WindowChromeHelper.cs`,
`Views/MainWindow.xaml`, `Views/MainWindow.xaml.cs`, `Views/MainWindow.Avalonia.cs`,
`Views/ModalWindowBase.cs`.

### #206 «Заливка поплыла» — при изменении размера окна подложка за скруглением больше не «скачет»

Регион окна (`SetWindowRgn`) задаётся в координатах HWND и должен пересоздаваться в тот же
момент, что и изменение размера. Обработчик `WM_SIZE` лишь **планировал** пересчёт через
`Dispatcher.BeginInvoke` (даже на `DispatcherPriority.Render`): в модальном цикле ресайза
между `WM_SIZE` и отложенным действием накапливалась задержка — регион «отставал» от
фактического размера окна, и подложка то искажалась, то растягивалась до края (в RDP особенно
заметно). Теперь пересчёт региона выполняется **синхронно** прямо в WndProc (`WM_SIZE`);
добавлены обработчики `WM_ENTERSIZEMOVE` (пересчёт без перерисовки) и `WM_EXITSIZEMOVE`
(финальный пересчёт с перерисовкой); диаметр скругления — единый. Windows (WPF); в Avalonia
скруглённый клип пересчитывается на изменении размера.

Файл: `Views/WindowChromeHelper.cs`.

### #203 «Недостаточно прав» (ПРО) — уменьшены вертикальные отступы в окне «Роли и права»

Устранено удвоение вертикального зазора: `LineSpacing` применялся и к верхнему, и к нижнему
`Margin` каждого ребёнка `Wrap` (двойной зазор 8+8=16 между перенесёнными строками), а
`GroupSpacing` = 14 добавлялся на каждую группу. Уменьшены `GroupSpacing` (14 → 8) и
`LineSpacing` (8 → 4); зазор теперь поднимается только по верхнему `Margin`; высота списков
ролей/сопоставлений уменьшена (130 → 96). Таблица сопоставления и кнопки под ней помещаются
**без прокрутки** при дефолтном размере окна; `ScrollViewer` оставлен страховкой для
уменьшенного окна. Windows (WPF) и Linux (Avalonia).

Файлы ПРО: `GovernanceHelpLayout.cs`, `RolesWindow.cs`, `RolesWindow.Avalonia.cs`.

## Добавлено

### #207 «Кнопка Очистить в поле поиска по настройкам» — добавлена кнопка «✕»

В поле поиска по настройкам (issue #201) добавлена кнопка очистки «✕» (видна только при
непустом тексте): по нажатию текст очищается, фокус возвращается в поле, попап результатов
закрывается. Добавлен ключ локализации `Settings.Search.Clear` (RU «Очистить поиск»,
EN «Clear search»). Windows (WPF) и Linux (Avalonia).

Файлы: `Views/SettingsWindow.xaml`, `Views/SettingsWindow.Search.cs`,
`Views/SettingsWindow.Avalonia.Search.cs`, `Localization/Languages/ru.json`,
`Localization/Languages/en.json`.

## Проверки

- Сборка Windows (WPF) и Linux (Avalonia): 0 ошибок.
- Тесты основного проекта (`Workspace1C.Tests`) и ПРО (`Workspace1C.Pro.Tests`): результаты — в
  журнале [`RELEASE_PROGRESS.md`](RELEASE_PROGRESS.md).
- Релизные сборки self-contained single-file для версии **1.0.1.170** собраны локально и
  проверены (см. [`RELEASE_PROGRESS.md`](RELEASE_PROGRESS.md), этапы 11–12):
  - Windows `Workspace1C.exe` — `FileVersion` = `1.0.1.170`, 86 122 035 байт, SHA-256
    `D46DAAD01D18D0C95AE0B308B15E1908370C484E49D06118AC9DBFD7EF589550`,
    smoke `--license-info --json` → `proModules=true`;
  - Linux `Workspace1C-linux-x64` — ELF x86-64, строка версии `1.0.1.170`, 54 387 501 байт,
    SHA-256 `EA101B7353DD8CC1C65BFDD30251FCDB0C4A74C5C93907EC408783DB56489E96`.
- Локальные хэши — для проверки перед выпуском; ассеты GitHub Release пересобирает CI по тегу
  ([`.github/workflows/release.yml`](.github/workflows/release.yml)) и они могут отличаться
  побайтово.

## Платформы

- Windows 10/11 x64 (WPF, .NET 10)
- Linux x64 (Avalonia 11, .NET 10)

## Релиз

Готовится релиз **1.0.1.170**:
https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.170

> Визуальная приёмка скруглений/заливки в RDP (#195, #206) и раскладки окна «Роли и права»
> (#203) — за репортёрами; Issues не закрываются до подтверждения.

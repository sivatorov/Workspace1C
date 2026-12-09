# Workspace 1C 1.0.2.3

Версия **1.0.2.3** (Windows/WPF и Linux/Avalonia).

> **Релиз цикла 1.0.2.3.** Единый механизм DWM-backdrop/скругления/региона для Issues
> **#195** и **#206**: введена единая политика режима окна `WindowBackdropMode`, фон окна WPF
> сделан **непрозрачным**, регион пересоздаётся с перерисовкой при ресайзе. Версия поднимается
> планово `1.0.2.2 → 1.0.2.3` (`BUILD 2 → 3`, компонента PATCH не меняется).

## Исправлено

### #195 «Края окна 2» — устранены дефекты H1/H2/H3 единой моделью скругления и фона

Окно одновременно управлялось несколькими «авторитетами» скругления/фона (DWM, WPF-клип,
регион HWND), переключаемыми **неатомарно**, а фон окна WPF делался **прозрачным**
(`Window.Background = Transparent`) при `AllowsTransparency == false` (окно не многослойное) —
там, где композитор не гарантирует прозрачность, непрокрашенный угол показывался как заливка.
Отсюда: **H1** — заливка в верхних углах главного окна, исчезавшая после перемещения;
**H2** — лишнее скругление внизу заголовка (рассинхрон `CornerRadius` и `Clip` внешнего слоя);
**H3** — заливка у дочерних окон. Теперь фон окна **непрозрачный**, режим окна применяется из
одной точки, а `CornerRadius` и `Clip` слоя задаются вместе единым помощником. Windows (WPF) и
Linux (Avalonia).

Файлы: `Services/WindowBackdropModePolicy.cs` (новый), `Services/WindowContentRoundingPolicy.cs`,
`Views/WindowChromeHelper.cs`, `Views/MainWindow.xaml.cs`, `Views/MainWindow.Avalonia.cs`,
`Views/ModalWindowBase.cs`.

### #206 «Заливка поплыла» — регион окна пересоздаётся с перерисовкой при ресайзе

При изменении размера окна регион либо не пересоздавался (локально — доверяли DWM), либо
создавался с `bRedraw = false` (в RDP) — без перерисовки оставались устаревшие пиксели, и
подложка за скруглением «скакала». Теперь `WM_SIZE` пересоздаёт регион **с перерисовкой**
(`redraw: true`); путь единый локально и в удалённом сеансе. Windows (WPF); в Avalonia
скруглённый клип пересчитывается на изменении размера.

Файл: `Views/WindowChromeHelper.cs`.

## Добавлено

### Единая политика режима окна `WindowBackdropMode`

Новый `Services/WindowBackdropModePolicy.cs`
(`WindowBackdropMode` = `DwmRounded` / `OwnRounded` / `Square` + `Resolve`; входы — только
логические флаги) и флаг `compositorGuaranteesTransparency` в `WindowContentRoundingPolicy`.
Единая точка применения режима `WindowChromeHelper.ApplyBackdropMode(window)`; единый помощник
`WindowChromeHelper.ApplyLayerRounding(element, radius, corners)` (CornerRadius и Clip вместе).
Паритет Avalonia (главное окно и диалоги) через ту же политику.

## Важно для пользователей

- **На локальной Windows 11 фон окна теперь непрозрачный — acrylic-размытие сквозь окно
  утрачивается.** Это **осознанный размен**: непрозрачный фон устраняет класс дефектов
  «непрокрашенный угол = заливка» (H1/H3) и обеспечивает корректное скругление углов.

## Версия

- `Workspace1C/Workspace1C/Workspace1C.csproj`: `<Version>` / `<AssemblyVersion>` /
  `<FileVersion>` / `<InformationalVersion>` — плановое поднятие `1.0.2.2 → 1.0.2.3`
  (выполняется один раз на ЭТАПЕ 10).
- Правило нумерации: `BUILD = 3 ∈ [1..99]`.

## Проверки

- Сборка Windows (WPF) и Linux (Avalonia): 0 ошибок.
- Тесты: `Workspace1C.Tests` — 9598 пройдено, 0 падений, 0 пропущено; целевые фильтры
  `Issue195*` / `Issue206*` / `Issue126*` / `Issue185*` — 281 пройдено, 0 падений.
- Локальные хэши релизных сборок — для проверки перед выпуском; ассеты GitHub Release
  пересобирает CI по тегу
  ([`.github/workflows/release.yml`](.github/workflows/release.yml)) и они могут отличаться
  побайтово.

## Платформы

- Windows 10/11 x64 (WPF, .NET 10)
- Linux x64 (Avalonia 11, .NET 10)

## Релиз

Готовится релиз **1.0.2.3**:
https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.3

> Визуальная приёмка скруглений/заливки (H1/H2/H3) и ресайза (#195, #206) на реальном
> RDP/локальном сеансе — за репортёром; Issues не закрываются до подтверждения.

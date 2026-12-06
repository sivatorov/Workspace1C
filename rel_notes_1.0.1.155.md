## Workspace 1C 1.0.1.155

> **Версия: 1.0.1.155.** Дата выпуска: **5 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Issues **#200 и #201 не закрыты** — исправления ждут подтверждения автора (7OH)
> после публикации релиза.
> Размеры и SHA-256 в разделе «Состав релиза» — по локальной релизной сборке `v1.0.1.155`
> (задача T6); ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово.

Релиз закрывает две issue третьего цикла: аккуратный индикатор работы со службами в трее
(#200) и полный путь настройки с корректной навигацией в поиске по настройкам (#201).
Все правки действуют на Windows (WPF) и Linux (Avalonia); общая логика вынесена в
платформенно-независимые сервисы.

### Исправлено

**1. #200 «Индикация работы со службами» — индикатор в трее стал аккуратным
(Windows/WPF и Linux/Avalonia).**

- Замечание 7OH: индикатор обработки команды по службам (правый нижний квадратик иконки)
  выглядел топорно — был похож на иконку только по цвету, форма задевала лишние пиксели
  чёрной рамки (слева и сверху), не было сглаживания по краю.
- **Исправление.** Индикатор теперь — **скруглённый** квадрат в стиле иконки
  (радиус ≈0.30 стороны), рисуется **вторым проходом** с антиалиасингом
  (`SmoothingMode.AntiAlias` в WPF; Skia сглаживает по умолчанию в Avalonia) и с внутренним
  отступом от чёрной рамки ячейки (`RightBottomCellRect`/`RightBottomSquare`), поэтому больше
  не задевает зазор между квадратиками. Акцентный цвет выровнен по заливке левого верхнего
  квадратика `app.ico` — `#FBBF24` (amber-400, середина градиента). Одинаково WPF и Avalonia.
  Логика состояния/счётчика и кэш композитов Idle/Busy не менялись.
- Файлы: чистый `Services/TrayServiceActivityIcon.cs` (геометрия и состояние) и платформенные
  композиты `Services/TrayServiceActivityIcon.Windows.cs` (WPF) и
  `Services/TrayServiceActivityIcon.Avalonia.cs` (Avalonia).
- Тесты: расширен `Issue200TrayServiceActivityTests` (скругление углов, зазор до рамки,
  антиалиасинг, source-гварды WPF/Avalonia). Windows и Linux.

**2. #201 «Поиск по настройкам» — в подсказке виден ПОЛНЫЙ путь настройки, а выбор ведёт
ровно в нужную вкладку (Windows/WPF и Linux/Avalonia).**

- Замечание 7OH: при вводе «Каталог» подсказка была непонятна — показывался только уровень
  под-вкладки («Каталоги шаблонов») без левой вкладки, а после выбора пользователь попадал
  «совсем в другую вкладку».
- **Исправление.** Модель цели навигации (`SettingsSearchTarget`) описывает полный путь из
  до трёх уровней — **левая вкладка → под-вкладка → вложенная под-вкладка** (например,
  `BehaviorSubTabs` внутри «Поведение и язык»), а чистая функция
  `SettingsSearchIndex.BuildPath`/`PathOf` склеивает локализованные заголовки через
  разделитель `" — "` (`Базы — Каталоги шаблонов`,
  `Настройки — Поведение и язык — Запуск и трей`, `Темы`). В результатах первая строка —
  заголовок настройки, вторая — полный путь (новое свойство `SettingsSearchResult.Path`;
  `Section` оставлен совместимым алиасом). Карта `Targets` пересобрана под фактическую
  раскладку после 1.0.1.153/154: записи `AutoStartCheck`, `MinimizeOnStartupCheck`,
  `ScreenshotDirectoryBox`, `AllowMultipleInstancesCheck`, `ShowTrayIconCheck`,
  `CloseToTrayCheck`, `EscapeToTrayCheck` перепривязаны к вложенной вкладке «Запуск и трей»,
  настройки обновлений/темы/уведомлений/раскладки — к «Поведение приложения», «Язык» —
  к «Поведение и язык». Навигация стала трёхуровневой: WPF (`SettingsWindow.Search.cs`,
  `x:Name="BehaviorSubTabs"`) и Avalonia (`_behaviorSubTabs`, `ResolveNestedSubTab`) выбирают
  вложенную под-вкладку и фокусируют целевой контрол.
- Файлы: `Services/SettingsSearchIndex.cs` (модель, каталог и `BuildPath`),
  `Views/SettingsWindow.xaml` (+`SettingsWindow.Search.cs`) и
  `Views/SettingsWindow.Avalonia.cs` (+`SettingsWindow.Avalonia.Search.cs`). Новые ключи
  локализации не требуются — заголовки всех уровней уже есть в RU/EN.
- Тесты: расширены `Issue201SettingsSearchTests` и `Issue201SettingsSearchUiTests`
  (полный путь RU/EN, вложенный уровень, навигация на 3 уровня WPF/Avalonia). Windows и Linux.

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #200 скруглённый сглаженный индикатор служб без захода на рамку | да | да |
| #201 полный путь настройки в подсказке | да | да |
| #201 навигация на 3 уровня (вложенная под-вкладка) | да | да |

### Ссылки на issues и релиз

- [#200 — Индикация работы со службами](https://github.com/sivatorov/Workspace1C/issues/200)
- [#201 — Поиск по настройкам](https://github.com/sivatorov/Workspace1C/issues/201)
- Релиз: [`v1.0.1.155`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.155) (публикуется отдельной задачей).

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Размеры и
SHA-256 ниже — по локальной релизной сборке `v1.0.1.155` (задача T6). Ассеты GitHub Release
`v1.0.1.155` собирает CI по тегу, и они могут отличаться побайтово; ориентиром служат
опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 81.81 МБ (85 788 699 байт) | `4aa288414f9dd480bcc8a094e48be866a5f471dad71819212fb3fee3dd06518d` | `FileVersion` = `1.0.1.155`, `--license-info --json` → `proModules=true` |
| Linux x64 | `Workspace1C-linux-x64` | 51.56 МБ (54 063 469 байт) | `60b8cb4e736b131a1e2f0007f66ca101326adff16a86029e96761e670dd39da5` | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.155` в метаданных сборки, `HasProModules=true` |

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

- Затронутые тесты: `Issue200TrayServiceActivityTests`, `Issue201SettingsSearchTests`,
  `Issue201SettingsSearchUiTests`.
- Регрессии: `Issue198TrayMenuCleanupTests`, `Issue198SettingsRelocationTests`,
  `Issue198StartupOptionsTests`, `Issue195WindowCornerClipTests` — зелёные.
- Полный прогон: Windows/WPF `dotnet test` и сборка/тесты Linux/Avalonia
  (`-p:ForceLinux=true`) — фиксируются в задаче T3.

### Что проверить

- **#200:** при запуске/остановке/паузе/перезапуске службы (или группы, или «Все сервисы») в
  иконке трея закрашивается правый нижний квадратик — скруглённый, со сглаженными краями и с
  зазором до чёрной рамки; по завершении возвращается обычная иконка (WPF и Avalonia).
- **#201:** при вводе, например, «Каталог» в результатах поиска вторая строка — полный путь
  (`Базы — Каталоги шаблонов`), а выбор переключает ровно нужную верхнюю, под- и вложенную
  вкладку и фокусирует контрол (RU/EN, WPF и Avalonia).

Issues **не закрываются автоматически** — автору (7OH) предлагается подтвердить исправления
на версии 1.0.1.155 и написать в соответствующем issue.

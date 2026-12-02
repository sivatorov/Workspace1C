# T1 — Тщательный аудит (релиз 1.0.1.143)

Дата (UTC): 2026-12-02
Область: модальные окна (размеры) + доступность контролов правой панели при выбранной группе.

## 1. Кнопки правой панели: зависимость от выбора базы

`IsInfobaseSelected` = `SelectedInfobase is not null` (`MainViewModel.Display.cs:470`).
При выборе **группы** (или пустоты) → `false`.

| Контрол | WPF | Avalonia | Требует выбранной базы? | Вердикт |
|---|---|---|---|---|
| «1С:Предприятие» (запуск) | `IsEnabled="{Binding IsInfobaseSelected}"` (`MainWindow.xaml:3197`) | `BindActionAvailability` (`Tree.cs:2669`) | Да (запуск конкретной базы) | Корректно |
| «Конфигуратор» | `IsEnabled="{Binding IsInfobaseSelected}"` (`MainWindow.xaml:3313`) | `IsEnabled ← IsInfobaseSelected` (`Tree.cs:2660`) | Да | Корректно |
| Стрелка «Дополнительно» | — | `BindActionAvailability` (`Tree.cs:2716`) | Да (меню запуска базы) | Корректно |
| **«Перейти по ссылке»** | `IsEnabled="{Binding IsInfobaseSelected}"` (`MainWindow.xaml:3717`) + триггер `IsEnabled=False` (`3733-3737`) | `BindActionAvailability(byLinkButton, …)` (`Tree.cs:1495`) | **НЕТ** (открывает диалог ввода ссылки) | **ДЕФЕКТ** |

Команда `OpenInfobaseByLinkCommand = new RelayCommand(OpenInfobaseByLink)` без `canExecute`
(`MainViewModel.cs:1003`) — выбор базы не требуется. При выборе группы кнопка гаснет
неправомерно.

**Исправление (T2):**
- WPF: убрать `IsEnabled="{Binding IsInfobaseSelected}"` у кнопки и триггер `IsEnabled=False`;
  подсказка всегда `Main.OpenLinkTooltip`.
- Avalonia: убрать вызов `BindActionAvailability(byLinkButton, …)`; подсказку уже задаёт
  `CompactActionButtonBound` (`Tree.cs:2123`) как `Main.OpenLinkTooltip`.
- Обновить `AuditP13ActionsPanelTests` — сейчас он ТРЕБУЕТ disabled у «Перейти по ссылке»
  (`AuditP13ActionsPanelTests.cs:139-160`); переписать под «всегда активна».

## 2. Модальные окна: адекватность размера

Метод: перечень всех классов `: ModalWindowBase` (Avalonia, 115 шт.) и всех `Window`
в `Views/*.xaml`; проверены `Width/Height/Min*/Max*`, `SizeToContent`.

### 2.1. Корень дефекта «большое окно»
Окно без явного `Width` при `SizeToContent="Height"` меряет содержимое при **бесконечной**
доступной ширине: `TextWrapping` не включается, и ширина окна растягивается по самой
длинной строке (пути, пояснения). `ClampWindowToWorkArea` (`ModalWindowBase.cs:213`)
ограничивает лишь рабочей областью (минус 48 DIP), но не «разумным» потолком контента —
поэтому окно может стать очень широким.

### 2.2. Найденные нарушители
| Окно | WPF | Avalonia | Проблема |
|---|---|---|---|
| **DeleteInfobaseWindow** («Удаление информационной базы») | `MinWidth=520`, `MaxHeight=620`, `SizeToContent=Height`, **`Width` нет** (`DeleteInfobaseWindow.xaml:9`) | `MinWidth=520`, `MaxHeight=620`, `SizeToContent=Height`, **`Width` нет** (`DeleteInfobaseWindow.axaml:12-14`) | Ширина по контенту → расползание (см. скриншот). **Единственный подтверждённый нарушитель.** |

### 2.3. Content-sized окна с явной шириной (в порядке)
WPF (`SizeToContent="Height"` + `Width`): AddEdit 480, AppLock 460, ChainRetry 460,
CommandPalette 560, ContextMenuGroupEdit 440, DownloadConflict 520, Login 460,
NameInput 440, PlatformChange 460, ServiceGroupPicker 400, UtilitiesGroupEdit 440,
UpdateFileChoice 520. — ОК.
Avalonia (`SizeToContent.Height` + `Width`): AddEdit 480, ContextMenuEditor 760,
ContextMenuGroupEdit 440, CustomPrograms 900, TrayMenuEditor 760, UtilitiesGroupEdit 440,
UtilitiesMenuEditor 820. — ОК.
Остальные Avalonia-диалоги задают явные `Width`/`Height` (например, ConnectionSettings 900×660,
ConfigTypesEdit 960×560, EventLog 1100×720 и т.д.) — ОК.

### 2.4. Системная защита (T4)
- В `ModalWindowBase` на `Opened`: если `Width` не задан (NaN/≤0) — ограничить `MaxWidth`
  разумным потолком контента (`WindowBoundsPolicy.DefaultContentWidth`, ≈680 DIP) и зажать
  `Width`, чтобы включился перенос. Окна с явной `Width` не трогать (они задают её в
  конструкторе до `Opened`).
- WPF-аналог для `SizeToContent="Height"` без `Width` — по результатам (сейчас только
  DeleteInfobaseWindow, который чинится точечно в T3).
- Source-guard тест (T6): каждый Avalonia-диалог `ModalWindowBase` имеет явную `Width`
  либо входит в allowlist намеренно content-sized окон.

## 3. Прочие возможные проблемы (для внимания)
- `ShowRightPanelHint = ShowRightPanelDetails && !IsInfobaseSelected` — корректно (подсказка
  «выберите базу» в карточке).
- `AuditP13ActionsPanelTests` фиксирует устаревшее поведение по «Перейти по ссылке» —
  обязательный апдейт в T2/T6.
- `ClampWindowToWorkArea` не даёт «потолка контента» — закрывается в T4.
- Паритет WPF/Avalonia: правки кнопки и размера выполнять в обеих ветках.

## 4. Сопоставление с планом
- T2 — кнопка «Перейти по ссылке» (обе платформы) + тест.
- T3 — DeleteInfobaseWindow: явная `Width`/`MaxWidth` + `MaxHeight`/прокрутка.
- T4 — системный guard в `ModalWindowBase`/`WindowBoundsPolicy`.
- T5 — точечные правки: по аудиту дополнительных нарушителей нет; при необходимости
  уточнить по факту guard-теста.
- T6 — тесты и source-guard.

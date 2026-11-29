## Workspace 1C 1.0.1.133

Выпуск с четырьмя исправлениями: настройка системного заголовка окна теперь
работает на Windows, восстановление активной строки списка баз больше не зависит
от позиции и не теряет выделение при раскрытии групп, полоса заголовка главного
окна стала выше (кнопки не обрезаются), а в настройках Linux переключатель больше
не выходит за правый край.

### Изменено

**Настройка «Системный заголовок окна» теперь работает и на Windows (issue #183, Windows/WPF).**

- В Linux галочка переключала системную и собственную (тематизируемую) рамку, а на
  Windows ни на что не влияла: WPF-версия всегда использовала собственную безрамковую
  шапку. Теперь правило выбора рамки одно для обеих платформ.
- По умолчанию на Windows остаётся **стандартная системная рамка** — внешний вид у
  существующих пользователей после обновления не меняется. Снятая галочка включает
  тематизируемую безрамковую шапку с кнопками, как в Linux.
- Переключение применяется **после перезапуска** приложения.
- Реализация: новый [`Themes/SystemTitleBarPolicy.cs`](Workspace1C/Themes/SystemTitleBarPolicy.cs)
  (`WindowsDefault = true`, `LinuxDefault = false`, `CreatePlan`/`ResolveEffective`/
  `Configure`), флаг `AppSettings.SystemTitleBarConfigured`, WPF-применение в
  [`Views/MainWindow.xaml.cs`](Workspace1C/Views/MainWindow.xaml.cs) и
  `WindowChromeHelper.ConfigureSystemTitleBar` для дочерних окон, чекбокс и подсказка
  `Settings.SystemTitleBarHint` в настройках.
- Тест: `Issue183SystemTitleBarWindowsTests`.

### Исправлено

**Активная строка списка баз восстанавливается при любой позиции и не теряет выделение (issue #182, Windows и Linux).**

- Если сохранённая строка была ниже зоны видимости, при старте не происходило ни
  активации, ни прокрутки к ней; число восстанавливаемых позиций зависело от размера
  окна. После раскрытия нескольких групп текущая строка теряла выделение.
- Причина: восстановление искало уже материализованный контейнер строки и не
  прокручивало список к цели; в WPF `SelectedItemChanged(null)` при пересборке дерева
  очищал модель выбора, а в Avalonia после пересоздания контейнеров подсветка не
  возвращалась.
- Исправление:
  - новый платформенно-независимый
    [`Services/SelectionRestoreSequence.cs`](Workspace1C/Services/SelectionRestoreSequence.cs):
    порядок «прокрутка к домашней группе → прокрутка к строке → материализация →
    `IsSelected` → подтверждение», лимит попыток (`MaxAttempts = 12`) и политика
    сохранения выбора при перестроении дерева;
  - WPF: [`Views/MainWindow.Tree.cs`](Workspace1C/Views/MainWindow.Tree.cs) —
    пошаговое восстановление с повторами, `ReapplySelectionAfterTreeChange`, защита
    модели от очистки; [`Views/MainWindow.Columns.cs`](Workspace1C/Views/MainWindow.Columns.cs)
    — повторное применение выбора при `Expanded`/`Collapsed`;
    [`Views/MainWindow.xaml.cs`](Workspace1C/Views/MainWindow.xaml.cs) — флаг
    `_treeChanging` на время `TreeRebuilding..TreeRebuilt`;
  - Avalonia: [`Views/MainWindow.Avalonia.Scroll.cs`](Workspace1C/Views/MainWindow.Avalonia.Scroll.cs)
    — прокрутка к нереализованной строке до `SelectRow` и подтверждение `IsSelected`;
    [`Views/MainWindow.Avalonia.Columns.cs`](Workspace1C/Views/MainWindow.Avalonia.Columns.cs)
    — `ScheduleSelectionReapply` при раскрытии;
  - диагностика `RevealTrace`: флаг `CM_REVEAL` в `trace.json`, журнал
    `reveal-debug.log` со строкой `SelectionRestore: attempt=N, …` на каждую попытку.
- Тест: расширенный `Issue182SelectionRestoreTests` (цель в начале/середине/конце
  списка, внутри свёрнутой группы, «прокрутка до выделения», сохранение выбора при
  раскрытии групп, исчерпание попыток, диагностический журнал).

**Полоса заголовка главного окна выше, кнопки не обрезаются; дочерние окна сохранили высоту (issue #179, Windows и Linux).**

- В 1.0.1.132 высота шапки была сведена к 34 DIP и для главного окна, и для диалогов,
  поэтому на дробных DPI (125/150 %) кнопки «свернуть/развернуть/закрыть» главного
  окна обрезались по вертикали, а дочерние окна стали визуально тоньше.
- Причина: общая метрика `TitleBarHeight = 34` и высота кнопки 34 DIP не оставляли
  запаса на округление layout; метрики шапки собирались в разных местах.
- Исправление: в [`Themes/WindowChromeMetrics.cs`](Workspace1C/Themes/WindowChromeMetrics.cs)
  метрики разделены — главное окно `MainTitleBarHeight = 44` (компакт 38), дочерние
  `ChildTitleBarHeight = 40` (компакт 34), кнопки 34/46/30 (компакт 30/40/24), правый
  зазор 12/8; инвариант `WindowButtonHeight ≤ ChildTitleBarHeight ≤ MainTitleBarHeight`.
  Высоты применяют [`Views/WindowChromeHelper.cs`](Workspace1C/Views/WindowChromeHelper.cs)
  (`ResolveMainTitleBarHeight`/`ResolveTitleBarHeight`),
  [`Views/MainWindow.xaml`](Workspace1C/Views/MainWindow.xaml),
  [`Controls/UiMetrics.Avalonia.cs`](Workspace1C/Controls/UiMetrics.Avalonia.cs),
  [`Views/MainWindow.Avalonia.cs`](Workspace1C/Views/MainWindow.Avalonia.cs),
  [`Views/ModalWindowBase.cs`](Workspace1C/Views/ModalWindowBase.cs) и
  [`Themes/SystemTitleBarPolicy.cs`](Workspace1C/Themes/SystemTitleBarPolicy.cs).
- Тест: `Issue179WindowTitleBarTests` (33 проверки: раздельные высоты, инварианты
  кнопок, DPI 100/125/150, компактный режим, отсутствие локальных `Height`/`Padding`).

**В настройках Linux дорожка переключателя больше не выходит за правый край (issue #174, Linux/Avalonia).**

- У строки «Системные уведомления о завершении фоновых операций…» дорожка
  переключателя стояла на 47–48 DIP правее соседних строк и выходила за правый край
  контента; короткие подписи «не вылезали».
- Причина: правый отступ задавался как `Padding` самого `ScrollViewer`, а в Avalonia 11
  `ScrollContentPresenter` измеряет содержимое полной шириной области прокрутки (без
  вычета `Padding`), тогда как укладывает уже с вычетом; растянутый переключатель с
  переносимой подписью просил ширину больше доступной ровно на величину `Padding`.
  Дело не в шаблоне `SettingsToggle` и не в отступах.
- Исправление: новый помощник `SettingsScroll(content, padding, margin)` в
  [`Views/SettingsWindow.Avalonia.cs`](Workspace1C/Views/SettingsWindow.Avalonia.cs)
  переносит отступ в `Border` внутри прокрутки (ширины измерения и укладки совпадают),
  отключает горизонтальную прокрутку и включает `AllowAutoHide`; через него создаются
  все прокрутки вкладок и подвкладок. В
  [`Themes/Controls.axaml`](Workspace1C/Themes/Controls.axaml) усилен и задокументирован
  инвариант `SettingsToggle`.
- Тест: `Issue174LinuxSettingsLayoutTests` (17 проверок, ширины контента 480–1280 DIP и
  окна 960–1280 DIP, правый край дорожки ≤ правого края контента, перенос длинной
  подписи минимум на две строки).

### Ссылки на issues

- [#183 — «Системный заголовок окна»](https://github.com/sivatorov/Workspace1C/issues/183)
- [#182 — «Активная при закрытии строка»](https://github.com/sivatorov/Workspace1C/issues/182)
- [#179 — «Разные рамки заголовка у окон»](https://github.com/sivatorov/Workspace1C/issues/179)
- [#174 — «Linux — отступы от края»](https://github.com/sivatorov/Workspace1C/issues/174)

### Состав релиза

| Платформа | Файл | Описание |
|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | self-contained single-file, модули ПРО |
| Linux x64 | `Workspace1C-linux-x64` | ELF x64, self-contained |

Версия файлов — `1.0.1.133`. Размеры ассетов уточняются после публикации релиза.

### Что проверить

- **Windows, системный заголовок:** «Настройки» → «Внешний вид/Поведение» — по умолчанию
  окно с системной рамкой; снимите галочку «Системный заголовок окна» и перезапустите
  приложение — включится собственная тематизируемая шапка. Верните галочку и
  перезапустите — снова системная рамка.
- **Windows и Linux, активная строка:** выберите базу или группу (в том числе в самом
  низу списка или внутри свёрнутой группы), закройте программу и запустите снова —
  строка выделена и прокручена в видимую область; при раскрытии и сворачивании групп
  выделение не теряется.
- **Windows и Linux, шапка окон:** сравните главное окно и любой диалог — кнопки
  «свернуть/развернуть/закрыть» не обрезаны, главное окно выше дочерних; проверьте при
  масштабе 125/150 % и в компактном режиме.
- **Linux, настройки:** сузьте окно настроек до минимальной ширины — длинные подписи
  переключателей переносятся, дорожка/галочка остаётся в пределах правого края;
  проверьте ширины примерно от 480 до 1280 DIP.

### Примечание

Настройка «Системный заголовок окна» на Windows применяется **после перезапуска**
приложения — так же, как в Linux. Значение по умолчанию (системная рамка) сохраняет
привычный внешний вид после обновления.

Полный прогон тестов и локальные сборки Windows/Linux фиксируются в логах `docs/`
(задача сборки).

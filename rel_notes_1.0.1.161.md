## Workspace 1C 1.0.1.161

> **Версия: 1.0.1.161.** Дата выпуска: **7 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» проставляет локальная релизная сборка
> (задача «г»); ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово.

Релиз — уточнение исправлений по двум замечаниям `7OH`. В удалённом сеансе (RDP) устранена
оставшаяся непрозрачная подложка в углах и расхождение радиусов: прошлая детекция сеанса
опиралась только на кэшируемый `SM_REMOTESESSION` и давала ложный отрицательный результат
(#195). При обнаружении существующей базы на сервере СУБД создание больше не блокируется
жёстко — показывается диалог «Продолжить/Отмена» (#197). Мажор/минор/сборка версии не менялись.

### Исправлено

- **#195 «Края окна 2» (RDP) — исправлена детекция удалённого сеанса; в углах больше нет
  непрозрачной подложки и расхождения радиусов.** **Причина.** Предыдущее исправление
  (1.0.1.160) опиралось только на `SM_REMOTESESSION`, а это значение кэшируется системой на
  время жизни процесса: при подключении к уже запущенному локально сеансу по RDP детектор
  возвращал `false`, ветка «собственное скругление» не активировалась, поэтому в углах
  оставалась непрозрачная подложка темы, а радиусы рамки и содержимого расходились с
  фактической кромкой. **Исправление.** Усилена детекция в `Services/RemoteSessionDetector.cs`:
  быстрый путь `SM_REMOTESESSION`/`SM_REMOTECONTROL` дополнен динамической проверкой
  фактического протокола сеанса `WTSQuerySessionInformation(WTSClientProtocolType)`, добавлен
  перегруз `IsRemoteSession(out reason)`. Состояние DWM синхронизируется при каждом пересчёте
  радиуса — `ApplyFrameCornerRadius` вызывает `ApplyCornerPreference`/`ApplySystemBackdrop`;
  в журнал добавлено поле `remoteReason`. Файлы: `Services/RemoteSessionDetector.cs`,
  `Views/WindowChromeHelper.cs`. Тесты: `Issue195RdpRoundingTests` (74/74).
  ([issue #195](https://github.com/sivatorov/Workspace1C/issues/195))
- **#197 «Ошибки при создании базы» — при обнаружении существующей базы создание больше не
  блокируется жёстко, а спрашивает подтверждение.** При обнаружении существующей базы на
  сервере СУБД (прямая SQL-проверка из 1.0.1.160) показывается диалог «Хотите продолжить
  создание базы?» с кнопками «Продолжить»/«Отмена»; «Продолжить» выполняет создание
  (сценарий добавления базы в другой кластер). **Исправление.** Новый флаг
  `CreateInfobaseResult.CanContinue`, параметр `TryCreate(..., confirmDatabaseExists = false)`,
  метод `IDialogService.ConfirmWithButtons`, локализация RU/EN, паритет WPF/Avalonia. Жёсткие
  блоки для файловой базы и дубликата в списке сохранены; результат `Unknown`/`NotExists` —
  fail-open. Файлы: `Services/ICreateInfobaseService.cs`, `Services/CreateInfobaseService.cs`,
  `Services/IDialogService.cs`, `Services/WpfDialogService.cs`, `Services/AvaloniaDialogService.cs`,
  `Services/MaterialMessageWindow.xaml.cs`, `Services/MaterialMessageWindow.Avalonia.cs`,
  `Views/CreateInfobaseWindow.xaml.cs`, `Views/CreateInfobaseWindow.Avalonia.cs`,
  `Localization/Languages/{ru,en}.json`. Тесты: `Issue197CreateInfobaseContinueTests` (110/110).
  ([issue #197](https://github.com/sivatorov/Workspace1C/issues/197))

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 — скругление углов в RDP (детекция сеанса, синхронизация DWM) | да | да |
| #197 — диалог продолжения создания базы при существующей базе | да | да |

Оба исправления лежат в общих сервисах/диалогах, поэтому применяются единообразно на Windows
(WPF) и Linux (Avalonia).

### Ссылки

- Исправления: [issue #195](https://github.com/sivatorov/Workspace1C/issues/195),
  [issue #197](https://github.com/sivatorov/Workspace1C/issues/197).
- Релиз: [`v1.0.1.161`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.161)
  (публикуется отдельной задачей).

### Тесты

- `Issue195RdpRoundingTests` — детекция удалённого сеанса (кэш `SM_REMOTESESSION` vs
  динамическая проверка `WTSClientProtocolType`), выбор `FrameCornerPolicy.ContentRadius`,
  синхронизация состояния DWM при пересчёте радиуса.
- `Issue197CreateInfobaseContinueTests` — флаг `CreateInfobaseResult.CanContinue`, повторный
  вызов `TryCreate` с `confirmDatabaseExists: true`, сохранение жёстких блоков для файловой
  базы и дубликата списка, fail-open для `Unknown`/`NotExists`.
- Полный прогон Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia — фиксируются в
  задаче «г».

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Точные
размеры и SHA-256 для `v1.0.1.161` проставляет релизная сборка (задача «г»); ассеты GitHub
Release `v1.0.1.161` собирает CI по тегу, и они могут отличаться побайтово — ориентиром
служат опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | обновляется релизной сборкой | обновляется релизной сборкой | `FileVersion` = `1.0.1.161`, `--license-info --json` → `proModules=true` |
| Linux x64 | `Workspace1C-linux-x64` | обновляется релизной сборкой | обновляется релизной сборкой | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.161` в метаданных сборки, `HasProModules=true` |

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

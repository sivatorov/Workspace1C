## Workspace 1C 1.0.1.163

> **Версия: 1.0.1.163.** Дата выпуска: **8 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» проставляет локальная релизная сборка
> (задача «е»); ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово.

Релиз — четыре исправления: скругление углов окон в RDP (#195), права учётной записи и выбор
пользователя ОС в ПРО (#203), понятная причина блокировки при удалении базы из кластера (#204)
и модальное блокирующее окно прогресса удаления базы из кластера (#205). Мажор/минор/сборка
версии не менялись.

### Исправлено

- **#195 «Края окна 2» (RDP) — устранён белый артефакт в углах, единое скругление главного и
  дочерних окон.** **Причина.** В удалённом сеансе (RDP) «собственное скругление» окон
  применялось непоследовательно: в углах оставался непрозрачный белый артефакт подложки темы, а
  радиусы рамки и содержимого главного и дочерних окон расходились с фактической кромкой.
  **Исправление.** Логика скругления вынесена в общий помощник `Views/WindowChromeHelper.cs`,
  детектор сеанса `Services/RemoteSessionDetector.cs` дополнен, а единая политика скругления
  применена к главному окну (`Views/MainWindow.xaml.cs`, `Views/MainWindow.Avalonia.cs`) и
  дочерним окнам (`Views/ModalWindowBase.cs`): белый артефакт в углах устранён, скругление
  единое для главного и дочерних окон, Windows (WPF) и Linux (Avalonia). Файлы:
  `Views/WindowChromeHelper.cs`, `Views/MainWindow.xaml.cs`, `Services/RemoteSessionDetector.cs`,
  `Views/MainWindow.Avalonia.cs`, `Views/ModalWindowBase.cs`. Тесты: `Issue195RdpRoundingTests`
  (+188 по фильтру `Issue195|Issue126`).
  ([issue #195](https://github.com/sivatorov/Workspace1C/issues/195))
- **#203 «Недостаточно прав» (ПРО) — галочка «Требовать согласование опасных операций» выключена
  по умолчанию; поле «Пользователь» — выбор из списка учётных записей ОС.** **Причина.**
  Согласование опасных операций (4-eyes) было включено по умолчанию и требовало второго
  участника даже в одноучётной конфигурации; поле «Пользователь» задавалось ручным вводом, что
  приводило к ошибкам и путанице с учётными записями ОС. **Исправление.** В модуле ПРО
  `Workspace1C.Pro` галочка «Требовать согласование опасных операций» теперь выключена по
  умолчанию; поле «Пользователь» заменено выбором из списка учётных записей ОС (новый
  `OsUserDirectory.cs`). Файлы: ПРО `GovernanceModels.cs`, `RolesViewModel.cs`, `RolesWindow.cs`,
  `RolesWindow.Avalonia.cs`, `GovernanceModule.cs`, новый `OsUserDirectory.cs`. Тесты ПРО: 271/271.
  ([issue #203](https://github.com/sivatorov/Workspace1C/issues/203))
- **#204 «Удаление базы из кластера» — при блокировке правом учётной записи сообщается понятная
  причина (где выдать право) без запроса логина/пароля ИБ; в редакторе учётной записи показывается
  назначенная роль.** **Причина.** При удалении базы из кластера движок прав блокировал операцию,
  но сообщение было неинформативным и дополнительно запрашивало логин/пароль информационной базы,
  что вводило в заблуждение; назначенная учётной записи роль не отображалась. **Исправление.**
  При блокировке правом учётной записи выводится понятная причина с указанием, ГДЕ выдать право,
  и без запроса логина/пароля ИБ; в редакторе учётной записи показывается назначенная роль. Файлы:
  `Services/RacClient.cs`, `Services/IRacClient.cs`, `ViewModels/ServerMonitorViewModel.cs`,
  `Services/Governance/GovernanceRoleInfoProvider.cs`, `ViewModels/ProfilesViewModel.cs`,
  `Views/ProfilesPanel.xaml`, `Views/ProfilesWindow.Avalonia.cs`, ПРО `GovernanceModule.cs`.
  Тесты: `Issue204GovernanceGateTests`.
  ([issue #204](https://github.com/sivatorov/Workspace1C/issues/204))
- **#205 «Попап при удалении базы из кластера» — модальное блокирующее окно прогресса с текстовым
  описанием шага.** **Причина.** Длительная операция удаления базы из кластера выполнялась без
  наглядной индикации прогресса: пользователь не видел, на каком шаге находится процесс.
  **Исправление.** Введено модальное блокирующее окно прогресса с текстовым описанием текущего
  шага. Файлы: `ViewModels/IInfobaseDropProgress.cs`, `Views/InfobaseDropProgressWindow.cs`
  (+`.Avalonia.cs`), `ViewModels/ServerMonitorViewModel.cs`, `Views/ServerMonitorWindow.xaml.cs`
  (+`.Avalonia.cs`). Тесты: `Issue205DropProgressTests` (11/11).
  ([issue #205](https://github.com/sivatorov/Workspace1C/issues/205))

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 — скругление углов окон в RDP, единое для главного и дочерних окон | да | да |
| #203 — галочка 4-eyes по умолчанию выключена; выбор пользователя из учётных записей ОС (ПРО) | да | да |
| #204 — понятная причина блокировки при удалении базы из кластера; роль в редакторе учётной записи | да | да |
| #205 — модальное блокирующее окно прогресса удаления базы из кластера | да | да |

Исправления применяются единообразно на Windows (WPF) и Linux (Avalonia); изменения #203 и #204
лежат в общем модуле ПРО `Workspace1C.Pro`.

### Ссылки

- Исправления: [issue #195](https://github.com/sivatorov/Workspace1C/issues/195),
  [issue #203](https://github.com/sivatorov/Workspace1C/issues/203),
  [issue #204](https://github.com/sivatorov/Workspace1C/issues/204),
  [issue #205](https://github.com/sivatorov/Workspace1C/issues/205).
- Релиз: [`v1.0.1.163`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.163)
  (публикуется отдельной задачей).

### Тесты

- `Issue195RdpRoundingTests` — скругление углов окон в RDP (фильтр `Issue195|Issue126`, +188).
- `Issue204GovernanceGateTests` — блокировка удаления базы из кластера правом учётной записи
  и понятная причина отказа.
- `Issue205DropProgressTests` — модальное блокирующее окно прогресса удаления базы из кластера
  (11/11).
- Тесты модуля ПРО `Workspace1C.Pro` — галочка «Требовать согласование опасных операций» выключена
  по умолчанию и выбор пользователя из учётных записей ОС (#203), 271/271.
- Полный прогон Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia — фиксируются в
  задаче «е».

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Точные
размеры и SHA-256 для `v1.0.1.163` проставляет релизная сборка (задача «е»); ассеты GitHub
Release `v1.0.1.163` собирает CI по тегу, и они могут отличаться побайтово — ориентиром
служат опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 86 100 560 байт (82,11 МБ) | `B7D3578E55C42874177B580BAE524C761CA1D6D49CFAD2E9A7D31D2B88E81AD1` | `FileVersion` = `1.0.1.163` (подтверждено), `--license-info --json` → `proModules=true` (`edition=pro`) |
| Linux x64 | `Workspace1C-linux-x64` | 54 371 309 байт (51,85 МБ) | `8FB5F6B256061DA170074A7AF903D039B4E687D7DDC0CFB74F205859B49CA314` | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`, `e_machine` = `0x3E`), строка версии `1.0.1.163` в метаданных сборки (2 вхождения), модули ПРО вкомпилированы (`PRO_MODULES`: `Workspace1C.Pro`; `HasProModules=true`) |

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

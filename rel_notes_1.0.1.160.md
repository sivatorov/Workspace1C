## Workspace 1C 1.0.1.160

> **Версия: 1.0.1.160.** Дата выпуска: **7 декабря 2026** (единый бамп последнего числа версии
> в `csproj` — `Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).
> Размеры и SHA-256 в разделе «Состав релиза» зафиксированы локальной релизной сборкой
> (задача «г»); ассеты GitHub Release собирает CI по тегу, и они могут отличаться побайтово.

Релиз — выпуск исправлений по двум замечаниям `7OH`: в удалённом сеансе (RDP) устранены заливка
за круглой рамкой и расхождение размеров скругления (#195), а проверка существования базы при
создании теперь выполняется напрямую по SQL на сервере СУБД с использованием введённых
`DBSrvr/DB/DBUID/DBPwd` (#197). Мажор/минор/сборка версии не менялись.

### Исправлено

- **#195 «Края окна 2» — в RDP устранены заливка за круглой рамкой и разные размеры скругления.**
  Замечание `7OH`: «Локально стало хорошо. В РДП баг с заливкой на месте… Причём на скрине явно
  видны ещё и разные размеры скругления в РДП». **Причина.** На Windows 11 в удалённом сеансе
  предикат `WindowChromeHelper.IsDwmRoundingExpected` возвращал `true`, поэтому «собственное
  скругление» не включалось: регион HWND (`SetWindowRgn`) **не** применялся, backdrop **не**
  выключался (`DWMSBT_NONE`), фон окна **не** был прозрачным, а радиус брался системный (8) — при
  том что в RDP DWM окно фактически не клипует по скруглению. Отсюда непрозрачная подложка темы в
  углах («заливка») и расхождение радиусов рамки/содержимого с фактической кромкой («разные
  размеры скругления»). **Исправление.** Введён общий детектор сеанса
  `Services/RemoteSessionDetector.cs` (`IsRemoteSession()`; на Windows — `SM_REMOTESESSION`, на
  других ОС — `false`), используемый и в WPF, и в Avalonia. В чистую политику
  `WindowSizeMath.FrameRoundingInputs` добавлено поле `RemoteSession`; при `RemoteSession=true`
  DWM не является авторитетом и выбирается `FrameCornerPolicy.ContentRadius` (радиус
  `WindowSizeMath.DefaultContentCornerRadius` = 10) с применением региона HWND. Радиус рамки,
  содержимого, полосы заголовка и клипа в RDP теперь единый (10) — «разных размеров скругления»
  больше нет. Едино для главного и дочерних окон. Файлы: `Services/RemoteSessionDetector.cs`
  (новый), `Services/WindowSizeMath.cs`, `Views/WindowChromeHelper.cs`,
  `Views/MainWindow.Avalonia.cs`, `Views/ModalWindowBase.cs`. Тесты: `Issue195RdpRoundingTests`.
  ([issue #195](https://github.com/sivatorov/Workspace1C/issues/195))
- **#197 «Ошибки при создании базы» — проверка существования базы выполняется напрямую по SQL на
  сервере СУБД.** Замечание `7OH`: «через SQL должно проверять было изначально, так как данные от
  SQL мы вводим, а RAC может быть и не запущен». **Причина.** Проверка существования шла по списку
  приложения (`ServerBaseExists`) и по кластеру/RAC, но **без** прямой SQL-проверки самой базы на
  сервере СУБД с использованием введённых `DBSrvr/DB/DBUID/DBPwd`; проверка через RAC зависит от
  запущенной службы RAS и не видит БД на сервере СУБД. **Исправление.** Новый сервис
  `Services/DbmsDatabaseExistenceProbe.cs`: MSSQL Server проверяется через `sqlcmd` (`DB_ID`),
  PostgreSQL — через `psql` (`pg_database`); классификация вывода
  (`Exists`/`NotExists`/`Unknown`). Врезка в `CreateInfobaseService.TryCreate` **перед**
  `CREATEINFOBASE` с использованием введённых `DBSrvr/DB/DBUID/DBPwd`. При уверенном `Exists`
  создание блокируется с понятным сообщением (локализация RU/EN); при `Unknown` — fail-open
  (создание продолжается, событие пишется в журнал). Тесты: `Issue197SqlDatabaseExistenceTests`.
  ([issue #197](https://github.com/sivatorov/Workspace1C/issues/197))

### Затронутые платформы

| Область | Windows (WPF) | Linux (Avalonia) |
|---|---|---|
| #195 — скругление углов в RDP (регион HWND, единый радиус) | да | да |
| #197 — прямая SQL-проверка существования базы перед `CREATEINFOBASE` | да | да |

Оба исправления лежат в общих сервисах/политике, поэтому применяются единообразно на Windows
(WPF) и Linux (Avalonia).

### Ссылки

- Исправления: [issue #195](https://github.com/sivatorov/Workspace1C/issues/195),
  [issue #197](https://github.com/sivatorov/Workspace1C/issues/197).
- Релиз: [`v1.0.1.160`](https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.160)
  (публикуется отдельной задачей).

### Тесты

- `Issue195RdpRoundingTests` — скругление/регион HWND в удалённом сеансе (RDP).
- `Issue197SqlDatabaseExistenceTests` — построение запроса/аргументов MSSQL и PostgreSQL,
  классификация вывода (`Exists`/`NotExists`/`Unknown`), экранирование имени БД, маскирование
  пароля, интеграционная врезка в `CreateInfobaseService.TryCreate` через подмену запуска.
- Полный прогон Windows/WPF `dotnet test` и кросс-сборка Linux/Avalonia — фиксируются в задаче «г».

### Состав релиза

Оба артефакта — self-contained single-file, собраны с модулями ПРО (`PRO_MODULES`,
`HasProModules=true`), в каталоге `dist` каждой платформы остаётся ровно один файл. Точные
размеры и SHA-256 для `v1.0.1.160` зафиксированы локальной релизной сборкой (задача «г»);
ассеты GitHub Release `v1.0.1.160` собирает CI по тегу, и они могут отличаться побайтово —
ориентиром служат опубликованные asset'ы релиза.

| Платформа | Файл (asset) | Размер | SHA-256 | Версия / метаданные |
|---|---|---|---|---|
| Windows 10/11 x64 | `Workspace1C.exe` | 86 090 230 байт (82,1 МиБ) | `3A0BDC00691EC773D3A0CED201A56CD56A4AB3A88DD4056EE35D44FF3C1888E6` | `FileVersion` = `1.0.1.160`, `--license-info --json` → `proModules=true` |
| Linux x64 | `Workspace1C-linux-x64` | 54 360 301 байт (51,84 МиБ) | `91A5361DF0C97E8E1BDD326F7915B6947076F1413D4012F81022084BD4AF6AE2` | ELF 64-bit LSB x86-64 (магия `7F 45 4C 46`), строка версии `1.0.1.160` в метаданных сборки, `HasProModules=true` |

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

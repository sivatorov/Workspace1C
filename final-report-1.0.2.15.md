# Итоговый отчёт цикла 1.0.2.15 — Workspace 1C

Дата релиза: **2026-12-12**. Задача: **T12** (финальная верификация) плана
[`docs/plans/plan-1.0.2.15.md`](docs/plans/plan-1.0.2.15.md).

## 1. Общая информация

- Исходная версия: **1.0.2.14** (GitHub Release `v1.0.2.14`).
- Новая версия: **1.0.2.15** (плановое `BUILD 14 → 15`; увеличивается **только последнее
  число**; `BUILD = 15 ∈ [1..99]` — автокоррекция не требовалась).
- Область: две **новые** функции редакции **ПРО (2.x)** — **(а)** «Проверка/диагностика
  `ibases.v8i`» (модуль `IbasesDiagnostics`) и **(б)** «Дополнительные отчёты и обработки БСП»
  (модуль `BspReports`). Код обеих функций — в приватном ПРО-репозитории
  `g:/h/Workspace1C/Workspace1C.Pro` → <https://github.com/sivatorov/Workspace1C.Pro>.
- Открытых Issues на момент релиза: **2** (#209 «Очистка кеша - остатки», #195 «Края окна 2»);
  в этом цикле Issues **не закрывались**.
- Коммиты: ПРО — **`2f5cdf1`**, публичный — **`1e911f53`**; тег — **`v1.0.2.15`**.
- Релиз: <https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.15>.

## 2. Реализованные изменения

### (а) Проверка/диагностика `ibases.v8i` — ПРО-модуль `IbasesDiagnostics`

- Разбор выбранного файла `ibases.v8i` (`IbaseEntry.Parse`) и поиск проблем: пустые имена
  секций; дубли имён; дубли ID (`GUID`); повторяющиеся строки подключения `Connect`; битые пути
  файловых баз (`File="…"` → каталог/`1Cv8.1CD` недоступен); «осиротевшие» ссылки `Folder` и
  группы без баз.
- Пользователь отмечает исправления (по умолчанию — только безопасные); перед записью
  автоматически создаётся резервная копия `ibases.v8i.<timestamp>.bak`; выводится предупреждение
  о потере комментариев/незнакомых ключей; сохраняется исходная кодировка/BOM.
- Окна WPF/Avalonia в стиле существующих ПРО-окон (таблица проблем, панель исправлений,
  «Применить», отчёт). Точка входа `ProGate.Ensure(ProFeature.IbasesDiagnostics)`, пункт меню
  «Утилиты» → «Проверка ibases.v8i… · ПРО». Работает на **обеих** платформах.

### (б) Дополнительные отчёты и обработки БСП — ПРО-модуль `BspReports`

- Работа со справочником `ДополнительныеОтчетыИОбработки` **БСП** внутри базы через публичный
  `ComScriptRunner` (учётные данные «Конфигуратора», маскирование секретов): список элементов
  (имя, представление, комментарий, вид, публикация, версия); поиск; загрузка `epf`/`erf` в
  справочник и выгрузка элемента в файл; обмен через XML; отображение опубликованных элементов
  и их версий.
- Точка входа `ProGate.Ensure(ProFeature.BspReports)`, пункт меню «Утилиты» · ПРО. **Только
  Windows** (COM); на Linux пункт показывается с понятной подсказкой.

### Публичные хуки (публичный репозиторий; `PublicCore` не тронут)

- `ProFeature` — новые значения enum `IbasesDiagnostics`, `BspReports` (после `AiAssistant`);
- ключи локализации `Pro.Feature.IbasesDiagnostics`, `Pro.Feature.BspReports` (`ru.json`/`en.json`);
- `AuditActions` — действия аудита `ibases.diag`, `bsp.load`, `bsp.unload`, `bsp.opened`;
- `IbasesV8iExporter.SaveEntries` — internal-точка записи секций `ibases.v8i` (сохранение
  формата/кодировки);
- `InternalsVisibleTo("Workspace1C.Pro.Tests")` — доступ тестов ПРО к internal-членам ядра.

Границы редакций соблюдены: бесплатная функция issue **#91** (массовые DT/CF) не затронута —
модуль `BspReports` работает со справочником БСП **внутри базы**, а не запускает `epf` по списку баз.

## 3. Проверка релиза (T12.1, read-only)

Команды:

```powershell
cd g:/h/Workspace1C/Workspace1C
gh release view v1.0.2.15 --json tagName,isDraft,isPrerelease,url,publishedAt,targetCommitish,assets
gh api repos/sivatorov/Workspace1C/releases/latest --jq .tag_name
gh api repos/sivatorov/Workspace1C/git/ref/tags/v1.0.2.15
```

Результат (выдержка):

- `tagName = v1.0.2.15`, `isDraft = false`, `isPrerelease = false`; `releases/latest` → `v1.0.2.15`
  (**isLatest = true**).
- `url = https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.15`;
  `publishedAt = 2026-12-12T20:46:05Z`.
- `targetCommitish = 1e911f53b7918c2f2528129493ea573fe1daac4b`; ссылка тега
  `refs/tags/v1.0.2.15` → `object.sha = 1e911f53…` (`type = commit`).
- Ассеты — **ровно два**:
  - `Workspace1C.exe` — **85 889 806** байт, `digest = sha256:7b0fb06aa2b3d28173db92d51315ce4d9b172d24b007342d0692e050e868767f`;
  - `Workspace1C-linux-x64` — **54 172 069** байт, `digest = sha256:4649a77ab1ca66797f65b7aa967594fd86d7e19557ee1afb32d892c7c47f1589`.

## 4. Проверка содержимого ассетов (T12.2)

Ассеты скачаны во временный каталог **вне репозитория** (`%TEMP%\ws1c_t12`) и проверены; после
проверки временные файлы удалены, в репозиторий не добавлялись.

Команды (сокращённо):

```powershell
gh release download v1.0.2.15 --dir $env:TEMP/ws1c_t12 --clobber
# Windows: FileVersion + --license-info --json через RedirectStandardOutput (WPF GUI)
Start-Process Workspace1C.exe -ArgumentList '--license-info','--json' -NoNewWindow -Wait `
  -PassThru -RedirectStandardOutput $tmp; (Get-Content $tmp -Raw | ConvertFrom-Json).data.proModules
# Linux: ELF-магия и строка версии
[System.IO.File]::ReadAllBytes($lin)[0..3]  # 7F 45 4C 46
```

Результат:

- **Windows `Workspace1C.exe`:**
  - `FileVersion = 1.0.2.15`;
  - `ProductVersion = 1.0.2.15+1e911f53b7918c2f2528129493ea573fe1daac4b`;
  - размер **85 889 806** байт; SHA-256 `7B0FB06AA2B3D28173DB92D51315CE4D9B172D24B007342D0692E050E868767F`;
  - `--license-info --json` → exit `0`, **`data.proModules = true`**;
  - в JSON присутствуют новые функции: **`IbasesDiagnostics` = true**, **`BspReports` = true**.
- **Linux `Workspace1C-linux-x64`:**
  - ELF-магия `7F 45 4C 46` (ELF x86-64);
  - размер **54 172 069** байт; SHA-256 `4649A77AB1CA66797F65B7AA967594FD86D7E19557EE1AFB32D892C7C47F1589`;
  - строка `1.0.2.15` присутствует в бинарных данных (ASCII — да).

SHA-256 скачанных ассетов совпадают с `digest` из GitHub Release (побайтовая идентичность).

## 5. Соблюдение правил релиза (T12.3)

1. **Версия увеличена ровно один раз и только последним числом.** `git show 1e911f53 --
   Workspace1C/Workspace1C.csproj` показывает единственную правку четырёх свойств
   `1.0.2.14 → 1.0.2.15` (`Version`/`AssemblyVersion`/`FileVersion`/`InformationalVersion`).
   История файла: `1e911f53` (1.0.2.15) ← `f30c87e1` (1.0.2.14) ← … — прежний инкремент был в
   предыдущем цикле. Текущее состояние: все 4 свойства = `1.0.2.15`.
2. **Порядок публикации ПРО → публичный → тег соблюдён** (по датам коммитов):
   - ПРО-коммит `2f5cdf1` — «ПРО 1.0.2.15: модули IbasesDiagnostics и BspReports», **2026-12-12 23:40:14 +0300**;
   - публичный коммит `1e911f53` — «ПРО 1.0.2.15: проверка ibases.v8i и доп. отчёты/обработки БСП; версия 1.0.2.15», **2026-12-12 23:42:04 +0300**;
   - тег `v1.0.2.15` / GitHub Release — **2026-12-12T20:46:05Z** (= 23:46:05 +0300).
   ПРО раньше публичного, публичный раньше тега/релиза.
3. **Ровно один исполняемый файл на платформу.** В релизе ровно два ассета — `Workspace1C.exe`
   (Windows) и `Workspace1C-linux-x64` (Linux).
4. **Ровно одна новость в Telegram** (см. §8) — один вызов `sendMessage` из CI, `ok:true`.
5. **Issues не закрывались.** `gh issue list --repo sivatorov/Workspace1C --state open` → **2**
   открытых (#209, #195) — счётчик не уменьшался; последнее закрытие среди Issues — **#208**
   (предыдущий цикл 1.0.2.13). Операции закрытия в этом цикле не выполнялись.

## 6. Документация

- **CHANGELOG.md:** добавлена секция `## [1.0.2.15] — 2026-12-12` (Добавлено / Изменено /
  Важно для пользователей / Версия).
- **README.md:** бейдж и текст версии `1.0.2.14 → 1.0.2.15`; раздел «Что нового в 1.0.2.15».
- **Заметки релиза:** [`rel_notes_1.0.2.15.md`](rel_notes_1.0.2.15.md).
- **Текст новости Telegram:** [`docs/_telegram_msg_v1.0.2.15.txt`](docs/_telegram_msg_v1.0.2.15.txt).
- **План цикла:** [`docs/plans/plan-1.0.2.15.md`](docs/plans/plan-1.0.2.15.md).
- **Итоговый отчёт:** [`final-report-1.0.2.15.md`](final-report-1.0.2.15.md) (этот файл).

## 7. Сборки и тесты

- **Windows (WPF, single-file):** `dist/win-x64/Workspace1C.exe` — 0 ошибок; `FileVersion = 1.0.2.15`.
- **Linux (Avalonia, single-file):** `dist/linux-x64/Workspace1C` — 0 ошибок; кросс-компиляция
  `-p:ForceLinux=true`.
- **Тесты ядра:** **9679/9679** (0 падений).
- **Тесты ПРО:** **309/309** (0 падений).
- Обе сборки выполнены с модулями ПРО (`PRO_MODULES`; путь `g:/h/Workspace1C/Workspace1C.Pro/src/`).

## 8. Telegram

- Источник текста: [`docs/_telegram_msg_v1.0.2.15.txt`](docs/_telegram_msg_v1.0.2.15.txt);
  payload **1501** байт / **925** символов (≤ 4096).
- Канал `-1004425443528`; отправлено релизным CI (job `release`, шаг «Новость в Telegram») —
  ровно **одно** сообщение: `Telegram HTTP 200`, **`"ok":true`**. Ручной отправки и дублей нет.

## 9. Релизный CI

- Workflow [`release.yml`](.github/workflows/release.yml) — run **`49023882193`**, событие `push`
  по тегу `v1.0.2.15`, `headSha = 1e911f53…`, итог **success**. Все job'ы зелёные:
  - «Проверка входных параметров сборки» ✓;
  - «Windows (WPF, single-file)» ✓ (в т.ч. «Проверка модулей ПРО в Windows-бинаре» ✓);
  - «Linux (Avalonia, single-file)» ✓ (в т.ч. «Проверка модулей ПРО в Linux-бинаре» ✓,
    «Смок-тест запуска Linux-бинаря» ✓);
  - «GitHub Release» ✓ («Публикация релиза» ✓, «Новость в Telegram» ✓).

## 10. Проблемы и ограничения

- **Реальный запуск Linux-бинаря локально невозможен** (нет Linux-хоста) — проверены метаданные
  и ELF-магия; запуск (smoke под `xvfb`) выполняет релизный CI (success).
- **GUI-смок Windows** ограничен средой (single-instance); функциональная проверка бинарника
  (`--license-info --json`) — успех.
- Функция **(б)** `BspReports` доступна только на Windows (COM); на Linux — подсказка.
- Временные артефакты проверки (`_*.ps1`, `%TEMP%\ws1c_t12`) удалены; в репозиторий не добавлены.

## Итог

Цикл **1.0.2.15** полностью завершён. Релиз `v1.0.2.15` — **latest**, `isPrerelease=false`, ровно
два ассета (`Workspace1C.exe`, `Workspace1C-linux-x64`) на коммите `1e911f53`; ассеты соответствуют
версии (`FileVersion=1.0.2.15`) и редакции ПРО (`proModules=true`, обе новые функции);
одна новость в Telegram (`ok:true`); Issues не закрыты (2 открытых — #209, #195).

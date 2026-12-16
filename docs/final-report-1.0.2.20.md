# Итоговый отчёт автономного цикла — Workspace 1C 1.0.2.20

> Дата релиза: **2026-12-16**. Ветка `main`. Репозиторий: https://github.com/sivatorov/Workspace1C

## 1. Общая информация

- **Исходная версия:** 1.0.2.19 (последний релиз на момент старта — `v1.0.2.19`, published 2026-12-16T08:33:42Z).
- **Новая версия:** **1.0.2.20** (плановое увеличение BUILD `19 → 20`; PATCH не менялся; `BUILD = 20 ∈ [1..99]` — автокоррекция п.9.2 не требовалась).
- **Найдено открытых Issues:** 2.
- **Дата релиза:** 2026-12-16.

## 2. Обработка Issues

- Всего найдено открытых: **2**.
- Успешно реализовано: **1** (#217 — подпункты 217.B/C/D).
- Пропущено (последний комментарий от `sivatorov`): **1** (#216).
- Заблокировано: **0**.
- Требует уточнения: **1** (#217.A — NEEDS_CLARIFICATION).

| # | Название | Автор | Последний автор | Статус | Вариант |
|---|----------|-------|-----------------|--------|---------|
| 217 | окно Серверы 1С — ошибки интерфейса | RafaIS | RafaIS (2026-12-16T10:01:11Z) | READY → DONE (B/C/D); 217.A NEEDS_CLARIFICATION | Б |
| 216 | Запуск и перезапуск | 7OH | sivatorov (2026-12-16T07:28:26Z) | SKIPPED | — |

## 3. Реализованные изменения (Issue #217)

### 217.D — Сохранение параметров кластера падало с `--cluster-user`
- **Проблема:** кнопка «Сохранить изменения» (вкладка «Информация о кластере») вызывала `cluster update`, которой `BuildArguments` добавлял учётные данные кластера; rac репортёра завершался с кодом -1 («Ошибка разбора параметра: --cluster-user=Администратор»).
- **Что изменено:** команда `cluster update` включена в список «свободных от кредов» кластера (`isClusterInfo` → `isCredentialFree`, наряду с `cluster info`). Поведение `job`/`session` и состав `ClusterUpdateArgs` не изменены.
- **Файлы:** `Services/RacClient.cs`; тесты `Workspace1C.Tests/RacClientTests.cs`.
- **Тесты:** `BuildArguments_ClusterUpdate_OmitsClusterCredentials`, `BuildArguments_ClusterUpdatePositional_OmitsClusterCredentials`.
- **Результат:** сохранение параметров кластера не падает.

### 217.C — Рамка карточки DNS/IP/Пинг плохо видна в тёмной теме
- **Проблема:** ключ `BorderBrushColor` был корректен, но цвет `#334155` почти сливался с фоном карточки `#1E293B` (контраст ≈1.4:1).
- **Что изменено:** введена отдельная кисть `CardBorderColor`/`CardBorderBrush` (тёмная `#64748B`, светлая `#64748B`), применённая к карточке хоста. Глобальный `BorderColor` не менялся.
- **Файлы:** `Themes/DarkTheme.xaml`, `Themes/LightTheme.xaml`, `Themes/DarkTheme.axaml`, `Themes/LightTheme.axaml`, `Views/NetworkDiagnosticsWindow.xaml`, `Views/NetworkDiagnosticsWindow.Avalonia.cs`.
- **Тесты:** `Issue217FollowupTests` (наличие кисти в темах; контраст ≥ 3:1).
- **Результат:** контраст тёмная ≈3.07:1, светлая ≈4.76:1 (≥ 3:1).

### 217.B — Не сохранялись размер окна и интервал автообновления
- **Проблема:** окно «Серверы 1С» сохраняло только флаг максимизации и ширины колонок; размер и настройки автообновления терялись.
- **Что изменено:** добавлены поля `ServerMonitorWindowWidth/Height`, `ServerMonitorAutoRefreshEnabled` (дефолт `true`), `ServerMonitorAutoRefreshIntervalSeconds` (нормализация `<=0 → 5`); `WindowSizeStore` расширен видом `ServerMonitor`; восстановление/сохранение размера и настроек автообновления в обеих оболочках; приведение интервала к набору {5,10,15,30,60}.
- **Файлы:** `Models/AppSettings.cs`, `Services/WindowSizeStore.cs`, `ViewModels/ServerMonitorViewModel.cs`, `Views/ServerMonitorWindow.xaml.cs`, `Views/ServerMonitorWindow.Avalonia.cs`.
- **Тесты:** `Issue217FollowupTests` (нормализация, round-trip JSON, `WindowSizeStore`), `ServerMonitorViewModelTests` (интервал/переключатель, `SnapAutoRefreshIntervalSeconds`).
- **Результат:** размер окна и настройки автообновления сохраняются и восстанавливаются.

### 217.A — Таблица вкладки «Сеансы» не растягивается по окну — NEEDS_CLARIFICATION
- По коду вкладка «Сеансы» структурно идентична «Соединениям» (`DockPanel` + `DataGrid`, заполняющий область); дефект растягивания не воспроизводится. Изменения не вносились (правило: не принимать решений, способных неправильно изменить поведение). В комментарии к #217 запрошены скриншот и шаги воспроизведения.

## 4. Документация

- **CHANGELOG.md:** добавлен раздел `## [1.0.2.20] — 2026-12-16` (#217: 217.D/C/B; пометка 217.A).
- **README.md:** бейдж и «актуальная версия» → 1.0.2.20; раздел «Что нового в 1.0.2.20».
- **rel_notes_1.0.2.20.md:** заметки релиза.
- **docs/_telegram_msg_v1.0.2.20.txt:** текст единственной новости Telegram.
- **RELEASE_PROGRESS.md:** журнал цикла 1.0.2.20 (реестр, этапы 1–17).

## 5. Сборки

- **Windows** (WPF, self-contained single-file, win-x64): `Workspace1C.exe` — 85 901 302 Б (≈82.22 MB); `FileVersion`/`ProductVersion` = 1.0.2.20; `proModules=true`; smoke-тест — окно открылось (**SMOKE OK**). Ассет релиза: https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.20/Workspace1C.exe
- **Linux** (Avalonia, self-contained single-file, linux-x64, кросс-сборка): `Workspace1C-linux-x64` — 54 181 221 Б (≈51.94 MB); ELF 64-bit; `proModules=true`; smoke-тест CI на Ubuntu (`xvfb-run`) — success. Ассет релиза: https://github.com/sivatorov/Workspace1C/releases/download/v1.0.2.20/Workspace1C-linux-x64

## 6. GitHub

- **Коммит кода/документации/версии:** `ea3fd22353482d92538bd4bb10d0fa2262586c2e` (21 файл, +788/−13) — https://github.com/sivatorov/Workspace1C/commit/ea3fd22353482d92538bd4bb10d0fa2262586c2e
- **Push `main`:** `df20127d..ea3fd223`.
- **Git tag:** аннотированный `v1.0.2.20`.
- **GitHub Release:** `v1.0.2.20` (Latest) — https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.2.20 (имя «Workspace 1C 1.0.2.20», published 2026-12-16T11:58:24Z).
- **CI:** прогон `release.yml` `49790023418` — **success** (после перезапуска флейка `xvfb-run` на Linux-смок-тесте): jobs windows/linux/release.
- **Комментарии в Issues:** 1 добавлен (#217 — https://github.com/sivatorov/Workspace1C/issues/217#issuecomment-7769998725); #216 не комментировался.
- **Issues остались открытыми** (#217 — OPEN). Закрытие — за владельцем.

## 7. Telegram

- Новость опубликована **ровно один раз** релизным CI (шаг «Новость в Telegram»): **Telegram HTTP 200**, **`"ok":true`**.
- Канал: `-1004425443528`. Текст: `docs/_telegram_msg_v1.0.2.20.txt` (844 байта, 524 символа). Дубликатов нет.

## 8. Проблемы и ограничения

- **217.A** — NEEDS_CLARIFICATION: дефект растягивания таблицы «Сеансы» по коду не воспроизводится; требуется уточнение репортёра.
- **Linux smoke-тест** — запуск бинаря на Windows невозможен; проверка выполняется CI на Ubuntu (`xvfb-run`). Первичная попытка CI упала из-за флейка `xvfb-run` (`problem while cleaning up temporary directory`, код 5) — не падение приложения; job'ы перезапущены, повторный прогон успешен.
- Требует участия владельца: закрытие Issues; при необходимости — уточнение по 217.A.

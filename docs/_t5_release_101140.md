# T5 — публикация релиза 1.0.1.140

Краткий отчёт о коммите, теге, CI-прогоне и опубликованном GitHub Release.

## Коммит и тег

| Параметр | Значение |
|---|---|
| Ветка | `main` |
| Коммит релиза | `8290f912` — «Release 1.0.1.140: глиф кнопки окна (#188) и тёмный заголовок дочерних окон (#179)» |
| Тег | `v1.0.1.140` (аннотированный, «Workspace1C 1.0.1.140»), указывает на `8290f912` |
| Push | `origin/main`: `c60412e0..8290f912`; тег отправлен отдельно |

В коммит вошли: исправления #188 (`WindowControlGlyphPolicy` + синхронизация глифа) и
#179 (раннее применение тёмного заголовка дочерних окон, WPF и Avalonia), новые тесты
`Issue188WindowControlGlyphTests` и `Issue179ChildWindowCaptionTests`, бамп версии до
`1.0.1.140` в `Workspace1C.csproj`, `README.md`, `CHANGELOG.md`, `rel_notes_1.0.1.140.md`,
`plans/plan-v1.0.1.140.md` и логи сборки/проверок T4 в `docs/`. Бинарные артефакты
(`bin/`, `obj/`, `dist/`, `_rel_*`), логи вне `docs/` и временные файлы не коммитились
(покрыты `.gitignore` или добавлены выборочно).

## CI-прогон

| Параметр | Значение |
|---|---|
| Workflow | `Публикация релиза` (`.github/workflows/release.yml`) |
| Run ID | `46623124917` |
| Событие | `push` тега `v1.0.1.140` |
| Запуск | 2026-12-01T10:05:50Z |
| Итог | `success` |
| Job `windows` | ✅ Windows (WPF, single-file) — 2m22s |
| Job `linux` | ✅ Linux (Avalonia, single-file) — 1m45s |
| Job `release` | ✅ GitHub Release — 21s (включая шаг «Новость в Telegram») |

## GitHub Release

| Параметр | Значение |
|---|---|
| URL | https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.140 |
| Название | `Workspace 1C 1.0.1.140` |
| `isDraft` | `false` |
| `isPrerelease` | `false` |
| `/releases/latest` | указывает на `v1.0.1.140` (tag_name = `v1.0.1.140`) |

### Ассеты CI

| Ассет | Размер (байт) | Размер (MiB) | SHA-256 |
|---|---:|---:|---|
| `Workspace1C.exe` | 85 643 971 | 81.68 | `b8a5a473f4da72aa991de27a8d8a007b98e1f8755d76718820d6456d0f99a6d6` |
| `Workspace1C-linux-x64` | 53 928 231 | 51.43 | `69a02a63af7b25b2754566846dd594a1a7249d72c547c374eec67f0932a8f4c8` |

Ссылки на скачивание:

- https://github.com/sivatorov/Workspace1C/releases/download/v1.0.1.140/Workspace1C.exe
- https://github.com/sivatorov/Workspace1C/releases/download/v1.0.1.140/Workspace1C-linux-x64

### Локальные проверочные сборки (T4)

Для сверки: локальные single-file сборки из `_rel_101140/` (в релиз не попадают — CI
пересобрал заново):

| Файл | Размер (байт) | SHA-256 |
|---|---:|---|
| `Workspace1C.exe` | 85 754 129 | `5EFFD8544D038A1B9D8B7FC4E5D8247CD0B2D22BEBBBCADA4ADD60415FC93E21` |
| `Workspace1C-linux-x64` | 54 033 261 | `198E86F71231F7EC6A74C24B29B52D9DE79F95ACD346D7498B732FBDFEABFE85` |

Побайтовое совпадение single-file сборок между запусками не гарантируется, поэтому
размеры и хеши CI-ассетов отличаются от локальных — это ожидаемо.

## Примечания

- Шаг workflow «Новость в Telegram» выполнился (job `release` — ✅): CI отправил новость
  о релизе в канал проекта. Ручной Telegram-пост по-прежнему выполняется отдельно в T6.
- Issues #179, #188, #189 **не закрывались**; комментарии публикуются отдельно в T7.
- Повторное создание тега не потребовалось: workflow прошёл с первого раза.

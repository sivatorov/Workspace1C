# T10 — финальная сверка релиза 1.0.1.142

- Дата сверки (UTC): 2026-12-02T07:10:48Z — 07:13Z
- Репозиторий: `sivatorov/Workspace1C`, ветка `main`
- Релизный коммит: `edadc00b7bcd9eaa8ba398edb031df248e64cf44`
  (`Fix 1.0.1.142: подсказка кнопки окна «Свернуть в окно» (issue #192)`)
- Тег: `v1.0.1.142` → `edadc00b7bcd9eaa8ba398edb031df248e64cf44`
- HEAD на момент сверки: `edadc00b7bcd9eaa8ba398edb031df248e64cf44`
- URL релиза: https://github.com/sivatorov/Workspace1C/releases/tag/v1.0.1.142
- `publishedAt`: 2026-12-02T06:57:00Z (prerelease=false)

## 1. Сверка по пунктам T0–T9

| Пункт | Статус | Доказательство |
|---|---|---|
| T0. Исходное состояние | ✅ | `git status --porcelain`: отслеживаемое дерево чистое (только untracked служебные файлы, см. §4); HEAD = релизный коммит |
| T1. Анализ issue #192 | ✅ | Симптом подтверждён: статический `ToolTip="Window.Maximize"` у `MaximizeButton` в `Views/MainWindow.xaml`; в Avalonia подсказка не обновлялась при смене `WindowState` |
| T2. Локализация `Window.RestoreInWindow` | ✅ | Ключ «Свернуть в окно» (ru) / «Restore Down» (en) добавлен; `Window.Restore`/`Window.Maximize` сохранены |
| T3. WPF: обновление подсказки | ✅ | `SyncWindowControlGlyphs` обновляет `ToolTip` по `WindowState` (`Maximized` → «Свернуть в окно», `Normal` → «Развернуть», `Minimized` не сбрасывает) |
| T4. Avalonia: обновление подсказки | ✅ | `WindowControlButton.UpdateGlyph` обновляет подсказку по тому же правилу; версия в `Workspace1C.csproj` = `1.0.1.142` |
| T5. Тесты | ✅ | Новый `Issue192WindowTooltipTests` — 7 проверок; полный прогон 8960/8960 (по комментарию в #192) |
| T6. Сборка артефактов | ✅ | Локальные `_rel_101142/Workspace1C.exe` и `_rel_101142/Workspace1C-linux-x64`; `FileVersion` = `1.0.1.142`, в Linux-бинаре строка `1.0.1.142` найдена; размеры/SHA-256 — §2 |
| T7. Commit, push, тег, GitHub Release | ✅ | CI run `46828349896` (headSha `edadc00b…`) — conclusion `success`; job «GitHub Release» `143279820532` success; релиз опубликован 2026-12-02T06:57:00Z, 2 ассета |
| T8. Комментарий в #192 без закрытия | ✅ | Комментарий `https://github.com/sivatorov/Workspace1C/issues/192#issuecomment-7337651213` (id 7337651213, sivatorov, 2026-12-02T06:59:54Z), state issue = `OPEN` |
| T9. Новость в Telegram (один раз) | ✅ | CI, job `143279820532`, шаг «Новость в Telegram»: `Telegram HTTP 200`, `"ok":true`, 2026-12-02T06:57:01Z, chat `-1004425443528`. Повторной отправки не было |

## 2. Итоговые артефакты

### 2.1 Локальные артефакты `_rel_101142` (совпадают с README/rel_notes)

| Файл | Размер, байт | SHA-256 | Версия |
|---|---|---|---|
| `Workspace1C.exe` | 85 755 278 | `745E9EF78F2CECDCCCDA9A25203637BAE5ED656344D54E818E319D43611A5615` | `FileVersion` = 1.0.1.142, `ProductVersion` = 1.0.1.142+cc88f8d9… |
| `Workspace1C-linux-x64` | 54 034 093 | `F57DA5FEB9393BD3E243F60D81BD806E7A9DFCAF8442EA8B962AE81E95AB6403` | строка `1.0.1.142` в бинаре |

### 2.2 Ассеты GitHub-релиза `v1.0.1.142` (собраны CI из тега)

| Ассет | Размер, байт | digest (sha256) |
|---|---|---|
| `Workspace1C.exe` | 85 645 224 | `c38eab99d62a5053577ba80db7ff1fe466ba5dd81be7fc803a877f0f7d696c9d` |
| `Workspace1C-linux-x64` | 53 928 295 | `8c5266c2635ae1ebbe9f44cbdde932ea937b2459c84301d7df71fffa5bcfda1d` |

### 2.3 Расхождение (зафиксировано, релиз не переписывался)

| Ассет | README / rel_notes (локальная сборка T6) | Ассет релиза (CI) | Разница |
|---|---|---|---|
| `Workspace1C.exe` | 85 755 278 байт, `745E9EF7…5615` | 85 645 224 байт, `c38eab99…6c9d` | −110 054 байта, SHA-256 не совпадает |
| `Workspace1C-linux-x64` | 54 034 093 байта, `F57DA5FE…6403` | 53 928 295 байт, `8c5266c2…1d1d` | −105 798 байт, SHA-256 не совпадает |

Причина расхождения — ассеты релиза собираются CI из тега в окружении GitHub Actions,
а не копируются из локальной сборки T6, поэтому бинарно отличаются (размер/SHA-256).
Оба ассета присутствуют, имеют ожидаемые имена, версия в локальных артефактах `1.0.1.142`.
Релиз **не переписывался**, тег **не пересоздавался**. Рекомендация на будущее: в README/rel_notes
указывать SHA-256 именно CI-ассетов либо явно помечать, что хэши относятся к локальной сборке.

## 3. Версии

| Источник | Значение |
|---|---|
| `Workspace1C/Workspace1C/Workspace1C.csproj` | `Version` / `AssemblyVersion` / `FileVersion` = `1.0.1.142` (4 поля) |
| `Workspace1C/README.md` | бейдж и тексты — `1.0.1.142` |
| `Workspace1C/CHANGELOG.md` | раздел `## [1.0.1.142] — 2026-12-02` |
| `Workspace1C/rel_notes_1.0.1.142.md` | `Workspace 1C 1.0.1.142` |
| Локальный `Workspace1C.exe` | `FileVersion` = `1.0.1.142` |
| Локальный `Workspace1C-linux-x64` | строка `1.0.1.142` в бинаре |

## 4. Git-состояние

- `git -C Workspace1C status --porcelain`: отслеживаемых изменений нет; присутствуют только
  untracked служебные логи/черновики (`docs/_build_*`, `docs/_comment_*`, `docs/_issue*`,
  `docs/_t*`, `_t13_*`, `issue*.json`, `*.log` и т. п.).
- `git -C Workspace1C log -1 --oneline` → `edadc00b Fix 1.0.1.142: подсказка кнопки окна «Свернуть в окно» (issue #192)`
- `git -C Workspace1C rev-list -n 1 v1.0.1.142` → `edadc00b7bcd9eaa8ba398edb031df248e64cf44`
- `git -C Workspace1C rev-parse HEAD` → `edadc00b7bcd9eaa8ba398edb031df248e64cf44`

## 5. Issues

| Issue | State | Последний комментарий | Действия T10 |
|---|---|---|---|
| #192 | OPEN | id 7337651213, sivatorov, 2026-12-02T06:59:54Z, про 1.0.1.142 | не закрывался, не комментировался |
| #191 | OPEN | id 7314420772, sivatorov, 2026-12-01T14:32:11Z (про 1.0.1.141) | новых комментариев нет |
| #189 | OPEN | id 7314434142, sivatorov, 2026-12-01T14:32:41Z (про 1.0.1.141) | новых комментариев нет |

## 6. Telegram

- Сообщение в канал `-1004425443528` о `v1.0.1.142` отправлено **CI один раз**
  (run `46828349896`, job `143279820532`, шаг «Новость в Telegram», 2026-12-02T06:57:01Z).
- Подтверждение: `Telegram HTTP 200`, `"ok":true`, conclusion шага `success`.
- **Telegram: отправлено CI 1 раз, дубля нет.** Повторная отправка не выполнялась.

## 7. Итог T10

- Релиз `v1.0.1.142` актуален, тег указывает на релизный коммит `edadc00b7bcd9eaa8ba398edb031df248e64cf44`.
- Версия `1.0.1.142` во всех источниках и локальных артефактах.
- Ассеты релиза: 2 (`Workspace1C.exe`, `Workspace1C-linux-x64`); размеры/SHA-256 отличаются
  от локальной сборки T6 (см. §2.3) — расхождение зафиксировано, релиз не изменялся.
- Issue #192 открыт; #191 и #189 открыты, без новых комментариев.
- Telegram — ровно 1 отправка CI, дубля нет.

**T10 завершена, релиз 1.0.1.142 выпущен.**

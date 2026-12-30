#if LINUX
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Workspace1C.Localization;
using Workspace1C.Models;

namespace Workspace1C.Services
{
    /// <summary>
    /// Подсистема автоматического обновления (Linux/Avalonia). Запускает фоновую проверку
    /// новых версий через <see cref="GitHubReleaseService"/>, показывает диалог «Доступна новая
    /// версия» (через <see cref="IDialogService"/>) и по подтверждению скачивает self-contained
    /// single-file бинарник <c>Workspace1C</c>. Установка выполняется отдельным
    /// сценарием-помощником, который дожидается завершения основного процесса, заменяет
    /// целевой исполняемый файл и при необходимости перезапускает приложение (issue #161).
    /// </summary>
    public sealed class UpdateService : IAppUpdateService
    {
        /// <summary>Сколько ждать ответа на запрос прав администратора (PolicyKit).</summary>
        private static readonly TimeSpan PrivilegedUpdateTimeout = TimeSpan.FromMinutes(3);

        /// <summary>
        /// Таймаут чтения ТЕЛА ответа при загрузке бинарника обновления (issue #89,
        /// 1.0.1.11): ранее заимствовался <c>HttpClient.Timeout</c> (таймаут на весь
        /// запрос) — для 50+ МБ на медленном канале его могло не хватить, загрузка
        /// молча обрывалась и установка падала. Явный generous-таймаут на тело.
        /// </summary>
        private static readonly TimeSpan BodyDownloadTimeout = TimeSpan.FromMinutes(15);

        /// <summary>Каталог этого запуска для загрузки и временных сценариев обновления.</summary>
        private static string? _updateDirectory;

        /// <summary>Признак того, что цепочка диалогов обновления уже идёт.</summary>
        private int _updateInProgress;

        /// <summary>
        /// Текст ошибки последней валидации скачанного файла (issue #89): null — файл
        /// валиден либо последняя загрузка не доходила до валидации. Используется
        /// вызывающими точками, чтобы вместо общей «не удалось скачать обновление»
        /// показать понятную ошибку «скачан файл для другой ОС» с подсказкой ручной
        /// установки и ссылкой на страницу выпуска.
        /// </summary>
        private string? _downloadValidationMessage;

        /// <summary>Ключ локализации заголовка окна результата проверки обновлений (issue #23):
        /// «Проверка обновлений», единый для всех исходов (ошибка/актуально/сбой загрузки).</summary>
        private const string CheckResultTitleKey = "Updates.CheckTitle";

        /// <summary>
        /// Возвращает каталог для скачанного бинарника и сценариев обновления, один на запуск
        /// приложения. Сценарий обновления установки в системном каталоге исполняется от имени
        /// root через pkexec, поэтому путь к нему не должен быть предсказуем и доступен на
        /// запись другим пользователям машины: иначе содержимое можно подменить между записью
        /// и запуском. <see cref="Directory.CreateTempSubdirectory"/> создаёт каталог со
        /// случайным именем и правами 0700 сразу, без промежуточного состояния и без
        /// переиспользования чужого каталога с известным именем.
        /// </summary>
        private static string EnsureUpdateDirectory()
        {
            var existing = _updateDirectory;
            if (existing is not null && Directory.Exists(existing))
                return existing;

            var dir = Directory.CreateTempSubdirectory("cm-update-").FullName;
            _updateDirectory = dir;
            return dir;
        }

        /// <summary>
        /// Оставляет в ключе версии только символы, безопасные для имени файла:
        /// буквы, цифры, точка, дефис и подчёркивание; остальные заменяются на «_».
        /// Пустой ключ даёт «unknown».
        /// </summary>
        private static string SanitizeKey(string? key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return "unknown";

            var chars = key.Trim()
                .Select(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' ? c : '_')
                .ToArray();
            return new string(chars);
        }

        private readonly GitHubReleaseService _gitHub;
        private readonly IDialogService _dialogs;
        private readonly INotificationService _notifications;
        private readonly PendingUpdateStore _pendingUpdate;
        private readonly HttpClient _http;

        /// <summary>
        /// Флаг «автоматически обновлять приложение без подтверждения». Если включён —
        /// при обнаружении новой версии она скачивается и применяется молча (без диалога)
        /// через <see cref="DownloadAndInstallAutoAsync"/>; если выключен — показывается
        /// диалог с вопросом о применении. Значение сохраняется из настроек при старте
        /// (в App.OnFrameworkInitializationCompleted).
        /// <para>Устаревший способ управления (issue #116): новые точки входа используют
        /// <see cref="ApplyUpdateMode(AppUpdateMode)"/>; флаг оставлен для совместимости
        /// (SchedulerService и прежние вызовы), синхронизирован с <see cref="Mode"/>.</para>
        /// </summary>
        public bool AutoUpdateEnabled { get; set; } = true;

        /// <summary>
        /// Текущий режим обновления приложения (issue #116). Управляет поведением
        /// фоновой (<see cref="CheckForUpdatesAsync"/>) и ручной
        /// (<see cref="CheckForUpdatesManualAsync"/>) проверок.
        /// </summary>
        public AppUpdateMode Mode { get; private set; } = AppUpdateMode.InstallOnStartup;

        /// <summary>
        /// Устанавливает режим обновления (issue #116). Для <see cref="AppUpdateMode.InstallOnStartup"/>
        /// также ставит устаревший флаг <see cref="AutoUpdateEnabled"/>, с тем же
        /// ограничением виртуализации/программного рендера (issue #153), что и раньше:
        /// там обновление всегда идёт через вопрос пользователю.
        /// </summary>
        public void ApplyUpdateMode(AppUpdateMode mode)
        {
            Mode = mode;
            AutoUpdateEnabled = mode == AppUpdateMode.InstallOnStartup
                && !(LinuxRendering.Virtualized || LinuxRendering.SoftwareRender);
            // issue #116 п.2 (v1.0.1.49): при смене режима пересоздаём таймер
            // периодической проверки (Manual — таймер не работает).
            RestartIntervalTimer();
        }

        // ---- Периодическая проверка обновлений (issue #116 п.2, v1.0.1.49) ----

        private System.Threading.Timer? _intervalTimer;
        private int _intervalMinutes;
        private int _periodicCheckBusy;

        // ---- Issue #116 (17.11.2026): уведомления и перекачивание более новой версии ----

        /// <summary>Счётчик выполняющихся действий пользователя с обновлением (ручная
        /// проверка, диалог). Пока он больше нуля, фоновые проверки НЕ показывают
        /// системное уведомление «Доступна новая версия».</summary>
        private int _userActionDepth;

        /// <summary>Тег релиза, который пользователь уже увидел в ручном действии.</summary>
        private string? _userActionReleaseTag;

        /// <summary>Тег релиза, о котором уже показано фоновое уведомление (без повторов).</summary>
        private string? _lastNotifiedReleaseTag;

        /// <summary>1 — фоновая загрузка обновления уже идёт: параллельно вторую не
        /// запускаем (issue #116, комментарий 7OH от 17.11.2026 14:30).</summary>
        private int _backgroundDownloadBusy;

        /// <summary>Релиз, который нужно скачать после завершения текущей фоновой
        /// загрузки (если за время загрузки вышла ещё более новая версия).</summary>
        private ReleaseInfo? _pendingBackgroundDownload;

        /// <summary>
        /// Устанавливает периодичность фоновой проверки обновлений (issue #116 п.2):
        /// 0 — только при запуске и вручную (таймер выключен), положительное значение —
        /// минуты между проверками. Пересоздаёт таймер.
        /// </summary>
        public void ApplyInterval(int minutes)
        {
            _intervalMinutes = Math.Max(0, minutes);
            RestartIntervalTimer();
        }

        private void RestartIntervalTimer()
        {
            _intervalTimer?.Dispose();
            _intervalTimer = null;
            if (_intervalMinutes <= 0 || Mode == AppUpdateMode.Manual)
                return;
            var period = TimeSpan.FromMinutes(_intervalMinutes);
            _intervalTimer = new System.Threading.Timer(_ => RunPeriodicCheck(), null, period, period);
        }

        /// <summary>
        /// Тик периодической проверки (issue #116 п.2). Guard от спама: режим Manual
        /// не проверяется; пока найденный релиз не обработан (<see cref="AvailableRelease"/>
        /// заполнен) — повторно не спамим. Исключение — режим «Загружать с предложением
        /// установки»: проверка продолжается и после того, как версия найдена/скачана,
        /// иначе приложение «застревало» на первой скачанной версии и не замечало
        /// выпущенные позже (issue #116, комментарий 7OH от 17.11.2026 14:30).
        /// Предыдущая проверка не перекрывается.
        /// </summary>
        private async void RunPeriodicCheck()
        {
            if (Mode == AppUpdateMode.Manual)
                return;
            if (AvailableRelease is not null && Mode != AppUpdateMode.DownloadAskInstall)
                return;
            if (System.Threading.Interlocked.CompareExchange(ref _periodicCheckBusy, 1, 0) != 0)
                return;
            try
            {
                Console.WriteLine("[updates] Периодическая проверка обновлений запущена");
                await CheckForUpdatesAsync().ConfigureAwait(false);
            }
            catch
            {
                // Фоновая проверка не должна ронять таймер.
            }
            finally
            {
                System.Threading.Interlocked.Exchange(ref _periodicCheckBusy, 0);
            }
        }

        /// <summary>
        /// Ставит флаг автообновления по настройке пользователя. Устаревшая обёртка
        /// (issue #116): режим сводится к паре «InstallOnStartup / DownloadAskInstall».
        /// Вызывается при старте и при сохранении настроек: службу обслуживает и кнопка
        /// «Проверить обновления», поэтому значение не должно отставать от настроек
        /// до перезапуска.
        /// </summary>
        public void ApplyAutoUpdatePolicy(bool autoUpdateEnabled)
            => ApplyUpdateMode(autoUpdateEnabled
                ? AppUpdateMode.InstallOnStartup
                : AppUpdateMode.DownloadAskInstall);

        /// <summary>
        /// Релиз, доступный для установки (issue #116): заполняется фоновой и ручной
        /// проверками при обнаружении новой версии, сбрасывается, когда новой версии нет
        /// либо обновление успешно применено. Используется подвалом главного окна
        /// для показа ссылки «Обновить».
        /// </summary>
        public ReleaseInfo? AvailableRelease { get; private set; }

        /// <summary>Событие смены <see cref="AvailableRelease"/> (вызывается из фонового потока;
        /// подписчик обязан сам перейти в UI-поток).</summary>
        public event Action? AvailableReleaseChanged;

        /// <summary>Обновляет состояние «доступна новая версия» и уведомляет подписчиков.</summary>
        private void SetAvailableRelease(ReleaseInfo? release)
        {
            if (ReferenceEquals(AvailableRelease, release))
                return;
            // Та же версия, полученная повторной фоновой проверкой: объект обновляем,
            // но событие не поднимаем — иначе подвал мигал бы на каждом интервале.
            if (AvailableRelease is not null && release is not null
                && string.Equals(AvailableRelease.TagName, release.TagName, StringComparison.Ordinal))
            {
                AvailableRelease = release;
                return;
            }
            AvailableRelease = release;
            try { AvailableReleaseChanged?.Invoke(); }
            catch { /* подписчик не должен ронять проверку обновлений */ }
        }

        /// <summary>
        /// Пересчитывает доступность кэшированного релиза БЕЗ сети (issue #129): после
        /// переключения галки «Считать версию прошлой» эффективная версия меняется, и
        /// ранее найденный релиз (равный реальной сборке) должен снова предлагаться,
        /// а переставший быть новее — сниматься с предложения. Возвращает true, если
        /// кэша нет и нужна фоновая проверка.
        /// </summary>
        public bool ReevaluateAvailability()
        {
            var current = AvailableRelease;
            var evaluation = UpdateAvailabilityLogic.Reevaluate(
                current,
                EffectiveVersionService.CurrentForUpdates,
                current is not null && IsSkipped(current));
            SetAvailableRelease(evaluation.Release);
            return evaluation.NeedsNetworkCheck;
        }

        /// <summary>
        /// Реакция на сохранение флагов диагностики (issue #129): при смене
        /// <see cref="TraceFlags.PrevVersionFlag"/> доступность обновления
        /// пересчитывается сразу; при отсутствии кэша планируется фоновая проверка.
        /// </summary>
        private void OnTraceSettingsSaved(TraceSettingsSavedEventArgs args)
        {
            if (args is null || !args.Contains(TraceFlags.PrevVersionFlag))
                return;
            try
            {
                if (ReevaluateAvailability())
                    _ = Task.Run(() => CheckForUpdatesAsync());
            }
            catch
            {
                // Пересчёт не должен ронять сохранение настроек.
            }
        }

        /// <summary>
        /// Проверяет, была ли версия релиза пропущена пользователем («Пропустить эту
        /// версию», issue #116). Пропуск действует, пока релиз не новее пропущенной
        /// версии (сравнение по компаратору версий <see cref="GitHubReleaseService.IsNewerThan"/>):
        /// «пропущена 1.0.1.48, вышла 1.0.1.49» — обновление снова предлагается.
        /// Issue #155: нераспознанная сохранённая версия ничего не блокирует.
        /// </summary>
        public bool IsSkipped(ReleaseInfo release)
            => UpdateManualCheckLogic.IsSkipped(release, LoadSkippedVersion());

        /// <summary>
        /// Записывает версию релиза как «пропущенную» (issue #116) и сбрасывает состояние
        /// «доступна новая версия» (ссылка «Обновить» в подвале главного окна скрывается).
        /// </summary>
        public void SkipVersion(ReleaseInfo release)
        {
            if (release is null)
                return;
            try
            {
                var repository = AppServices.TryGetService<IInfobaseRepository>();
                if (repository is not null)
                {
                    var settings = repository.LoadSettings();
                    settings.SkippedUpdateVersion = release.TagName?.Trim() ?? string.Empty;
                    repository.SaveSettings(settings);
                }
            }
            catch
            {
                // Не удалось сохранить пропуск — обновление просто предложится снова.
            }
            SetAvailableRelease(null);
        }

        /// <summary>
        /// Сбрасывает сохранённый пропуск версии (issue #155): вызывается, когда
        /// пользователь в диалоге явно выбрал «Обновить» (скачивание/установку).
        /// Последующие фоновые проверки больше не скрывают эту версию. Ошибки профиля
        /// не пробрасываются — как и в <see cref="SkipVersion"/>.
        /// </summary>
        public void ClearSkippedVersion()
        {
            try
            {
                var repository = AppServices.TryGetService<IInfobaseRepository>();
                if (repository is null)
                    return;
                var settings = repository.LoadSettings();
                if (string.IsNullOrWhiteSpace(settings.SkippedUpdateVersion))
                    return;
                settings.SkippedUpdateVersion = string.Empty;
                repository.SaveSettings(settings);
            }
            catch
            {
                // Не удалось очистить пропуск — не критично: диалог уже показан.
            }
        }

        /// <summary>Читает пропущенную версию из настроек; при ошибке — «ничего не пропущено».</summary>
        private static string? LoadSkippedVersion()
        {
            try
            {
                return AppServices.TryGetService<IInfobaseRepository>()?.LoadSettings().SkippedUpdateVersion;
            }
            catch
            {
                return null;
            }
        }

        // ---- Готовый к установке файл обновления (issue #116, v1.0.1.58) ----

        /// <summary>
        /// Релиз, установочный файл которого уже скачан и готов к установке (issue #116).
        /// Заполняется фоновой загрузкой режима «Загружать с предложением установки»
        /// (<see cref="StartBackgroundDownload"/>); сбрасывается при применении обновления.
        /// </summary>
        public ReleaseInfo? ReadyRelease { get; private set; }

        /// <summary>Путь к скачанному файлу обновления для <see cref="ReadyRelease"/>;
        /// null — готового файла нет.</summary>
        public string? ReadyFilePath { get; private set; }

        /// <summary>Событие смены состояния «файл обновления скачан и готов к установке»
        /// (вызывается из фонового потока; подписчик обязан сам перейти в UI-поток).</summary>
        public event Action? ReadyStateChanged;

        /// <summary>
        /// True — установочный файл этого релиза уже скачан и существует на диске
        /// (issue #116): состояние «готов к установке» отличается от «доступно
        /// обновление» (файл ещё не скачан).
        /// </summary>
        public bool IsReadyFor(ReleaseInfo? release)
        {
            if (release is null || ReadyRelease is null || ReadyFilePath is null)
                return false;
            if (!string.Equals(ReadyRelease.TagName, release.TagName, StringComparison.Ordinal))
                return false;
            try
            {
                return File.Exists(ReadyFilePath);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Обновляет состояние «файл обновления скачан» и уведомляет подписчиков.</summary>
        private void SetReadyState(ReleaseInfo? release, string? path)
        {
            if (ReferenceEquals(ReadyRelease, release)
                && string.Equals(ReadyFilePath, path, StringComparison.Ordinal))
                return;
            ReadyRelease = release;
            ReadyFilePath = path;
            try { ReadyStateChanged?.Invoke(); }
            catch { /* подписчик не должен ронять фоновую загрузку */ }
        }

        /// <summary>
        /// Запускает фоновую загрузку установочного файла релиза без подтверждения
        /// (issue #116, режим «Загружать с предложением установки»). Загрузка идёт через
        /// <see cref="DownloadNewBinaryAsync"/> — тот же путь, что и в режиме «Обновлять
        /// при запуске»: единый реестр фоновых загрузок, проверка размера/платформы,
        /// single-writer. Повторные вызовы при уже идущей или завершённой (готовой)
        /// загрузке того же релиза ничего не делают.
        /// <para>Graceful-ограничение Linux: из пакета AppImage самообновление
        /// невозможно — файл не скачивается, обновление остаётся ручным.</para>
        /// </summary>
        public void StartBackgroundDownload(ReleaseInfo release)
        {
            if (release is null)
                return;
            // Issue #116 (17.11.2026): перекачиваем только версию НОВЕЕ уже скачанной.
            // Та же или более старая версия (отставание GitHub API) готовый файл не трогает.
            if (!UpdateRedownloadPolicy.ShouldDownload(release, ReadyRelease, IsReadyFor(ReadyRelease)))
                return;
            if (IsReadyFor(release) || IsUpdateDownloadInProgress(release))
                return;
            if (string.IsNullOrWhiteSpace(release.DownloadUrl))
                return;

            var target = ResolveTargetBinary();
            if (target is null || IsRunningFromAppImage(target))
                return; // самообновление невозможно — файл скачивать бессмысленно

            // Параллельно две загрузки не запускаем: если одна уже идёт, запоминаем
            // самый новый релиз и начнём его сразу после завершения текущей.
            if (System.Threading.Interlocked.CompareExchange(ref _backgroundDownloadBusy, 1, 0) != 0)
            {
                System.Threading.Volatile.Write(ref _pendingBackgroundDownload, release);
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    var previousReadyPath = ReadyFilePath;
                    var (path, _) = await DownloadNewBinaryAsync(
                        release.DownloadUrl!, release.TagName, release.AssetSize)
                        .ConfigureAwait(false);
                    if (path is null)
                        return;

                    // Успешная загрузка: устаревший скачанный файл обновления
                    // больше не нужен (issue #116). При неудаче старый файл остаётся.
                    if (UpdateRedownloadPolicy.ShouldCleanup(previousReadyPath, path))
                        UpdateDownloadCleanup.RemoveStaleDownload(previousReadyPath, path);
                    SetReadyState(release, path);
                }
                catch
                {
                    // Фоновая загрузка не должна ронять приложение.
                }
                finally
                {
                    System.Threading.Interlocked.Exchange(ref _backgroundDownloadBusy, 0);
                    // Пока шла загрузка, мог выйти ещё более новый релиз — начинаем его.
                    var pending = System.Threading.Interlocked.Exchange(
                        ref _pendingBackgroundDownload, null);
                    if (pending is not null)
                        StartBackgroundDownload(pending);
                }
            });
        }

        /// <summary>
        /// Открывает диалог установки уже скачанного обновления (issue #116): без
        /// сетевой проверки — файл готов, остаётся только применить его. Клик по
        /// значку готовности в статус-баре.
        /// </summary>
        public Task OpenReadyInstallAsync()
        {
            var release = ReadyRelease;
            if (release is null || !IsReadyFor(release))
                return Task.CompletedTask;
            return ShowUpdateDialogAsync(release);
        }

        public UpdateService(
            GitHubReleaseService gitHub,
            IDialogService dialogs,
            INotificationService notifications,
            PendingUpdateStore pendingUpdate)
        {
            _gitHub = gitHub;
            _dialogs = dialogs;
            _notifications = notifications;
            // Маркер «запланировано уведомление об успешном обновлении» (issue #10).
            _pendingUpdate = pendingUpdate;

            // Issue #129: переключение галки «Считать версию прошлой» пересчитывает
            // доступность обновления сразу — без перезапуска приложения.
            TraceFlags.SettingsSaved += OnTraceSettingsSaved;

            _http = new HttpClient();
            // GitHub требует корректный User-Agent.
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Workspace1C/1.0");
            // Self-contained single-file бинарник может весить десятки МБ — таймаут больше, чем у API.
            _http.Timeout = TimeSpan.FromMinutes(20);
        }

        /// <summary>
        /// Проверяет наличие новой версии приложения. Если версия новее — показывает диалог
        /// обновления. Вызывается из фона; переход в UI-поток выполняется внутри через
        /// Dispatcher. Ошибки сети/парсинга и отображения диалога не всплывают наружу.
        /// </summary>
        public async Task CheckForUpdatesAsync()
        {
            try
            {
                var release = await _gitHub.GetLatestReleaseAsync().ConfigureAwait(false);
                if (release is null)
                    return;

                // Issue #129: сравнение с ЭФФЕКТИВНОЙ (понижённой) версией —
                // при включённом «Считать версию прошлой» обновление на реальную
                // сборку должно предлагаться.
                if (!GitHubReleaseService.IsNewerThan(release, EffectiveVersionService.CurrentForUpdates))
                {
                    // Новой версии нет — сбрасываем состояние «доступна версия»
                    // (ссылка «Обновить» в подвале главного окна скрывается).
                    SetAvailableRelease(null);
                    return;
                }

                // Пропущенная версия (issue #116, «Пропустить эту версию») ведёт себя
                // как «новой версии нет» — во всех режимах, включая автоприменение
                // InstallOnStartup: пропущенный релиз не ставится молча.
                if (IsSkipped(release))
                {
                    SetAvailableRelease(null);
                    return;
                }

                // Ветвление по режиму обновления (issue #116).
                switch (Mode)
                {
                    case AppUpdateMode.InstallOnStartup:
                        // Системное уведомление (функция №4): при молчаливом автообновлении
                        // диалог не показывается, и если окно свёрнуто в трей — пользователь
                        // узнает о новой версии только из уведомления.
                        NotifyUpdateAvailable(release);
                        // issue #129: при виртуально понижённой версии найденный релиз может
                        // совпадать с РЕАЛЬНОЙ сборкой — молча его не ставим (установка ничего
                        // не изменит, кроме сброса флага), а только предлагаем в подвале.
                        if (EffectiveVersionService.ShouldOfferInsteadOfAutoInstall(release))
                        {
                            SetAvailableRelease(release);
                            return;
                        }
                        // Применяем новую версию без вопросов.
                        if (await DownloadAndInstallAutoAsync(release).ConfigureAwait(false))
                            SetAvailableRelease(null);
                        return;

                    case AppUpdateMode.DownloadAskInstall:
                        // Фоновая загрузка без подтверждения (issue #116, v1.0.1.58):
                        // файл обновления скачивается сразу, как в режиме «Обновлять
                        // при запуске», но установка молча НЕ применяется. Диалог не
                        // показывается: когда файл готов, значок в статус-баре отражает
                        // готовность, клик по нему открывает диалог с кнопкой
                        // «Обновить» (применение готового файла).
                        // Issue #116 (17.11.2026): если уже скачан файл не старше
                        // предложенного (GitHub API отстаёт), готовое состояние не теряем.
                        if (ReadyRelease is not null && IsReadyFor(ReadyRelease)
                            && !UpdateRedownloadPolicy.ShouldDownload(release, ReadyRelease, true))
                        {
                            SetAvailableRelease(ReadyRelease);
                            return;
                        }
                        SetAvailableRelease(release);
                        StartBackgroundDownload(release);
                        return;

                    case AppUpdateMode.NotifyOnly:
                        // Только уведомление (функция №4): файл НЕ скачивается, диалог
                        // не показывается. Состояние «доступна версия» остаётся для
                        // ссылки «Обновить» в подвале главного окна.
                        SetAvailableRelease(release);
                        NotifyUpdateAvailable(release);
                        return;

                    case AppUpdateMode.Manual:
                        // Manual: фоновая проверка при старте не запускается (App не вызывает
                        // этот метод), но на случай внешнего вызова состояние фиксируем без
                        // скачивания и диалогов.
                        SetAvailableRelease(release);
                        return;
                }
            }
            catch
            {
                // Фоновая проверка не должна ронять приложение.
            }
        }

        /// <summary>
        /// Системное уведомление «Доступна новая версия X.Y.Z» (функция №4; issue #44).
        /// Issue #116: описание выпуска в уведомление больше НЕ добавляется — обрезанный
        /// список изменений не давал полной картины; остаются заголовок и ссылка на
        /// страницу релиза. Вызывается из фоновой проверки при молчаливом автообновлении;
        /// ошибки уведомления не влияют на обновление.
        /// </summary>
        private void NotifyUpdateAvailable(
            ReleaseInfo release,
            UpdateNotificationOrigin origin = UpdateNotificationOrigin.Background)
        {
            // Issue #116: уведомление допустимо только на фоновом пути. Ручное действие
            // пользователя и уже увиденный им тег релиза уведомление не показывают.
            if (!UpdateNotificationPolicy.ShouldNotify(origin, IsUserActionInProgress))
                return;
            if (IsUserActionRelease(release))
                return;
            if (IsLastNotifiedRelease(release))
                return;

            try
            {
                _notifications.Show(
                    LocalizationManager.T("App.Title"),
                    BuildUpdateAvailableMessage(release),
                    NotificationKind.Info,
                    NotificationEvent.Update);
                System.Threading.Volatile.Write(ref _lastNotifiedReleaseTag, release.TagName);
            }
            catch
            {
                // Уведомление не должно ронять фоновую проверку.
            }
        }

        /// <summary>Начинает действие пользователя с обновлением (ручная проверка/диалог):
        /// пока счётчик больше нуля, фоновые уведомления подавлены (issue #116).</summary>
        private void BeginUserAction()
            => System.Threading.Interlocked.Increment(ref _userActionDepth);

        /// <summary>Завершает действие пользователя с обновлением.</summary>
        private void EndUserAction()
            => System.Threading.Interlocked.Decrement(ref _userActionDepth);

        /// <summary>True — сейчас выполняется действие пользователя с обновлением.</summary>
        private bool IsUserActionInProgress
            => System.Threading.Volatile.Read(ref _userActionDepth) > 0;

        /// <summary>Запоминает тег релиза, показанного пользователю в ручном действии.</summary>
        private void RememberUserActionRelease(ReleaseInfo release)
            => System.Threading.Volatile.Write(ref _userActionReleaseTag, release?.TagName);

        /// <summary>True — этот релиз пользователь уже увидел в ручном действии.</summary>
        private bool IsUserActionRelease(ReleaseInfo release)
            => string.Equals(
                System.Threading.Volatile.Read(ref _userActionReleaseTag),
                release.TagName, StringComparison.Ordinal);

        /// <summary>True — фоновое уведомление об этом релизе уже показывалось.</summary>
        private bool IsLastNotifiedRelease(ReleaseInfo release)
            => string.Equals(
                System.Threading.Volatile.Read(ref _lastNotifiedReleaseTag),
                release.TagName, StringComparison.Ordinal);

        /// <summary>
        /// Текст уведомления о доступной новой версии (issue #44; issue #116; issue #169):
        /// только заголовок «Доступна новая версия X». Ссылка на страницу релиза в текст
        /// НЕ добавляется: в системном тосте она не кликабельна (issue #169), а описание
        /// выпуска (release.Body) не помещается целиком (issue #116). Метод internal —
        /// чтобы сборка тестов проверяла состав текста без запуска уведомления.
        /// </summary>
        internal static string BuildUpdateAvailableMessage(ReleaseInfo release)
            => string.Format(
                LocalizationManager.T("Notify.UpdateAvailable"), release.TagName);

        /// <summary>
        /// Ручная проверка обновлений (кнопка «Проверить обновления» во вкладке «О программе»).
        /// Явно сообщает результат: ошибку проверки, «версия актуальна» или показывает диалог.
        /// </summary>
        public async Task CheckForUpdatesManualAsync()
        {
            // Issue #116 (17.11.2026 14:04): пользователь сам инициировал проверку —
            // фоновые уведомления о найденной версии показывать нельзя.
            BeginUserAction();
            try
            {
                var release = await _gitHub.GetLatestReleaseAsync().ConfigureAwait(false);
                if (release is null)
                {
                    ShowOnUi(() => _dialogs.ShowError(
                        LocalizationManager.T("Update.CheckFailed"),
                        LocalizationManager.T(CheckResultTitleKey)));
                    return;
                }

                // Issue #155: «Пропустить эту версию» влияет только на фоновые проверки.
                // Ручная проверка обязана показать диалог даже для пропущенного релиза —
                // пользователь мог передумать. Пропуск учитывается лишь в том, что в
                // режиме «Обновлять при запуске» такой релиз НЕ ставится молча.
                var plan = UpdateManualCheckLogic.Plan(
                    release,
                    EffectiveVersionService.CurrentForUpdates,
                    LoadSkippedVersion(),
                    Mode);

                if (!plan.HasNewerRelease)
                {
                    SetAvailableRelease(null);
                    ShowOnUi(() => _dialogs.ShowInfo(
                        LocalizationManager.T("Update.UpToDate"),
                        LocalizationManager.T(CheckResultTitleKey)));
                    return;
                }

                // Новая версия найдена — фиксируем состояние для ссылки «Обновить»
                // в подвале главного окна (issue #116). Тег запоминаем: если фоновая
                // проверка завершится позже, она не покажет уведомление о том же релизе.
                SetAvailableRelease(release);
                RememberUserActionRelease(release);

                if (plan.InstallAutomatically)
                {
                    // issue #22 (1.0.0.28): если тот же файл уже качается (фоновая проверка,
                    // задание UpdateApp) — повторный запуск блокируется предупреждением.
                    if (IsUpdateDownloadInProgress(release))
                    {
                        ShowOnUi(() => _dialogs.ShowInfo(
                            LocalizationManager.T("Update.AlreadyDownloading"),
                            LocalizationManager.T(CheckResultTitleKey)));
                        return;
                    }

                    // Режим «обновлять при запуске» — применяем новую версию без вопросов.
                    // Issue #116: установка инициирована пользователем — уведомление
                    // «Приложение обновлено» после перезапуска не нужно.
                    if (await DownloadAndInstallAutoAsync(release, notifyOnNextStart: false)
                            .ConfigureAwait(false))
                        SetAvailableRelease(null);
                    return;
                }

                // Остальные режимы (issue #116), а также пропущенная версия в любом
                // режиме (issue #155) — показываем диалог с вопросом о применении.
                await Dispatcher.UIThread.InvokeAsync(
                    () => ShowUpdateDialogAsync(release, plan.WasSkipped));
            }
            catch
            {
                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.CheckFailed"),
                    LocalizationManager.T(CheckResultTitleKey)));
            }
            finally
            {
                EndUserAction();
            }
        }

        /// <summary>
        /// Показывает единый диалог обновления. Выбирает способ установки и ведёт
        /// пользователя по нему (issue #225):
        /// <list type="bullet">
        /// <item>запуск из пакета AppImage — обновление невозможно, показывается диалог
        /// с кликабельной ссылкой на страницу выпуска;</item>
        /// <item>single-file в каталоге пользователя (есть права записи) — обновление
        /// прямой заменой исполняемого файла;</item>
        /// <item>установка в системный каталог (например deb в /usr/bin) — запрос прав
        /// администратора через pkexec после явного согласия пользователя.</item>
        /// </list>
        /// Все ошибки обрабатываются внутри и не роняют приложение.
        /// </summary>
        private async Task ShowUpdateDialogAsync(ReleaseInfo release, bool wasSkipped = false)
        {
            // Пока цепочка идёт, окно остаётся отзывчивым, поэтому вторую проверку
            // обновлений нужно отсекать: обе писали бы в один и тот же файл загрузки.
            if (Interlocked.CompareExchange(ref _updateInProgress, 1, 0) != 0)
                return;

            // Issue #116: открытие диалога — тоже действие пользователя; фоновые
            // уведомления на это время подавлены.
            BeginUserAction();
            try
            {
                var target = ResolveTargetBinary();
                if (target is null)
                {
                    ShowOnUi(() => _dialogs.ShowError(
                        LocalizationManager.T("Update.InstallFailed"),
                        LocalizationManager.T("Update.NewVersionAvailable")));
                    return;
                }

                // Файл уже скачан в фоне (issue #116, v1.0.1.58): диалог сразу
                // предлагает установку готового файла, без подтверждения скачивания.
                if (IsReadyFor(release))
                {
                    await ShowReadyInstallAsync(release, target, wasSkipped);
                    return;
                }

                // Запуск из пакета AppImage самообновлению не поддаётся: исполняемый файл
                // лежит внутри разового монтирования, доступного только на чтение.
                if (IsRunningFromAppImage(target))
                {
                    ShowManualUpdateDialog(
                        LocalizationManager.T("Update.PackageManualUpdate"), release.HtmlUrl);
                    return;
                }

                // Single-file в каталоге пользователя — прав на запись достаточно,
                // обновляем заменой исполняемого файла напрямую.
                if (IsDirectoryWritable(Path.GetDirectoryName(target)))
                {
                    await ShowSelfUpdateDialogAsync(release, target, wasSkipped);
                    return;
                }

                // Каталог не на запись: вероятно, установка через deb в системный каталог.
                // Для замены нужны права администратора — предлагаем обновление через pkexec.
                await ShowPrivilegedUpdateDialogAsync(release, target, wasSkipped);
            }
            catch
            {
                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.InstallFailed"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
            }
            finally
            {
                Interlocked.Exchange(ref _updateInProgress, 0);
                EndUserAction();
            }
        }

        /// <summary>
        /// Устанавливает уже скачанный файл обновления (issue #116, v1.0.1.58):
        /// по способу установки — прямая замена single-file (вопрос «Перезапустить
        /// сейчас / Обновить после закрытия») или установка через pkexec с явным
        /// согласием пользователя на повышение прав. AppImage — ручной путь
        /// (самообновление недоступно, файл в фоновом режиме не скачивался).
        /// </summary>
        private async Task ShowReadyInstallAsync(
            ReleaseInfo release, string target, bool wasSkipped = false)
        {
            var readyBinary = ReadyFilePath;
            if (string.IsNullOrWhiteSpace(readyBinary) || !File.Exists(readyBinary))
            {
                // Готовый файл исчез (очистка temp, сбой диска) — откат к обычному
                // диалогу со скачиванием, чтобы обновление осталось доступным.
                // Issue #155: признак пропуска сохраняем и в резервной ветке.
                await ShowSelfUpdateDialogAsync(release, target, wasSkipped);
                return;
            }

            if (IsRunningFromAppImage(target))
            {
                ShowManualUpdateDialog(
                    LocalizationManager.T("Update.PackageManualUpdate"), release.HtmlUrl);
                return;
            }

            // Single-file в каталоге пользователя — применяем готовый файл напрямую.
            if (IsDirectoryWritable(Path.GetDirectoryName(target)))
            {
                // Issue #139 (1.0.1.84): диалог перезапуска — по той же политике
                // размеров, что и окно «Доступна новая версия…» (fitContent).
                var restartPrompt = LocalizationManager.T("Update.RestartNowPrompt");
                if (wasSkipped)
                {
                    restartPrompt = LocalizationManager.T("Update.SkippedHint")
                        + Environment.NewLine + Environment.NewLine + restartPrompt;
                }
                var restartNow = ConfirmRestartNow(restartPrompt);
                // Issue #155: пользователь выбрал применение — пропуск снимаем.
                ClearSkippedVersion();

                if (restartNow)
                {
                    // Issue #216 (216.1): ручной триггер — окно при перезапуске не сворачивается.
                    if (!ApplyRestartNow(target, readyBinary, UpdateInstallTrigger.Manual))
                    {
                        ShowOnUi(() => _dialogs.ShowError(
                            LocalizationManager.T("Update.InstallFailed"),
                            LocalizationManager.T("Update.NewVersionAvailable")));
                        return;
                    }
                    SetReadyState(null, null);
                    ShutdownNow();
                }
                else
                {
                    // Issue #216 (216.1): «обновить после закрытия» — ручной триггер.
                    if (!ApplyAfterClose(target, readyBinary, UpdateInstallTrigger.Manual))
                    {
                        ShowOnUi(() => _dialogs.ShowError(
                            LocalizationManager.T("Update.InstallFailed"),
                            LocalizationManager.T("Update.NewVersionAvailable")));
                        return;
                    }
                    SetReadyState(null, null);
                    ShowOnUi(() => _dialogs.ShowInfo(
                        LocalizationManager.T("Update.WillApplyOnExit"),
                        LocalizationManager.T("Update.NewVersionAvailable")));
                }
                return;
            }

            // Системный каталог (например deb в /usr/bin): установка готового файла
            // через pkexec — только после явного согласия пользователя на повышение прав.
            var readyPrompt = LocalizationManager.T("Update.ReadyInstallPrompt");
            if (wasSkipped)
            {
                readyPrompt = LocalizationManager.T("Update.SkippedHint")
                    + Environment.NewLine + Environment.NewLine + readyPrompt;
            }
            var installNow = _dialogs.Confirm(
                readyPrompt,
                LocalizationManager.T("Update.NewVersionAvailable"));
            if (!installNow)
                return;

            // Issue #155: пользователь выбрал обновление — пропуск снимаем.
            ClearSkippedVersion();

            if (!await ApplyPrivilegedUpdateAsync(target, readyBinary).ConfigureAwait(true))
            {
                ShowManualUpdateDialog(
                    LocalizationManager.T("Update.TargetNotWritable"), release.HtmlUrl);
                return;
            }

            SetReadyState(null, null);
            ShutdownNow();
        }

        /// <summary>
        /// Проводит обновление single-file в каталоге пользователя: спрашивает подтверждение
        /// скачивания, скачивает бинарник, затем предлагает применить обновление
        /// (перезапустить сейчас или после закрытия).
        /// </summary>
        private async Task ShowSelfUpdateDialogAsync(
            ReleaseInfo release, string target, bool wasSkipped = false)
        {
            if (string.IsNullOrWhiteSpace(release.DownloadUrl))
            {
                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.NoDownloadUrl"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return;
            }

            // Спрашиваем разрешение до скачивания: отказ прекращает обновление целиком.
            // Issue #129: при включённом «Считать версию прошлой» подпись текущей версии
            // показывает реальную сборку и эффективную (понижённую) версию.
            var current = string.Format(
                LocalizationManager.T("Update.CurrentVersion"),
                EffectiveVersionService.FormatVersionForDisplay(
                    VersionInfo.Display(),
                    EffectiveVersionService.CurrentForUpdates,
                    LocalizationManager.T("Common.VersionEffective")));
            var offered = string.Format(
                LocalizationManager.T("Update.NewVersion"), NormalizeTag(release.TagName));
            var summary = current + Environment.NewLine + offered
                + Environment.NewLine + Environment.NewLine
                + LocalizationManager.T("Update.DownloadPrompt");
            // Issue #116: в ручных режимах (Manual/NotifyOnly) описание релиза в диалог
            // не передаётся — пользователь сам запросил обновление и уже знает, что ищет.
            var notes = ReleaseNotesForDialog(release);
            if (notes is null)
            {
                // Issue #116 (1.0.1.82): без предварительной загрузки заголовок уточняет,
                // что новая версия будет именно загружена.
                summary = LocalizationManager.T("Update.NewVersionAvailableForDownload")
                    + Environment.NewLine + Environment.NewLine + summary;
            }
            // Issue #155: повторная ручная проверка пропущенного релиза — поясняем,
            // что версию можно обновить или пропустить снова.
            if (wasSkipped)
            {
                summary = LocalizationManager.T("Update.SkippedHint")
                    + Environment.NewLine + Environment.NewLine + summary;
            }
            var result = ConfirmUpdateWithResult(summary, notes, release);
            if (result == UpdateDialogResult.Skipped)
            {
                // «Пропустить эту версию» (issue #116): релиз не будет предлагаться,
                // пока не выйдет более новая версия. Повторный пропуск идемпотентен.
                SkipVersion(release);
                return;
            }
            if (result == UpdateDialogResult.Cancelled)
                return;

            // Issue #155: пользователь явно выбрал обновление — пропуск снимаем,
            // чтобы фоновые проверки больше не скрывали эту версию.
            ClearSkippedVersion();

            // Скачиваем новый бинарник, не блокируя поток интерфейса: диалог показан
            // из UI-потока, и синхронное ожидание здесь замораживало окно на всё время
            // загрузки (десятки МБ).
            var (newBinary, joinedExisting) = await DownloadWithProgressAsync(release)
                .ConfigureAwait(true);

            // issue #22 (1.0.0.28): загрузка того же файла уже идёт — вторую не начинали;
            // обновление применит первый запуск.
            if (joinedExisting)
            {
                ShowOnUi(() => _dialogs.ShowInfo(
                    LocalizationManager.T("Update.AlreadyDownloading"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return;
            }

            if (newBinary is null)
            {
                // issue #89: при провале валидации платформы показываем понятную ошибку
                // с ссылкой на страницу выпуска (ручная установка).
                var selfValidationMessage = _downloadValidationMessage;
                if (selfValidationMessage is not null)
                {
                    ShowManualUpdateDialog(selfValidationMessage, release.HtmlUrl);
                    return;
                }

                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.DownloadFailed"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return;
            }

            // Спрашиваем, как применить обновление: перезапустить сейчас или после закрытия.
            // Issue #139 (1.0.1.84): та же политика размеров, что у окна обновления.
            var restartNow = ConfirmRestartNow(
                LocalizationManager.T("Update.RestartNowPrompt"));

            if (restartNow)
            {
                // Issue #216 (216.1): ручной триггер — окно при перезапуске не сворачивается.
                if (!ApplyRestartNow(target, newBinary, UpdateInstallTrigger.Manual))
                {
                    ShowOnUi(() => _dialogs.ShowError(
                        LocalizationManager.T("Update.InstallFailed"),
                        LocalizationManager.T("Update.NewVersionAvailable")));
                    return;
                }
                // Помощник запущен — закрываем приложение, чтобы замена прошла после выхода.
                ShutdownNow();
            }
            else
            {
                // Обновление применится при следующем естественном закрытии приложения.
                // Issue #216 (216.1): ручной триггер (перезапуска нет).
                if (!ApplyAfterClose(target, newBinary, UpdateInstallTrigger.Manual))
                {
                    ShowOnUi(() => _dialogs.ShowError(
                        LocalizationManager.T("Update.InstallFailed"),
                        LocalizationManager.T("Update.NewVersionAvailable")));
                    return;
                }
                ShowOnUi(() => _dialogs.ShowInfo(
                    LocalizationManager.T("Update.WillApplyOnExit"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
            }
        }

        /// <summary>
        /// Обновляет установку в системном каталоге (например deb в /usr/bin), где без прав
        /// администратора заменить исполняемый файл нельзя. Сначала запрашивает явное согласие
        /// пользователя на повышение прав (пароль в терминале из GUI не запрашивается без
        /// согласия), затем скачивает бинарник и запускает замену через pkexec. При отказе
        /// от повышения прав показывается запасной диалог с кликабельной ссылкой на страницу
        /// выпуска (issue #225).
        /// </summary>
        private async Task ShowPrivilegedUpdateDialogAsync(
            ReleaseInfo release, string target, bool wasSkipped = false)
        {
            if (string.IsNullOrWhiteSpace(release.DownloadUrl))
            {
                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.NoDownloadUrl"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return;
            }

            // dpkg -S ждёт до 15 секунд, поэтому спрашиваем не на потоке интерфейса.
            var isDeb = await Task.Run(() => IsDebPackage(target)).ConfigureAwait(true);
            var prompt = isDeb
                ? LocalizationManager.T("Update.AdminPromptDeb")
                : LocalizationManager.T("Update.AdminPromptGeneric");

            // Issue #155: повторная ручная проверка пропущенного релиза — поясняем,
            // что версию можно обновить или пропустить снова.
            if (wasSkipped)
            {
                prompt = LocalizationManager.T("Update.SkippedHint")
                    + Environment.NewLine + Environment.NewLine + prompt;
            }
            // Повышение прав запускаем только после явного согласия пользователя.
            // Issue #116: описание релиза передаётся только в автоматических режимах.
            var result = ConfirmUpdateWithResult(prompt, ReleaseNotesForDialog(release), release);
            if (result == UpdateDialogResult.Skipped)
            {
                // «Пропустить эту версию» (issue #116): релиз не будет предлагаться,
                // пока не выйдет более новая версия. Повторный пропуск идемпотентен.
                SkipVersion(release);
                return;
            }
            if (result == UpdateDialogResult.Cancelled)
            {
                // Отказ — запасной вариант: ссылка на страницу выпуска для ручного обновления.
                ShowManualUpdateDialog(
                    LocalizationManager.T("Update.TargetNotWritable"), release.HtmlUrl);
                return;
            }

            // Issue #155: пользователь явно выбрал обновление — пропуск снимаем.
            ClearSkippedVersion();

            var (newBinary, joinedExisting) = await DownloadWithProgressAsync(release)
                .ConfigureAwait(true);

            // issue #22 (1.0.0.28): загрузка того же файла уже идёт — вторую не начинали;
            // обновление применит первый запуск.
            if (joinedExisting)
            {
                ShowOnUi(() => _dialogs.ShowInfo(
                    LocalizationManager.T("Update.AlreadyDownloading"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return;
            }

            if (newBinary is null)
            {
                // issue #89: при провале валидации платформы показываем понятную ошибку
                // с ссылкой на страницу выпуска (ручная установка).
                var privValidationMessage = _downloadValidationMessage;
                if (privValidationMessage is not null)
                {
                    ShowManualUpdateDialog(privValidationMessage, release.HtmlUrl);
                    return;
                }

                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.DownloadFailed"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return;
            }

            // Ждём, пока помощник действительно получит права: пока пользователь не ответил
            // на запрос PolicyKit, закрывать приложение нельзя. При отказе или недоступности
            // pkexec приложение остаётся работать и показывает ручной путь обновления.
            if (!await ApplyPrivilegedUpdateAsync(target, newBinary).ConfigureAwait(true))
            {
                ShowManualUpdateDialog(
                    LocalizationManager.T("Update.TargetNotWritable"), release.HtmlUrl);
                return;
            }

            // Помощник получил права и ждёт нашего выхода — закрываемся, чтобы он заменил бинарник.
            ShutdownNow();
        }

        /// <summary>
        /// Возвращает текст объяснения, почему самозамена невозможна, или <c>null</c>,
        /// если приложение вправе заменить свой исполняемый файл. Проверяются два
        /// случая: запуск из пакета AppImage и установка в каталог, недоступный
        /// пользователю на запись (так лежит бинарник из deb-пакета, в <c>/usr/bin</c>).
        /// </summary>
        private static string? GetSelfUpdateBlocker(string target)
        {
            if (IsRunningFromAppImage(target))
                return LocalizationManager.T("Update.PackageManualUpdate");

            return IsDirectoryWritable(Path.GetDirectoryName(target))
                ? null
                : LocalizationManager.T("Update.TargetNotWritable");
        }

        /// <summary>
        /// Признак запуска из пакета AppImage: переменные <c>APPIMAGE</c> и <c>APPDIR</c>
        /// выставляет сам пакет, а исполняемый файл лежит внутри разового монтирования,
        /// доступного только на чтение. Одной переменной мало: её наследует любой
        /// дочерний процесс, запущенный из пакета, поэтому дополнительно проверяется,
        /// что текущий исполняемый файл действительно находится внутри <c>APPDIR</c>.
        /// Заменять сам пакет скачанным бинарником нельзя: обёртка AppImage теряется.
        /// </summary>
        private static bool IsRunningFromAppImage(string target)
        {
            var appImage = Environment.GetEnvironmentVariable("APPIMAGE");
            var appDir = Environment.GetEnvironmentVariable("APPDIR");
            if (string.IsNullOrWhiteSpace(appImage) || string.IsNullOrWhiteSpace(appDir))
                return false;

            try
            {
                if (!File.Exists(appImage))
                    return false;

                var mount = Path.GetFullPath(appDir);
                if (!mount.EndsWith(Path.DirectorySeparatorChar))
                    mount += Path.DirectorySeparatorChar;

                return Path.GetFullPath(target).StartsWith(mount, StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Проверяет каталог на запись созданием и удалением временного файла. Замена
        /// исполняемого файла идёт переименованием внутри его каталога, поэтому прав
        /// на сам файл недостаточно, нужны права на каталог.
        /// </summary>
        private static bool IsDirectoryWritable(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                return false;

            var probe = Path.Combine(directory, $".cm-update-probe-{Guid.NewGuid():N}");
            try
            {
                using (File.Create(probe))
                {
                }
                File.Delete(probe);
                return true;
            }
            catch
            {
                TryDelete(probe);
                return false;
            }
        }

        /// <summary>Обрезает ведущий символ «v» у тега версии для отображения.</summary>
        private static string NormalizeTag(string tag) =>
            !string.IsNullOrEmpty(tag) && (tag[0] == 'v' || tag[0] == 'V') ? tag.Substring(1) : tag;

    /// <summary>
    /// Скачивает новый бинарник и сразу применяет обновление режимом «Перезапустить
    /// сейчас», не задавая пользователю вопросов. Используется, когда включено
    /// автообновление (<see cref="AutoUpdateEnabled"/>), — аналог <c>DownloadAndInstallAutoAsync</c>
    /// Windows-версии. Все ошибки обрабатываются внутри и не роняют приложение.
    /// </summary>
    /// <returns>
    /// <c>true</c> — обновление применено: бинарник скачан, помощник запущен, маркер
    /// <c>pending_update.json</c> записан и приложение закрывается для перезапуска;
    /// <c>false</c> — применить не удалось (нет ссылки, сбой скачивания/замены,
    /// невозможность самообновления). Ошибки по-прежнему показываются, но наружу
    /// не выбрасываются.
    /// </returns>
    public Task<bool> DownloadAndInstallAutoAsync(ReleaseInfo release)
        => DownloadAndInstallAutoAsync(release, notifyOnNextStart: true);

    /// <param name="notifyOnNextStart">Issue #116: показывать ли уведомление
    /// «Приложение обновлено» после перезапуска. Фоновое автообновление — true;
    /// установка по кнопке «Обновить» из ручной проверки — false.</param>
    public async Task<bool> DownloadAndInstallAutoAsync(
        ReleaseInfo release, bool notifyOnNextStart)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(release.DownloadUrl))
            {
                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.NoDownloadUrl"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return false;
            }

            var target = ResolveTargetBinary();
            if (target is null)
            {
                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.InstallFailed"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return false;
            }

            // Способ установки проверяется до скачивания, как и в режиме с вопросом
            // (issue #153). Без этой проверки автообновление в пакетной установке
            // (deb в /usr/bin, AppImage) доходило до запуска помощника и закрывало
            // приложение, а заменить файл помощник не мог: каталог не на запись.
            // Со стороны пользователя это выглядело как самопроизвольный выход
            // через несколько секунд после запуска.
            var autoBlocker = GetSelfUpdateBlocker(target);
            if (autoBlocker is not null)
            {
                // Самообновление недоступно: показываем понятный диалог с кликабельной
                // ссылкой на страницу выпуска вместо молчаливого завершения (issue #225).
                ShowManualUpdateDialog(autoBlocker, release.HtmlUrl);
                return false;
            }

            // Автопуть (issue #22, 1.0.0.28): окно прогресса не показываем — self-update
            // виден в едином индикаторе загрузок главного окна (BackgroundDownloadManager).
            var (newBinary, joinedExisting) = await DownloadNewBinaryAsync(
                release.DownloadUrl!, release.TagName, release.AssetSize);

            // issue #22 (1.0.0.28): загрузка того же файла уже идёт (фоновая проверка +
            // ручная кнопка + задание UpdateApp) — мы присоединились к существующей
            // операции. Применять повторно не нужно: первый запуск применит и перезапустит.
            if (joinedExisting)
                return true;

            if (newBinary is null)
            {
                // issue #89: если скачанный файл не прошёл валидацию платформы — показываем
                // понятную ошибку с ссылкой на страницу выпуска (ручная установка), а не
                // общую «не удалось скачать обновление».
                var autoValidationMessage = _downloadValidationMessage;
                if (autoValidationMessage is not null)
                {
                    ShowManualUpdateDialog(autoValidationMessage, release.HtmlUrl);
                    return false;
                }

                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.DownloadFailed"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return false;
            }

            // Автоматический режим всегда применяет обновление с перезапуском «сейчас».
            // Issue #216 (216.1): авто-триггер — сворачивание сохраняется при запуске со сворачиванием.
            if (!ApplyRestartNow(target, newBinary, UpdateInstallTrigger.Automatic))
            {
                ShowOnUi(() => _dialogs.ShowError(
                    LocalizationManager.T("Update.InstallFailed"),
                    LocalizationManager.T("Update.NewVersionAvailable")));
                return false;
            }

            // Маркер об успешном обновлении (issue #10): помощник запущен и обновление
            // применится уже после нашего выхода, поэтому уведомление о завершении
            // из этого процесса до Telegram не доедет. Пишем версию, на которую
            // обновляемся; новая версия отправит уведомление при следующем старте
            // (issue #116: только если обновление было фоновым).
            try
            {
                _pendingUpdate.Write(
                    release.TagName, release.Body, release.HtmlUrl, notifyOnNextStart);
            }
            catch { /* маркер сервисный — обновление не должно срываться */ }

            // Issue #129: флаг «Считать версию прошлой» сбрасывается — новая версия
            // после перезапуска снова считает себя реальной текущей.
            EffectiveVersionService.ResetPrevVersionFlag();

            // Помощник запущен — закрываем приложение, чтобы замена прошла после выхода.
            ShutdownNow();
            return true;
        }
        catch
        {
            ShowOnUi(() => _dialogs.ShowError(
                LocalizationManager.T("Update.InstallFailed"),
                LocalizationManager.T("Update.NewVersionAvailable")));
            return false;
        }
    }

        /// <summary>
        /// Путь к журналу сценария-помощника. Лежит рядом с <c>errors.log</c>, потому что
        /// помощник работает уже после выхода приложения: свой вывод он отдать некому,
        /// его каналы закрыты вместе с родительским процессом, и при неудачной замене
        /// от него не остаётся ни строки (issue #225). Журнал подрезается, когда
        /// перерастает порог очистки: запись ведётся при каждом обновлении.
        /// </summary>
        private static string EnsureUpdaterLogPath()
        {
            const long maxLogBytes = 512 * 1024;
            var dir = Workspace1C.Services.PlatformPaths.AppDataDirectory;

            try
            {
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "update-helper.log");
                var info = new FileInfo(path);
                if (info.Exists && info.Length > maxLogBytes)
                    TryDelete(path);

                return path;
            }
            catch
            {
                // Каталог данных недоступен: пишем рядом со сценарием, лишь бы не молча.
                return Path.Combine(EnsureUpdateDirectory(), "update-helper.log");
            }
        }

        /// <summary>
        /// Путь к журналу перезапущенного приложения (issue #89, v1.0.1.24): помощник
        /// перенаправляет в него stdout/stderr нового процесса, чтобы сбой старта
        /// (например, FileNotFoundException при загрузке сборки) не терялся вместе с
        /// каналом закрывшегося родителя. Журнал никогда не удаляется помощником —
        /// перезапущенное приложение пишет в него после его выхода; подрезается по
        /// тому же порогу, что и журнал помощника.
        /// </summary>
        private static string EnsureRestartLogPath()
        {
            const long maxLogBytes = 512 * 1024;
            var dir = Workspace1C.Services.PlatformPaths.AppDataDirectory;

            try
            {
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "update-restart.log");
                var info = new FileInfo(path);
                if (info.Exists && info.Length > maxLogBytes)
                    TryDelete(path);

                return path;
            }
            catch
            {
                // Каталог данных недоступен: вывод перезапуска уйдёт в никуда,
                // но обновление важнее наблюдаемости.
                return "/dev/null";
            }
        }

        /// <summary>
        /// Удаляет бэкап прежнего бинаря (<exe>.cm-update-backup), созданный
        /// помощником обновления перед заменой (issue #89, v1.0.1.24). Вызывается при
        /// успешном старте приложения: раз приложение запустилось и работает, рабочая
        /// версия подтверждена и откат не нужен. Если обновление завершилось откатом,
        /// бэкап уже восстановлен на место и файл отсутствует — удаление ничего не делает.
        /// </summary>
        internal static void CleanupUpdateBackup()
        {
            try
            {
                var current = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(current))
                    return;

                var backup = UpdateRestartScriptBuilder.GetBackupPath(current);
                if (File.Exists(backup))
                {
                    File.Delete(backup);
                    Log.Info(TraceFlags.UpdatesFlag,
                        "Обновление: бэкап прежнего бинаря удалён после успешного старта.");
                }
            }
            catch (Exception ex)
            {
                Log.Info(TraceFlags.UpdatesFlag,
                    $"Обновление: удаление бэкапа не удалось — {ex.GetType().Name}: {ex.Message}.");
            }
        }

        /// <summary>
        /// Записывает текст сценария-помощника, приводя переводы строк к виду, который
        /// понимает <c>bash</c>. Текст сценария лежит в исходнике буквальной строкой,
        /// поэтому переводы строк попадают в него прямо из файла исходного кода: если
        /// рабочая копия выгружена на Windows (autocrlf), сценарий получает CRLF, и
        /// каждая строка кончается лишним символом. Bash принимает его за часть команды:
        /// <c>set -u</c> отвергается с подсказкой по использованию, следующая команда
        /// не находится, сценарий выходит с кодом 2 и не заменяет исполняемый файл.
        /// Со стороны пользователя это выглядит так, что приложение закрылось и ничего
        /// не произошло (issue #225).
        /// </summary>
        private static void WriteShellScript(string scriptPath, string script)
        {
            File.WriteAllText(scriptPath, script.Replace("\r\n", "\n"));
        }

        /// <summary>Возвращает путь к текущему исполняемому файлу приложения или null.</summary>
        internal string? ResolveTargetBinary()
        {
            var target = Environment.ProcessPath
                         ?? Process.GetCurrentProcess().MainModule?.FileName;
            return string.IsNullOrWhiteSpace(target) ? null : target;
        }

        /// <summary>Целевой путь временного файла self-update для релиза (issue #22, 1.0.0.28);
        /// null — ключ версии невалиден (файл не участвует в проверке пересечения).</summary>
        internal string? GetUpdateDownloadTargetPath(ReleaseInfo release)
        {
            if (string.IsNullOrWhiteSpace(release?.TagName))
                return null;
            return Path.Combine(EnsureUpdateDirectory(), $"Workspace1C.{SanitizeKey(release.TagName)}.new");
        }

        /// <summary>True — загрузка self-update для этого релиза уже идёт (issue #22, 1.0.0.28):
        /// используется ручной проверкой, чтобы повторный запуск блокировался предупреждением.</summary>
        internal bool IsUpdateDownloadInProgress(ReleaseInfo release)
        {
            var dest = GetUpdateDownloadTargetPath(release);
            return dest is not null && BackgroundDownloadManager.Default.IsFileBeingDownloaded(dest);
        }

        /// <summary>
        /// Скачивает новый бинарник, показывая на это время окно хода загрузки. Размер
        /// файла составляет десятки МБ, и без индикатора отрезок между согласием на
        /// обновление и вопросом о перезапуске выглядит как зависание приложения
        /// (issue #225). В Windows-версии тот же этап показан полосой прогресса
        /// в едином диалоге обновления (<c>UpdateAvailableWindow</c>).
        /// </summary>
        private async Task<(string? Path, bool JoinedExisting)> DownloadWithProgressAsync(ReleaseInfo release)
        {
            UpdateProgressWindowAvalonia? window = null;
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    window = new UpdateProgressWindowAvalonia();
                    // Issue #234: привязываем окно хода загрузки к главному окну,
                    // чтобы оно открывалось на том же мониторе, что и стартер.
                    var owner = (Avalonia.Application.Current?.ApplicationLifetime
                        as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
                    if (owner is { IsVisible: true })
                    {
                        window.WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterOwner;
                        window.Show(owner);
                    }
                    else
                    {
                        window.Show();
                    }
                });
            }
            catch
            {
                // Окно индикатора не должно мешать самому обновлению, но закрыть его
                // всё равно нужно: платформенное окно создаётся конструктором, и сбой
                // мог прийти уже из показа.
            }

            try
            {
                return await DownloadNewBinaryAsync(
                        release.DownloadUrl!, release.TagName, release.AssetSize, window)
                    .ConfigureAwait(true);
            }
            finally
            {
                var closing = window;
                if (closing is not null)
                {
                    // С потока интерфейса окно закрывается сразу, а не отложенно: иначе
                    // следующий за загрузкой вопрос успевает открыться поверх ещё живого
                    // окна прогресса, становится его дочерним, и закрытие прогресса гасит
                    // вопрос вместо пользователя (ответ читается как отказ). Проверено
                    // прогоном: вопрос о перезапуске снимался сам.
                    if (Dispatcher.UIThread.CheckAccess())
                        closing.Close();
                    else
                        // С фонового потока ждать нельзя: при закрытии приложения во время
                        // загрузки цикл сообщений уже остановлен, и ожидание не завершится.
                        Dispatcher.UIThread.Post(() => closing.Close());
                }
            }
        }

        /// <summary>
        /// Скачивает новый бинарник по прямой ссылке во временный каталог. Возвращает путь
        /// к файлу (или null при сетевой ошибке / пустом файле) и признак «присоединён к уже
        /// идущей загрузке того же файла» (issue #22, 1.0.0.28). Временный файл удаляется
        /// при неудаче. О ходе загрузки сообщается окну <paramref name="progress"/>, если оно
        /// показано, и в реестр фоновых загрузок (единый индикатор главного окна).
        /// Сначала пробуется многопоточная загрузка (issue #284), при любом сбое —
        /// переход к однопоточной загрузке ниже.
        /// <para>
        /// С 0.3.9.77 имя временного файла привязано к версии релиза (issue #302): в одном
        /// сеансе каталог обновления общий, и остаток загрузки другого релиза больше не
        /// может быть принят за новый бинарник. Принимается файл точного размера —
        /// ожидаемого из GitHub API либо заявленного сервером Content-Length.
        /// </para>
        /// </summary>
        private async Task<(string? Path, bool JoinedExisting)> DownloadNewBinaryAsync(
            string url, string versionKey, long expectedSize,
            UpdateProgressWindowAvalonia? progress = null)
        {
            var dir = EnsureUpdateDirectory();
            var dest = Path.Combine(dir, $"Workspace1C.{SanitizeKey(versionKey)}.new");

            // Issue #129: полный файл, скачанный в прошлом сеансе, переиспользуется —
            // повторной загрузки при каждом запуске больше нет. Файл обязан быть
            // точного размера и иметь сигнатуру ELF (Linux-сборка).
            var cached = UpdateDownloadCache.ResolveCachedFile(dir, Path.GetFileName(dest), expectedSize);
            if (cached is not null)
            {
                if (UpdatePayload.ValidatePlatformMagic(cached, linux: true, expectedSize)
                    == UpdatePayload.UpdatePlatformValidation.Valid)
                {
                    Log.Info(TraceFlags.UpdatesFlag,
                        $"Обновление {versionKey}: используется уже скачанный файл {cached} " +
                        $"(размер {expectedSize} байт) — повторная загрузка не требуется.");
                    return (cached, false);
                }

                // Кэш повреждён/не тот формат — удаляем и качаем заново.
                UpdateDownloadCache.DeleteCachedFile(cached);
            }

            // issue #89: имя ассета в индикаторе загрузок — по платформе. Ранее было
            // захардкожено «Workspace1C.exe», из-за чего на Linux пользователь видел
            // в индикаторе загрузку Windows-версии, даже когда качался корректный
            // ELF-бинарник. Имя берётся из GitHubReleaseService — единая точка,
            // согласована с выбором ассета при проверке обновлений.
            var assetDisplayName = GitHubReleaseService.AssetDisplayName;

            // Диагностика выбора ассета (CM_UPDATES, issue #89): полный URL и ожидаемый
            // размер до начала загрузки — чтобы по журналу пользователя сразу было видно,
            // какой файл (какой платформы) и какого размера качает загрузчик.
            Log.Info(TraceFlags.UpdatesFlag,
                $"Загрузка обновления {versionKey}: URL={url}; ожидаемый размер=" +
                $"{(expectedSize > 0 ? $"{expectedSize} байт" : "неизвестен")}; ассет={assetDisplayName}.");

            // issue #22 (1.0.0.28): StartIfNew сообщает, создана ли НОВАЯ запись. Если загрузка
            // того же целевого файла уже идёт (фоновая проверка + ручная кнопка + задание
            // UpdateApp) — вторую реальную загрузку НЕ начинаем (single-writer): файл уже
            // пишется другой операцией, повторный запуск присоединяется, не создавая ни
            // дубликата записи, ни второго индикатора. Прогресс публикуется через ReportProgress,
            // исход фиксируется Complete/Fail ниже.
            var (entry, isNew) = BackgroundDownloadManager.Default.StartIfNew(
                $"app-update:{versionKey}", assetDisplayName, dest);
            if (!isNew)
                return (null, true);
            var ct = entry.Cancellation.Token;

            try
            {
                _downloadValidationMessage = null;

                // Многопоточная загрузка по HTTP Range (N сегментов): файл делится на части,
                // каждая скачивается отдельным соединением, затем части склеиваются. Прогресс
                // агрегированный (сумма по сегментам / общий размер), публикуется не чаще раза
                // на процент. При сбое (сервер без Range, неизвестный размер, ошибка сегмента) —
                // fallback на однопоточный путь ниже.
                // Issue #247: передаём токен отмены из BackgroundDownloadManager, чтобы крестик
                // в статус-баре реально прерывал скачивание.
                var parallelPath = await ParallelDownloader.TryDownloadAsync(
                    _http, url, dest, p =>
                    {
                        progress?.SetProgress(p);
                        ReportToBackgroundManager(entry.Id, p);
                    }, expectedSize, ct).ConfigureAwait(false);
                if (ct.IsCancellationRequested)
                    return (null, false);
                if (parallelPath is not null)
                {
                    UpdateDownloadCache.WriteReadyMarker(
                        parallelPath, SafeFileLength(parallelPath), null, null);
                    BackgroundDownloadManager.Default.Complete(entry.Id);
                    return (parallelPath, false);
                }

                // ResponseHeadersRead: тело пишется на диск потоком, а не буферизуется
                // целиком в памяти (бинарник весит десятки МБ). При этом HttpClient.Timeout
                // перестаёт покрывать чтение тела, поэтому срок задаётся здесь явно, иначе
                // залипшее соединение висело бы вместо честной ошибки загрузки.
                // Issue #89 (1.0.1.11): таймаут — отдельный generous (BodyDownloadTimeout),
                // а не HttpClient.Timeout: для 50+ МБ на медленном канале его не хватало,
                // загрузка обрывалась молча и установка падала («в temp только .etag»).
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cancellation.CancelAfter(BodyDownloadTimeout);
                using var response = await _http
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation.Token)
                    .ConfigureAwait(false);
                response.EnsureSuccessStatusCode();

                await using var source = await response.Content
                    .ReadAsStreamAsync(cancellation.Token)
                    .ConfigureAwait(false);
                // Общий размер сервер сообщает не всегда: без него доля неизвестна,
                // и окно показывает бегущую полосу вместо процентов.
                var totalBytes = response.Content.Headers.ContentLength ?? -1;
                await using (var target = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var buffer = new byte[81920];
                    long readTotal = 0;
                    var lastPercent = -1;
                    progress?.SetProgress(totalBytes > 0 ? 0 : -1);
                    ReportToBackgroundManager(entry.Id, totalBytes > 0 ? 0 : -1);

                    int read;
                    while ((read = await source.ReadAsync(buffer, cancellation.Token).ConfigureAwait(false)) > 0)
                    {
                        await target.WriteAsync(buffer.AsMemory(0, read), cancellation.Token)
                            .ConfigureAwait(false);
                        readTotal += read;

                        if (totalBytes <= 0)
                            continue;

                        // Отчёт только на смене целого процента: иначе на каждый блок
                        // в 80 КБ приходилась бы отправка в поток интерфейса.
                        var percent = (int)Math.Min(100, readTotal * 100 / totalBytes);
                        if (percent == lastPercent)
                            continue;

                        lastPercent = percent;
                        progress?.SetProgress(percent);
                        ReportToBackgroundManager(entry.Id, percent);
                    }

                    await target.FlushAsync(cancellation.Token).ConfigureAwait(false);
                }

                // Размер теперь известен, поэтому обрыв, не бросивший исключение, ловится
                // здесь: недокачанный бинарник не должен подставляться вместо рабочего.
                // Принимается ровно ожидаемый размер (issue #302): ни обрезанный, ни
                // «удлинённый» посторонними байтами файл не считается готовым. Если эталона
                // нет вовсе (резервный источник без размеров) — как раньше, любой непустой.
                var size = new FileInfo(dest).Length;
                var accepted = expectedSize > 0 ? expectedSize : totalBytes;
                if (size <= 0 || (accepted > 0 && size != accepted))
                {
                    // Диагностика CM_UPDATES (issue #89, 1.0.1.11): причина отказа
                    // видна в журнале, а .etag недокачанной загрузки удаляется.
                    Log.Info(TraceFlags.UpdatesFlag,
                        $"Загрузка обновления {versionKey}: размер не совпал — " +
                        $"скачано {size} байт, ожидалось {accepted} (expectedSize={expectedSize}, " +
                        $"ContentLength={totalBytes}). Файл удалён, загрузка не принята.");
                    TryDelete(dest);
                    TryDelete(dest + ".etag");
                    BackgroundDownloadManager.Default.Fail(entry.Id, "Update.DownloadFailed");
                    return (null, false);
                }

                // Валидация скачанного файла по магическим байтам платформы (issue #89):
                // Linux-сборка обязана быть ELF (7F 45 4C 46). Попавший сюда EXE («MZ») —
                // например, от старой версии приложения, выбиравшей Windows-ассет, —
                // не применяется: файл переименовывается в *.wrong-platform (карантин),
                // пользователь получает понятную ошибку с подсказкой ручной установки.
                // Размер уже сверён выше (issue #302), поэтому здесь важна только сигнатура.
                _downloadValidationMessage = UpdatePayload.RejectWrongPlatformFile(
                    dest, linux: true, htmlUrl: null,
                    logDir: Workspace1C.Services.PlatformPaths.AppDataDirectory);
                if (_downloadValidationMessage is not null)
                {
                    // Диагностика CM_UPDATES (issue #89, 1.0.1.11): сообщение карантина
                    // «wrong-platform» дублируется в журнал.
                    Log.Info(TraceFlags.UpdatesFlag,
                        $"Загрузка обновления {versionKey}: файл отклонён валидацией платформы — " +
                        $"{_downloadValidationMessage}");
                    TryDelete(dest + ".etag");
                    BackgroundDownloadManager.Default.Fail(entry.Id, "Update.DownloadFailed");
                    return (null, false);
                }

                // Issue #129: маркер готового файла — размер + дата ассета; при следующем
                // запуске файл переиспользуется без сети.
                UpdateDownloadCache.WriteReadyMarker(
                    dest, size, null, response.Content.Headers.LastModified?.UtcDateTime);
                BackgroundDownloadManager.Default.Complete(entry.Id);
                return (dest, false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Log.Info(TraceFlags.UpdatesFlag,
                    $"Загрузка обновления {versionKey} отменена пользователем (issue #247).");
                return (null, false);
            }
            catch (Exception ex)
            {
                // Диагностика CM_UPDATES (issue #89, 1.0.1.11): ранее исключение
                // глоталось молча — в журнале после «Загрузка обновления…» не было
                // ни одной записи, а во временной папке оставался только .etag.
                // Полный стек в журнале (issue #89, репорт 7OH от 2026-11-02): на Linux
                // «InvalidOperationException: Call from invalid thread» из индикатора
                // загрузок был виден только по одной строке сообщения, без стека.
                Log.Info(TraceFlags.UpdatesFlag,
                    $"Загрузка обновления {versionKey}: ошибка загрузки — {ex}; " +
                    $"dest={dest}; скачано байт={SafeFileLength(dest)}.");

                // Карантин вместо удаления (issue #89, репорт 7OH «после ошибки файлы
                // исчезают — проверить скачанное нельзя»): скачанное остаётся рядом
                // с именем *.download-error, .etag недокачанной загрузки удаляется.
                var quarantined = UpdatePayload.QuarantineDownloadError(dest);
                if (!string.Equals(quarantined, dest, StringComparison.Ordinal))
                {
                    Log.Info(TraceFlags.UpdatesFlag,
                        $"Загрузка обновления {versionKey}: файл помещён в карантин — {quarantined}.");
                }
                TryDelete(dest + ".etag");
                BackgroundDownloadManager.Default.Fail(entry.Id, "Update.DownloadFailed");
                return (null, false);
            }
        }

        /// <summary>Размер файла или 0, если файла нет/не читается. Для диагностики CM_UPDATES.</summary>
        private static long SafeFileLength(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                return fi.Exists ? fi.Length : 0;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Публикует прогресс self-update в реестр фоновых загрузок (issue #22): единый
        /// индикатор главного окна. Диалоговый путь дополнительно показывает полосу
        /// <see cref="UpdateProgressWindowAvalonia"/> (модальный диалог — канонический
        /// индикатор этого пути); автопуть использует только реестр.
        /// </summary>
        private static void ReportToBackgroundManager(string entryId, double percent)
        {
            try
            {
                BackgroundDownloadManager.Default.ReportProgress(entryId, percent >= 0 ? percent / 100.0 : 0);
            }
            catch
            {
                // Реестр не должен ронять загрузку.
            }
        }

        /// <summary>
        /// Применяет обновление режимом «Перезапустить сейчас». Возвращает true при успехе.
        /// </summary>
        /// <remarks>
        /// Основной путь (issue #89, v1.0.1.24): bash-помощник, который дожидается выхода
        /// текущего процесса и только потом заменяет бинарник и запускает новый. Регресс
        /// v1.0.1.23 (репорт 7OH) показал, что запуск нового процесса из живого старого
        /// ломается: новый экземпляр натыкается на файловый лок одиночного запуска
        /// (<see cref="App.SingleInstanceActive"/>) и/или наследует изменённое окружение
        /// (LD_LIBRARY_PATH/DOTNET_*) и падает на старте, а его вывод теряется вместе с
        /// каналом закрывшегося родителя («FileNotFoundException: System.IO.Pipes»).
        /// Помощник (см. <see cref="UpdateRestartScriptBuilder"/>) делает всё ПОСЛЕ выхода:
        /// бэкап прежнего бинаря → замена → перезапуск с чистым окружением и выводом в
        /// журнал → liveness-проверка 10 с → автооткат при падении.
        /// Прямая замена из работающего процесса (TryInstallDirect + StartDetached)
        /// оставлена запасным путём — на случай, когда помощника запустить не удалось.
        /// </remarks>
        internal bool ApplyRestartNow(string target, string newBinary,
            UpdateInstallTrigger trigger = UpdateInstallTrigger.Manual)
        {
            Log.Info(TraceFlags.UpdatesFlag,
                $"Установка обновления: target={target}; new={newBinary} " +
                $"({SafeFileLength(newBinary)} байт); pid={Environment.ProcessId}.");

            // Основной путь: помощник после выхода приложения.
            var script = CreateUpdaterScript(target, newBinary, Environment.ProcessId, restart: true, trigger);
            var launched = LaunchUpdater(script);
            Log.Info(TraceFlags.UpdatesFlag, launched
                ? $"Установка обновления: помощник запущен ({script}), замена и перезапуск — после выхода приложения."
                : $"Установка обновления: помощник запустить не удалось ({script}).");
            if (launched)
            {
                // Issue #235: сбрасываем флаг «Считать версию прошлой» на всех путях обновления,
                // чтобы после перезапуска новая версия считала себя реальной текущей.
                EffectiveVersionService.ResetPrevVersionFlag();
                return true;
            }

            // Запасной путь (issue #89, v1.0.1.24): прямая замена из работающего процесса —
            // только если помощника запустить не удалось (bash недоступен и т.п.). Новый
            // процесс запускается с очищенным окружением; вывод не перехватывается —
            // это сознательная цена запасного пути.
            Log.Info(TraceFlags.UpdatesFlag,
                "Установка обновления: помощник недоступен — пробую прямую замену из работающего процесса.");
            if (TryInstallDirect(target, newBinary))
            {
                EffectiveVersionService.ResetPrevVersionFlag();
                TryDelete(newBinary);
                TryDelete(newBinary + ".etag");

                if (StartDetached(target))
                {
                    Log.Info(TraceFlags.UpdatesFlag,
                        "Установка обновления: бинарник заменён, новый процесс запущен.");
                }
                else
                {
                    Log.Info(TraceFlags.UpdatesFlag,
                        "Установка обновления: бинарник заменён, но перезапуск не удался — " +
                        "приложение нужно запустить вручную.");
                }

                return true;
            }

            Log.Info(TraceFlags.UpdatesFlag,
                "Установка обновления: ни помощник, ни прямая замена не сработали.");
            return false;
        }

        /// <summary>
        /// Прямая установка обновления из работающего процесса (issue #89): staged-копия
        /// рядом с целью, chmod +x, атомарное переименование поверх работающего бинаря.
        /// Возвращает true, если файл успешно заменён.
        /// </summary>
        internal bool TryInstallDirect(string target, string newBinary)
        {
            try
            {
                var dir = Path.GetDirectoryName(target);
                if (string.IsNullOrWhiteSpace(dir) || !IsDirectoryWritable(dir))
                {
                    Log.Info(TraceFlags.UpdatesFlag,
                        $"Установка обновления: каталог «{dir}» недоступен на запись — прямая замена невозможна.");
                    return false;
                }

                // Бэкап прежнего бинаря до замены (issue #89, v1.0.1.24): если
                // перезапущенный процесс упадёт, пользователь сможет восстановить
                // рабочую версию; при успешном старте новый процесс удалит бэкап
                // сам (UpdateService.CleanupUpdateBackup).
                try
                {
                    var backup = UpdateRestartScriptBuilder.GetBackupPath(target);
                    File.Copy(target, backup, overwrite: true);
                    Log.Info(TraceFlags.UpdatesFlag, $"Установка обновления: бэкап прежнего бинаря — {backup}.");
                }
                catch (Exception backupEx)
                {
                    Log.Info(TraceFlags.UpdatesFlag,
                        $"Установка обновления: бэкап не создан ({backupEx.GetType().Name}: " +
                        $"{backupEx.Message}) — автооткат будет невозможен.");
                }

                var staged = Path.Combine(dir, $".cm-update-staged-{Guid.NewGuid():N}");
                Log.Info(TraceFlags.UpdatesFlag, $"Установка обновления: копирование {newBinary} → {staged}.");
                File.Copy(newBinary, staged, overwrite: true);

                // Признак исполняемого (rwxr-xr-x): File.SetUnixFileMode доступен на Linux;
                // сбой не фатален, пока копия наследует права каталога — но без бита
                // исполнения перезапуск не стартовал бы, поэтому сбой честно фиксируется.
                // Блок компилируется только в Linux-сборку (#if LINUX), но анализатор
                // считает файл кросс-платформенным — глушим CA1416 (паттерн NoteCrypto.cs).
#pragma warning disable CA1416
                try
                {
                    File.SetUnixFileMode(staged,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                        UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                        UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                    Log.Info(TraceFlags.UpdatesFlag, "Установка обновления: права 0755 выставлены.");
                }
#pragma warning restore CA1416
                catch (Exception chmodEx)
                {
                    Log.Info(TraceFlags.UpdatesFlag,
                        $"Установка обновления: SetUnixFileMode не удался ({chmodEx.GetType().Name}: " +
                        $"{chmodEx.Message}) — продолжаю, права проверит запуск.");
                }

                Log.Info(TraceFlags.UpdatesFlag, $"Установка обновления: rename {staged} → {target}.");
                File.Move(staged, target, overwrite: true);
                Log.Info(TraceFlags.UpdatesFlag, "Установка обновления: замена бинарника выполнена.");
                return true;
            }
            catch (Exception ex)
            {
                Log.Info(TraceFlags.UpdatesFlag,
                    $"Установка обновления: прямая замена не удалась — {ex.GetType().Name}: {ex.Message}.");
                return false;
            }
        }

        /// <summary>
        /// Запускает приложение отдельным (detached) процессом: UseShellExecute=false
        /// без перенаправления потоков — процесс не привязан к текущему и переживает
        /// его выход. Возвращает true, если процесс запущен.
        /// </summary>
        private static bool StartDetached(string target)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = target,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(target) ?? string.Empty
                };

                // Чистое окружение (issue #89, v1.0.1.24): тот же набор, что и в
                // помощнике — DOTNET_*/COREHOST_*/LD_* убираются, маркер CM_UPDATE_CHILD
                // разрешает новому процессу удалить бэкап после успешного старта.
                foreach (var name in new List<string>(psi.Environment.Keys))
                {
                    if (name.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("COREHOST_", StringComparison.OrdinalIgnoreCase) ||
                        name is "LD_LIBRARY_PATH" or "LD_PRELOAD" or "LD_AUDIT")
                    {
                        psi.Environment.Remove(name);
                    }
                }
                psi.Environment["CM_UPDATE_CHILD"] = "1";

                return Process.Start(psi) is not null;
            }
            catch (Exception ex)
            {
                Log.Info(TraceFlags.UpdatesFlag,
                    $"Установка обновления: перезапуск не удался — {ex.GetType().Name}: {ex.Message}.");
                return false;
            }
        }

        /// <summary>Применяет обновление режимом «Обновить после закрытия». Возвращает true при успехе.</summary>
        internal bool ApplyAfterClose(string target, string newBinary,
            UpdateInstallTrigger trigger = UpdateInstallTrigger.Manual)
        {
            Log.Info(TraceFlags.UpdatesFlag,
                $"Установка обновления (после закрытия): target={target}; new={newBinary} " +
                $"({SafeFileLength(newBinary)} байт).");
            var script = CreateUpdaterScript(target, newBinary, Environment.ProcessId, restart: false, trigger);
            var launched = LaunchUpdater(script);
            Log.Info(TraceFlags.UpdatesFlag, launched
                ? $"Установка обновления (после закрытия): помощник запущен ({script})."
                : $"Установка обновления (после закрытия): помощник запустить не удалось ({script}).");
            if (launched)
                EffectiveVersionService.ResetPrevVersionFlag();
            return launched;
        }

        /// <summary>
        /// Применяет обновление установки в системном каталоге с повышением прав: создаёт
        /// временный bash-сценарий и запускает его через <c>pkexec</c>. Возвращает true,
        /// если процесс повышения прав удалось запустить (graphical PolicyKit-диалог).
        /// </summary>
        internal async Task<bool> ApplyPrivilegedUpdateAsync(string target, string newBinary)
        {
            var readyMarker = Path.Combine(
                EnsureUpdateDirectory(), $"priv-ready-{Guid.NewGuid():N}");
            var script = CreatePrivilegedUpdaterScript(
                target, newBinary, Environment.ProcessId, readyMarker);

            using var process = LaunchPrivilegedUpdater(script);
            if (process is null)
            {
                CleanUpdateLeftovers(script, newBinary);
                return false;
            }

            try
            {
                var granted = await WaitForPrivilegedUpdaterAsync(process, readyMarker)
                    .ConfigureAwait(true);
                if (!granted)
                    CleanUpdateLeftovers(script, newBinary);
                else
                    EffectiveVersionService.ResetPrevVersionFlag();
                return granted;
            }
            finally
            {
                TryDelete(readyMarker);
            }
        }

        /// <summary>Удаляет временные файлы обновления, если помощник до них не добрался.</summary>
        private static void CleanUpdateLeftovers(string script, string newBinary)
        {
            TryDelete(script);
            TryDelete(newBinary);

            try
            {
                // Каталог этого запуска убирается, только если в нём больше ничего нет.
                var dir = Path.GetDirectoryName(script);
                if (dir is not null && Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                {
                    Directory.Delete(dir);
                    if (string.Equals(dir, _updateDirectory, StringComparison.Ordinal))
                        _updateDirectory = null;
                }
            }
            catch
            {
                // Пустой каталог в %TEMP% не мешает работе.
            }
        }

        /// <summary>
        /// Дожидается ответа пользователя на запрос PolicyKit. Помощник, получив права,
        /// первым делом создаёт файл-маркер: его появление означает, что пароль принят
        /// и сценарий работает. Дальше помощник ждёт нашего выхода, поэтому дожидаться
        /// завершения самого <c>pkexec</c> нельзя — это взаимная блокировка. Возвращает
        /// false, если пользователь отказался (pkexec вышел с ненулевым кодом) или ответа
        /// не было дольше <see cref="PrivilegedUpdateTimeout"/>.
        /// </summary>
        private static async Task<bool> WaitForPrivilegedUpdaterAsync(Process process, string readyMarker)
        {
            // Отсчёт по Stopwatch, а не по часам: перевод системного времени не должен
            // ни обрывать ожидание, ни продлевать его.
            var waited = Stopwatch.StartNew();
            while (waited.Elapsed < PrivilegedUpdateTimeout)
            {
                if (File.Exists(readyMarker))
                    return true;

                if (process.HasExited)
                {
                    // Помощник, получивший права, живёт до нашего выхода. Ранний выход —
                    // это отказ в PolicyKit (код 126), сбой запуска (127) или ошибка сценария.
                    return File.Exists(readyMarker);
                }

                await Task.Delay(200).ConfigureAwait(true);
            }

            // Маркер мог появиться в последнюю паузу: проверяем ещё раз, иначе снятый запрос
            // разошёлся бы с уже работающим помощником.
            if (File.Exists(readyMarker))
                return true;

            // Ответа так и не было: снимаем запрос, чтобы диалог пароля не остался висеть,
            // и дожидаемся конца, потому что Kill возвращается раньше завершения процесса.
            try
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token)
                    .ConfigureAwait(true);
            }
            catch { /* процесс мог завершиться сам, ждать больше нечего */ }

            return File.Exists(readyMarker);
        }

        /// <summary>Закрывает текущее приложение (вызывается после успешного запуска помощника).</summary>
        internal void ShutdownNow()
        {
            // Диагностика issue #153: фиксируем, что закрытие окна — это применение обновления,
            // а не сбой. Если в логе появилась эта запись и следом managed exit из App — значит
            // «самозакрытие» вызвано автообновлением, а не рендером/вводом окружения.
            try
            {
                var note =
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Обновление: помощник запущен, закрываем приложение для перезапуска.";
                Console.WriteLine(note);
                var dataDir = Workspace1C.Services.PlatformPaths.AppDataDirectory;
                Directory.CreateDirectory(dataDir);
                File.AppendAllText(Path.Combine(dataDir, "errors.log"), note + Environment.NewLine);
            }
            catch { /* логирование не должно мешать закрытию */ }

            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                        desktop.Shutdown();
                }
                catch
                {
                    // При любом сбое завершаем процесс явно, чтобы помощник мог заменить бинарник.
                    Environment.Exit(0);
                }
            });
        }

        /// <summary>
        /// Создаёт временный bash-сценарий, который дожидается завершения основного процесса
        /// (по PID), заменяет текущий исполняемый файл скачанным (chmod +x) и удаляет сам скрипт.
        /// Если <paramref name="restart"/> равен true — после замены перезапускает приложение.
        /// Возвращает путь к созданному скрипту.
        /// <para>
        /// Замена идёт переименованием внутри каталога цели, а не копированием поверх:
        /// <c>cp</c> при занятом файле удаляет его и создаёт заново, поэтому обрыв на
        /// середине оставил бы обрезанный исполняемый файл. Ожидание завершения процесса
        /// в режиме «после закрытия» безусловное, как в версии для Windows: обещание
        /// «применится при закрытии» не должно нарушаться по истечении таймаута.
        /// </para>
        /// </summary>
        private static string CreateUpdaterScript(string target, string newBinary, int currentPid, bool restart,
            UpdateInstallTrigger trigger)
        {
            var scriptPath = Path.Combine(
                EnsureUpdateDirectory(), $"apply-update-{Guid.NewGuid():N}.sh");

            // Тело сценария строит чистый класс UpdateRestartScriptBuilder (issue #89,
            // v1.0.1.24): ожидание выхода приложения, бэкап прежнего бинаря, замена,
            // перезапуск с чистым окружением, выводом в журнал перезапуска и автооткатом.
            // Журнал перезапуска отдельный: в него пишет ПЕРЕЗАПУЩЕННОЕ приложение ещё
            // долго после выхода помощника, поэтому удалять его помощнику нельзя.
            var script = UpdateRestartScriptBuilder.Build(
                target, newBinary, currentPid, restart,
                EnsureUpdaterLogPath(), EnsureRestartLogPath(),
                // Issue #216 (216.1): ключ сворачивания в трей передаётся при перезапуске только
                // при АВТОматическом обновлении И запуске со сворачиванием; ручное обновление
                // окно не прячет (чистая политика RelaunchArgumentFor(trigger)).
                StartupLaunchContext.RelaunchArgumentFor(trigger));

            Directory.CreateDirectory(Path.GetDirectoryName(scriptPath)!);
            WriteShellScript(scriptPath, script);
            return scriptPath;
        }

        /// <summary>
        /// Запускает временный bash-помощник detached, без ожидания его завершения.
        /// Возвращает true, если процесс удалось запустить.
        /// </summary>
        private static bool LaunchUpdater(string scriptPath)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(scriptPath)!);
                // Запускаем bash на сценарии; CreateNoWindow уводит процесс с терминала,
                // поэтому он продолжит работу и после выхода основного процесса.
                var psi = new ProcessStartInfo
                {
                    FileName = "/usr/bin/env",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                psi.ArgumentList.Add("bash");
                psi.ArgumentList.Add(scriptPath);
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Определяет, установлен ли текущий исполняемый файл из deb-пакета. Спрашивает у
        /// <c>dpkg -S</c>, какому пакету принадлежит файл: exit code 0 означает, что файл
        /// отслеживается системным пакетным менеджером. Если dpkg недоступен или файл не
        /// принадлежит пакету — возвращает false.
        /// </summary>
        private static bool IsDebPackage(string target)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "dpkg",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                psi.ArgumentList.Add("-S");
                psi.ArgumentList.Add(target);

                using var process = Process.Start(psi);
                if (process is null)
                    return false;

                // dpkg -S завершается нулём только если файл принадлежит установленному пакету.
                if (!process.WaitForExit(15000))
                {
                    try { process.Kill(); } catch { /* процесс мог завершиться сам */ }
                    return false;
                }
                return process.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Создаёт временный bash-сценарий для обновления установки в системном каталоге с
        /// повышением прав. Дожидается завершения основного процесса (по PID), заменяет
        /// исполняемый файл скачанным и перезапускает приложение. В отличие от
        /// <see cref="CreateUpdaterScript"/>, запускается через pkexec (root), поэтому
        /// перезапуск выполняется от имени обычного пользователя через <c>runuser</c>,
        /// чтобы приложение не осталось работать под правами администратора.
        /// </summary>
        private static string CreatePrivilegedUpdaterScript(
            string target, string newBinary, int currentPid, string readyMarker)
        {
            var scriptPath = Path.Combine(
                EnsureUpdateDirectory(), $"apply-update-priv-{Guid.NewGuid():N}.sh");

            // Имя обычного пользователя для перезапуска после замены под root.
            var userName = Bq(Environment.UserName);

            // Сценарий работает от root, а runuser не наследует окружение сеанса.
            // Без переменных графического сеанса перезапущенное приложение не найдёт
            // дисплей и молча закроется, то есть обновление пройдёт, а окно не вернётся.
            var sessionEnvironment = BuildRestartEnvironment();

            var script = $@"#!/usr/bin/env bash
set -u
TARGET='{Bq(target)}'
NEW='{Bq(newBinary)}'
STAGED=""$TARGET.cm-update-$$""
PID_TARGET={currentPid}
USER_NAME='{userName}'
RESTART_ENV=({sessionEnvironment})
READY='{Bq(readyMarker)}'

# Замена готовится до отметки: копия рядом с целью доказывает, что права получены
# и записать в целевой каталог удалось. Только после этого приложению разрешается
# закрыться, иначе оно закрывалось бы навстречу обновлению, которое не состоится.
if ! cp -f ""$NEW"" ""$STAGED""; then
  rm -f ""$STAGED""
  exit 1
fi
if ! chmod +x ""$STAGED""; then
  rm -f ""$STAGED""
  exit 1
fi
if ! : > ""$READY""; then
  rm -f ""$STAGED""
  exit 1
fi

# Ожидание завершения основного процесса, чтобы не было гонки при замене файла.
i=0
while kill -0 ""$PID_TARGET"" 2>/dev/null && [ $i -lt 300 ]; do
  sleep 1
  i=$((i+1))
done
sleep 1

# Приложение вышло — остаётся атомарное переименование подготовленной копии.
if ! mv -f ""$STAGED"" ""$TARGET""; then
  rm -f ""$STAGED""
  exit 1
fi

# Перезапуск приложения от имени обычного пользователя, а не root: скрипт работает
# с правами администратора, а приложение должно вернуться к обычным пользователям.
if [ -n ""$USER_NAME"" ] && command -v runuser >/dev/null 2>&1; then
  runuser -u ""$USER_NAME"" -- env ""${{RESTART_ENV[@]}}"" nohup ""$TARGET"" >/dev/null 2>&1 &
else
  nohup ""$TARGET"" >/dev/null 2>&1 &
fi

# Убираем временный бинарник, сам скрипт и опустевший каталог обновления.
WORK_DIR=""$(dirname ""$0"")""
rm -f ""$NEW""
rm -f ""$0""
rmdir ""$WORK_DIR"" 2>/dev/null || true
";

            Directory.CreateDirectory(Path.GetDirectoryName(scriptPath)!);
            WriteShellScript(scriptPath, script);
            return scriptPath;
        }

        /// <summary>
        /// Запускает сценарий обновления с повышением прав через <c>pkexec env bash</c>.
        /// pkexec показывает графический диалог PolicyKit для ввода пароля администратора;
        /// пароль в терминале из GUI не запрашивается. Возвращает true, если процесс удалось
        /// запустить. Если pkexec недоступен — возвращает false (обновление недоступно).
        /// </summary>
        private static Process? LaunchPrivilegedUpdater(string scriptPath)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(scriptPath)!);
                // «env» обязателен: политика pkexec по умолчанию разрешает выполнение
                // только /usr/bin/env, что и используется как обходной путь для запуска
                // произвольной команды с правами администратора.
                var psi = new ProcessStartInfo
                {
                    FileName = "pkexec",
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                psi.ArgumentList.Add("env");
                psi.ArgumentList.Add("bash");
                psi.ArgumentList.Add(scriptPath);
                return Process.Start(psi);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Собирает присваивания переменных графического сеанса для перезапуска приложения
        /// после обновления с правами администратора. Пустые значения пропускаются.
        /// </summary>
        private static string BuildRestartEnvironment()
        {
            string[] names =
            [
                "DISPLAY", "XAUTHORITY", "WAYLAND_DISPLAY",
                "XDG_RUNTIME_DIR", "XDG_SESSION_TYPE", "DBUS_SESSION_BUS_ADDRESS"
            ];

            var assignments = new List<string>();
            foreach (var name in names)
            {
                var value = Environment.GetEnvironmentVariable(name);
                if (!string.IsNullOrEmpty(value))
                    assignments.Add($"{name}='{Bq(value)}'");
            }

            return string.Join(' ', assignments);
        }

        /// <summary>Экранирует строку для одинарных кавычек bash: ' → '\''.</summary>
        private static string Bq(string value) => value.Replace("'", "'\\''");

        /// <summary>
        /// Описание релиза для передачи в диалог подтверждения (issue #116):
        /// в ручных режимах (<see cref="AppUpdateMode.Manual"/>, <see cref="AppUpdateMode.NotifyOnly"/>)
        /// возвращается <c>null</c> — блок «Что нового» в диалоге не показывается;
        /// в автоматических режимах — тело релиза, как раньше.
        /// </summary>
        private string? ReleaseNotesForDialog(ReleaseInfo release)
            => AppUpdateModeHelper.ShouldShowReleaseNotes(Mode) ? release.Body : null;

        /// <summary>
        /// Запрашивает подтверждение скачивания/применения обновления. На Avalonia
        /// показывает также описание релиза «Что нового» в формате markdown
        /// (в ручных режимах не показывается — issue #116).
        /// </summary>
        private bool ConfirmUpdate(string summary, string? body)
        {
            var title = LocalizationManager.T("Update.NewVersionAvailable");
            return _dialogs is AvaloniaDialogService avalonia
                ? avalonia.ConfirmUpdate(summary, body, title)
                : _dialogs.Confirm(summary, title);
        }

        /// <summary>
        /// Issue #139 (1.0.1.84): подтверждение перезапуска после скачивания.
        /// Для Avalonia-диалогов окно строится по содержимому (<c>fitContent</c>) —
        /// те же правила, что у окна «Доступна новая версия…»: ограничение рабочей
        /// областью и перенос кнопок. Для прочих реализаций — обычное подтверждение.
        /// </summary>
        private bool ConfirmRestartNow(string message)
        {
            var title = LocalizationManager.T("Update.NewVersionAvailable");
            return _dialogs is AvaloniaDialogService avalonia
                ? avalonia.ConfirmFitContent(message, title)
                : _dialogs.Confirm(message, title);
        }

        /// <summary>
        /// Как <see cref="ConfirmUpdate"/>, но с кнопкой «Пропустить эту версию»
        /// (issue #116). Для диалоговой службы без поддержки пропуска кнопка не
        /// добавляется — возвращается обычный результат «Да/Нет».
        /// </summary>
        private UpdateDialogResult ConfirmUpdateWithResult(
            string summary, string? body, ReleaseInfo release)
        {
            var title = LocalizationManager.T("Update.NewVersionAvailable");
            var skipText = LocalizationManager.T("Update.SkipVersion");
            // Issue #116 (1.0.1.82): основная кнопка — «Обновить»; в ручных режимах,
            // где описание скрыто, под сообщением есть ссылка «Что нового».
            var okText = LocalizationManager.T("Update.Update");
            var notesLinkText = body is null ? LocalizationManager.T("Update.WhatsNewLink") : null;
            return _dialogs is AvaloniaDialogService avalonia
                ? avalonia.ConfirmUpdateWithSkip(
                    summary, body, skipText, title,
                    okText,
                    notesLinkText,
                    notesLinkText is null ? null : () => ShowNewVersionNotes(release))
                : _dialogs.Confirm(summary, title)
                    ? UpdateDialogResult.Confirmed
                    : UpdateDialogResult.Cancelled;
        }

        /// <summary>
        /// Открывает стандартный диалог изменений новой версии (issue #116, 1.0.1.82)
        /// из ссылки «Что нового» в диалоге обновления. Сбой показа не должен ломать
        /// сам диалог обновления.
        /// </summary>
        private void ShowNewVersionNotes(ReleaseInfo release)
        {
            try
            {
                var settings = AppServices.GetRequiredService<IInfobaseRepository>().LoadSettings();
                var dialog = new Workspace1C.WhatsNewWindow(
                    settings, NormalizeTag(release.TagName), release.Body);
                dialog.ShowDialogSync();
            }
            catch
            {
                // Ссылка вспомогательная — молча пропускаем сбой.
            }
        }

        /// <summary>
        /// Показывает диалог «самообновление недоступно» с кликабельной ссылкой на
        /// страницу выпуска (issue #225). Ссылка открывается в браузере по умолчанию.
        /// Запасной путь для диалоговой службы без поддержки ссылок — обычное сообщение
        /// с текстовым адресом страницы.
        /// </summary>
        private void ShowManualUpdateDialog(string message, string? releaseUrl)
        {
            ShowOnUi(() =>
            {
                if (_dialogs is AvaloniaDialogService avalonia)
                {
                    avalonia.ShowManualUpdate(
                        message, releaseUrl ?? string.Empty,
                        LocalizationManager.T("Update.NewVersionAvailable"));
                    return;
                }

                if (!string.IsNullOrWhiteSpace(releaseUrl))
                    message += Environment.NewLine + Environment.NewLine + releaseUrl;
                _dialogs.ShowInfo(message, LocalizationManager.T("Update.NewVersionAvailable"));
            });
        }

        /// <summary>Выполняет действие в UI-потоке, если вызывающий поток — не UI.</summary>
        private static void ShowOnUi(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                action();
                return;
            }
            Dispatcher.UIThread.InvokeAsync(action);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Не критично — временный файл останется в %TEMP%.
            }
        }
    }
}
#endif
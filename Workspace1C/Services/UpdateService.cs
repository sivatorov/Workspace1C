#if WINDOWS
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Workspace1C.Localization;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Подсистема автоматического обновления (Windows/WPF). Запускает фоновую проверку
/// новых версий через GitHub Releases, показывает диалог «Доступна новая версия»
/// и обрабатывает выбор пользователя. При подтверждении скачивает self-contained
/// single-file <c>Workspace1C.exe</c> и заменяет текущий исполняемый файл
/// через временный PowerShell-помощник, после чего перезапускает приложение.
/// </summary>
public sealed class UpdateService : IAppUpdateService
{
    /// <summary>Репозиторий GitHub, откуда берётся последний выпуск.</summary>
    private const string RepoBaseUrl = "https://github.com/sivatorov/Workspace1C";

    /// <summary>Каталог (относительно %TEMP%) для загрузки и временных скриптов обновления.</summary>
    private const string UpdateTempDir = @"Workspace1C\update";

    /// <summary>ключ локализации заголовка окна результата проверки обновлений (issue #23):
    /// «Проверка обновлений», единый для всех исходов (ошибка/актуально/сбой загрузки).</summary>
    private const string CheckResultTitleKey = "Updates.CheckTitle";

    private readonly GitHubReleaseService _gitHub;
    private readonly IDialogService _dialogs;
    private readonly INotificationService _notifications;
    private readonly PendingUpdateStore _pendingUpdate;
    private readonly HttpClient _http;

    /// <summary>Id записи self-update в <see cref="BackgroundDownloadManager"/> (issue #22):
    /// фоновая и ручная проверки (и задание UpdateApp) регистрируются в общем реестре
    /// загрузок, чтобы не писать в один временный файл параллельно. Устанавливается
    /// в <see cref="DownloadAsync"/> перед скачиванием, сбрасывается после завершения.</summary>
    private string? _downloadEntryId;
    private CancellationToken _downloadEntryToken;

    /// <summary>
    /// Флаг «автоматически обновлять приложение без подтверждения». Если включён —
    /// при обнаружении новой версии файл скачивается и обновление применяется
    /// молча (без диалога) через <see cref="DownloadAndInstallAutoAsync"/>. Если
    /// выключен — показывается единый диалог <see cref="UpdateAvailableWindow"/>
    /// с вопросом «Перезапустить сейчас / Обновить после закрытия». Значение
    /// устанавливается из настроек при старте приложения в <c>App.OnStartup</c>.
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
    /// также ставит устаревший флаг <see cref="AutoUpdateEnabled"/> (совместимость со старым кодом).
    /// </summary>
    public void ApplyUpdateMode(AppUpdateMode mode)
    {
        Mode = mode;
        AutoUpdateEnabled = mode == AppUpdateMode.InstallOnStartup;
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

    /// <summary>Тег релиза, который пользователь уже увидел в ручном действии:
    /// фоновая проверка не должна «догонять» его тем же уведомлением.</summary>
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
            System.Diagnostics.Debug.WriteLine("[updates] Периодическая проверка обновлений запущена");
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
    /// кэша нет и нужна фоновая проверка (её запускает подписчик на
    /// <see cref="TraceFlags.SettingsSaved"/>).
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
    /// <see cref="TraceFlags.PrevVersionFlag"/> доступность обновления пересчитывается
    /// сразу; если кэшированного релиза нет — планируется фоновая проверка.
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
    /// <see cref="DownloadNewExeCoreAsync"/> — тот же путь, что и в режиме «Обновлять
    /// при запуске»: единый реестр фоновых загрузок, проверка размера/сигнатуры,
    /// single-writer. Повторные вызовы при уже идущей или завершённой (готовой)
    /// загрузке того же релиза ничего не делают.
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

        // Параллельно две загрузки не запускаем: если одна уже идёт, запоминаем
        // самый новый релиз и начнём его сразу после завершения текущей.
        if (System.Threading.Interlocked.CompareExchange(ref _backgroundDownloadBusy, 1, 0) != 0)
        {
            System.Threading.Volatile.Write(ref _pendingBackgroundDownload, release);
            return;
        }

        _ = DownloadInBackgroundAsync(release);
    }

    /// <summary>
    /// Тело фоновой загрузки (issue #116): по успешном завершении предыдущий
    /// скачанный файл обновления удаляется
    /// (<see cref="UpdateDownloadCleanup.RemoveStaleDownload"/>) и публикуется
    /// состояние «готов к установке» через <see cref="ReadyStateChanged"/>.
    /// </summary>
    private async Task DownloadInBackgroundAsync(ReleaseInfo release)
    {
        try
        {
            var previousReadyPath = ReadyFilePath;
            var (path, _) = await DownloadNewExeCoreAsync(release).ConfigureAwait(false);
            if (path is null)
                return;

            // Успешная загрузка: устаревший скачанный файл обновления больше не нужен.
            // При неудаче (path == null) старый файл остаётся нетронутым.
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
            var pending = System.Threading.Interlocked.Exchange(ref _pendingBackgroundDownload, null);
            if (pending is not null)
                StartBackgroundDownload(pending);
        }
    }

    /// <summary>
    /// Применяет уже скачанный файл обновления (issue #116): тот же путь, что и
    /// автообновление — создаётся помощник замены exe (<see cref="ApplyRestartNow"/>)
    /// и записывается маркер pending_update.json. Закрытие приложения выполняет
    /// вызывающий (после показа подтверждения), как и в диалоговом пути
    /// «Перезапустить сейчас». Возвращает true при успехе.
    /// </summary>
    public bool ApplyReadyInstall(ReleaseInfo release)
    {
        try
        {
            if (!IsReadyFor(release))
                return false;
            var newExe = ReadyFilePath!;
            var targetExe = ResolveTargetExe();
            if (targetExe is null)
                return false;

            // Issue #216 (216.1): установку инициировал пользователь — ручной триггер
            // (при перезапуске окно не сворачивается в трей).
            if (!ApplyRestartNow(targetExe, newExe, UpdateInstallTrigger.Manual))
                return false;

            // Маркер об успешном обновлении (issue #10): уведомление о завершении
            // отправит новая версия при следующем старте. Issue #116: установку
            // инициировал пользователь («Установить» в диалоге) — уведомление
            // «Приложение обновлено» после перезапуска не нужно.
            try { _pendingUpdate.Write(release.TagName, release.Body, release.HtmlUrl, notifyOnNextStart: false); }
            catch { /* маркер сервисный — установка не должна срываться */ }

            // Issue #129: флаг «Считать версию прошлой» сбрасывается — новая версия
            // после перезапуска снова считает себя реальной текущей.
            EffectiveVersionService.ResetPrevVersionFlag();

            SetReadyState(null, null);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Открывает диалог обновления для уже скачанного релиза (issue #116): без
    /// сетевой проверки — файл готов, окно <see cref="UpdateAvailableWindow"/>
    /// само покажет кнопку «Обновить». Клик по значку готовности в статус-баре.
    /// </summary>
    public void ShowReadyInstallDialog()
    {
        var release = ReadyRelease;
        if (release is null || !IsReadyFor(release))
            return;
        ShowUpdateDialog(release);
    }

    /// <summary>
    /// Событие прогресса скачивания exe. Значение — проценты 0–100. Если длина файла
    /// заранее неизвестна (сервер не отдал Content-Length), передаётся −1, что означает
    /// «неопределённый прогресс» (индикатор переводится в режим IsIndeterminate).
    /// Вызывается из фонового потока, поэтому подписчик должен сам перейти в UI-поток.
    /// </summary>
    public event Action<double>? DownloadProgressChanged;

    /// <summary>
    /// Событие окончания попытки скачивания (успех или неудача). Нужно, чтобы скрыть
    /// индикатор прогресса в строке состояния главного окна. Также вызывается из фона.
    /// </summary>
    public event Action? DownloadFinished;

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
        // Self-contained single-file exe может весить десятки МБ — таймаут больше, чем у API.
        _http.Timeout = TimeSpan.FromMinutes(20);
    }

    /// <summary>
    /// Проверяет наличие новой версии приложения. Если версия новее — при включённом
    /// <see cref="AutoUpdateEnabled"/> применяет обновление молча (без диалога) через
    /// <see cref="DownloadAndInstallAutoAsync"/>, иначе показывает единый диалог
    /// обновления. Вызывается из фона; переход в UI-поток выполняется внутри через
    /// Dispatcher, поэтому сам метод не блокирует интерфейс. Ошибки сети/парсинга и
    /// отображения диалога не всплывают наружу.
    /// </summary>
    public async Task CheckForUpdatesAsync()
    {
        try
        {
            var release = await _gitHub.GetLatestReleaseAsync().ConfigureAwait(false);
            if (release is null)
                return;

            // Сравниваем с текущей версией приложения. Issue #129: при включённом
            // «Считать версию прошлой» сравнение идёт с ЭФФЕКТИВНОЙ (понижённой)
            // версией — иначе обновление на свою же сборку не предлагалось.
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
                    // готовность, клик по нему открывает диалог со списком изменений
                    // и кнопкой «Обновить» (применение готового файла).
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
    /// Ручная проверка обновлений (кнопка «Проверить обновления» во вкладке «О программе»).
    /// В отличие от фоновой, явно сообщает пользователю результат: ошибку проверки,
    /// «версия актуальна» или показывает диалог о доступной новой версии.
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

            // Остальные режимы (issue #116), а также пропущенная версия в любом режиме
            // (issue #155) — показываем единый диалог, который сам скачивает файл и
            // задаёт вопрос «Перезапустить сейчас / Обновить после закрытия».
            var app = Application.Current;
            if (app is null)
                return;

            await app.Dispatcher.InvokeAsync(() => ShowUpdateDialog(release, plan.WasSkipped));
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
    /// Показывает единый модальный диалог обновления. Окно само скачивает файл,
    /// отображает прогресс и по завершении спрашивает, как применить обновление
    /// («Перезапустить сейчас» или «Обновить после закрытия») — без системного
    /// MessageBox. Все ошибки обрабатываются внутри окна/метода.
    /// <para>Issue #116: в ручных режимах (<see cref="AppUpdateMode.Manual"/>,
    /// <see cref="AppUpdateMode.NotifyOnly"/>) блок «Что нового» в диалоге скрывается —
    /// пользователь сам запросил обновление и уже знает, что ищет.</para>
    /// </summary>
    private void ShowUpdateDialog(ReleaseInfo release, bool wasSkipped = false)
    {
        // Issue #116: открытие диалога — тоже действие пользователя; фоновые
        // уведомления на это время подавлены.
        BeginUserAction();
        try
        {
            var window = new UpdateAvailableWindow(
                release, this, AppUpdateModeHelper.ShouldShowReleaseNotes(Mode), wasSkipped);
            window.ShowDialog();
        }
        catch
        {
            // Диалог не должен ронять приложение.
        }
        finally
        {
            EndUserAction();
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
    /// Скачивает Windows-версию (single-file exe) из GitHub releases во временный файл
    /// с отображением прогресса в строке состояния главного окна (событие
    /// <see cref="DownloadProgressChanged"/>) и сразу применяет обновление режимом
    /// «Перезапустить сейчас», не задавая пользователю вопросов. ПРИМЕЧАНИЕ: метод
    /// сохранён для совместимости, но больше НЕ вызывается — как фоновая, так и ручная
    /// проверка всегда открывают единый диалог <see cref="UpdateAvailableWindow"/>,
    /// который сам скачивает файл и спрашивает пользователя, как применить обновление.
    /// </summary>
    /// <returns>
    /// <c>true</c> — обновление применено: файл скачан, помощник запущен, маркер
    /// <c>pending_update.json</c> записан и приложение закрывается для перезапуска;
    /// <c>false</c> — применить не удалось. Ошибки по-прежнему показываются, но наружу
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
                // Прямой ссылки на exe нет. Браузер/GitHub не открываем — просто
                // сообщаем пользователю, что загрузить обновление невозможно.
                ShowErrorOnUi(LocalizationManager.T("Update.NoDownloadUrl"));
                return false;
            }

            var targetExe = ResolveTargetExe();
            if (targetExe is null)
            {
                ShowErrorOnUi(LocalizationManager.T("Update.InstallFailed"));
                return false;
            }

            // Скачивание выполняется в фоне; прогресс передаётся в реестр фоновых загрузок
            // (единый индикатор главного окна) через ReportToBackgroundManager.
            var (newExe, joinedExisting) = await DownloadNewExeCoreAsync(release);

            // issue #22 (1.0.0.28): загрузка того же файла уже идёт (фоновая проверка +
            // ручная кнопка + задание UpdateApp) — мы присоединились к существующей
            // операции, а не скачали файл заново. Применять обновление повторно не нужно:
            // первый запуск применит и перезапустит приложение.
            if (joinedExisting)
                return true;

            if (newExe is null)
            {
                ShowErrorOnUi(LocalizationManager.T("Update.DownloadFailed"));
                return false;
            }

            // Автоматический режим всегда применяет обновление с перезапуском «сейчас».
            // Issue #216 (216.1): авто-триггер — сворачивание при перезапуске сохраняется
            // (если процесс был запущен со сворачиванием).
            if (!ApplyRestartNow(targetExe, newExe, UpdateInstallTrigger.Automatic))
            {
                ShowErrorOnUi(LocalizationManager.T("Update.InstallFailed"));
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

            // Помощник запущен — закрываем приложение, чтобы exe освободился и был заменён.
            ShutdownNow();
            return true;
        }
        catch (Exception ex)
        {
            ShowErrorOnUi(LocalizationManager.T("Update.InstallFailed") + "\n" + ex.Message);
            return false;
        }
    }

    /// <summary>
    /// Скачивает exe по прямой ссылке во временный каталог. Возвращает путь к файлу
    /// или null при сетевой ошибке / пустом файле. Временный файл удаляется при неудаче.
    /// Во время записи отчитывается о прогрессе через <see cref="DownloadProgressChanged"/>.
    /// Сначала пробуется многопоточная загрузка (issue #284: провайдер режет скорость на
    /// одно соединение; менеджеры загрузок с несколькими потоками разгоняют её до
    /// максимума). При любом сбое параллельного режима — переход к однопоточной загрузке,
    /// устойчивой к обрывам: частично скачанный файл сохраняется, а при повторе докачивается
    /// с места обрыва через HTTP Range. Это решает проблему, когда на больших файлах
    /// (десятки МБ) провайдер/прокси сбрасывает соединение и раньше скачивание каждый раз
    /// начиналось с нуля и, при повторном обрыве, падало с ошибкой «не удалось скачать
    /// обновление».
    /// <para>
    /// С 0.3.9.77 загрузка привязана к версии релиза (issue #302). Раньше все версии
    /// качались в один и тот же файл «Workspace1C.new.exe», и остаток
    /// загрузки предыдущей версии (обрыв, закрытый без применения диалог, сбой замены
    /// exe) принимался за «докачку» нового файла: загрузка «мгновенно завершалась»,
    /// а устанавливался гибрид старых и новых байт, падавший с требованием установить
    /// .NET. Теперь имя временного файла содержит версию (чужие остатки физически не
    /// подходят), докачка разрешена только при совпадении ETag ассета, а файл принимается
    /// только точного размера — ожидаемого из GitHub API либо заявленного сервером.
    /// </para>
    /// </summary>
    private async Task<(string? Path, bool JoinedExisting)> DownloadAsync(
        string url, string versionKey, long expectedSize)
    {
        var dir = Path.Combine(Path.GetTempPath(), UpdateTempDir);
        Directory.CreateDirectory(dir);
        CleanStaleUpdateFiles(dir, versionKey);

        var dest = Path.Combine(dir, TempFileName(versionKey));
        var etagPath = dest + ".etag";

        // issue #22 (1.0.0.28): StartIfNew сообщает, создана ли НОВАЯ запись. Если загрузка
        // того же целевого файла уже идёт (фоновая проверка + ручная кнопка + задание
        // UpdateApp) — вторую реальную загрузку НЕ начинаем (single-writer): файл уже пишется
        // другой операцией, повторный запуск присоединяется, не создавая ни дубликата записи,
        // ни второго индикатора. Прогресс публикуется через ReportProgress (см.
        // ReportToBackgroundManager), исход фиксируется в DownloadNewExeCoreAsync.
        var (entry, isNew) = BackgroundDownloadManager.Default.StartIfNew(
            $"app-update:{versionKey}", GitHubReleaseService.AssetDisplayName, dest);
        if (!isNew)
            return (null, true);
        _downloadEntryId = entry.Id;
        var ct = entry.Cancellation.Token;
        _downloadEntryToken = ct;

        // Быстрый запрос одного байта: узнаём ETag ассета и полный размер до докачки.
        var probe = await ProbeAssetAsync(url, ct).ConfigureAwait(false);
        if (ct.IsCancellationRequested)
            return (null, false);
        var totalBytes = probe.TotalSize;

        // Issue #129: полный файл того же размера переиспользуется, если ETag/дата
        // не противоречат серверу. Пустой ETag ответа (сбой зонда) файл не удаляет.
        var existingLength = TryGetFileLength(dest);
        var cachedMarker = UpdateDownloadCache.TryReadMarker(dest);
        if (existingLength > 0 && expectedSize > 0 && existingLength == expectedSize)
        {
            var decision = UpdateDownloadCache.Decide(
                dest, expectedSize, cachedMarker, probe.ETag, probe.LastModifiedUtc);
            if (decision == UpdateCacheDecision.Reuse)
            {
                UpdateDownloadCache.WriteReadyMarker(
                    dest, existingLength, probe.ETag ?? TryReadText(etagPath), probe.LastModifiedUtc);
                return (dest, false);
            }
            if (decision == UpdateCacheDecision.Redownload)
                TryDelete(dest);
        }

        // Сервер отдаёт не тот файл, что заявлен GitHub API (размер ассета не совпал):
        // качать такой гибрид бессмысленно, считаем загрузку неудачной (issue #302).
        // Диагностика CM_UPDATES (issue #89, 1.0.1.11): причина видна в журнале.
        if (expectedSize > 0 && totalBytes > 0 && totalBytes != expectedSize)
        {
            Log.Info(TraceFlags.UpdatesFlag,
                $"Загрузка обновления {versionKey}: размер с сервера ({totalBytes} байт) " +
                $"не совпал с ожидаемым ({expectedSize}) — загрузка не принята (issue #302).");
            return (null, false);
        }

        // Докачка допустима только в тот же ассет: ETag из прошлого сеанса обязан
        // совпадать с текущим. Отсутствие метки (остаток старой версии приложения)
        // или несовпадение — начинаем с нуля. Пустой ETag ответа (сбой зонда) остаток
        // не стирает: наказывать загрузку за временную ошибку сети нельзя.
        var storedEtag = TryReadText(etagPath);
        if (TryGetFileLength(dest) > 0
            && !string.IsNullOrEmpty(probe.ETag)
            && (string.IsNullOrEmpty(storedEtag)
                || !string.Equals(storedEtag, probe.ETag, StringComparison.Ordinal)))
        {
            TryDelete(dest);
        }
        if (!string.IsNullOrEmpty(probe.ETag))
            TryWriteText(etagPath, probe.ETag);

        // Многопоточная загрузка по HTTP Range (N сегментов). Прогресс агрегированный:
        // сумма скачанного по сегментам / общий размер, публикуется не чаще раза на процент.
        // Issue #247: передаём токен отмены из BackgroundDownloadManager, чтобы крестик в
        // статус-баре реально прерывал скачивание, а не только скрывал индикатор.
        var parallelResult = await ParallelDownloader.TryDownloadAsync(
            _http, url, dest, ReportDownloadProgressPercent, expectedSize, ct);
        if (ct.IsCancellationRequested)
            return (null, false);
        if (parallelResult is not null)
        {
            MarkDownloadComplete(parallelResult, probe.ETag ?? TryReadText(etagPath));
            return (parallelResult, false);
        }

        const int maxAttempts = 12;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (ct.IsCancellationRequested)
                return (null, false);

            // Сколько уже скачано — с этого байта продолжим (докачка через Range).
            var existing = TryGetFileLength(dest);

            // Файл уже полный — принимаем только точного размера (issue #302):
            // ни обрезанный, ни «удлинённый» остаток не считается готовым файлом.
            var accepted = totalBytes > 0 ? totalBytes : expectedSize;
            if (accepted > 0 && existing >= accepted)
            {
                if (existing == accepted)
                {
                    MarkDownloadComplete(dest, probe.ETag ?? TryReadText(etagPath));
                    return (dest, false);
                }
                // Длиннее ожидаемого — повреждён, начинаем заново.
                TryDelete(dest);
                existing = 0;
            }

            try
            {
                var result = await DownloadChunkAsync(url, dest, existing, totalBytes, ct);
                if (result.FullTotal > 0)
                    totalBytes = result.FullTotal;
                if (result.Completed)
                {
                    var size = TryGetFileLength(dest);
                    accepted = expectedSize > 0 ? expectedSize : totalBytes;
                    // Ровный размер: прежняя проверка «>=» пропускала бы лишние хвосты.
                    // Без эталона вовсе (обе стороны размер не сообщили) — как раньше,
                    // принимаем любой непустой файл.
                    if (accepted > 0 ? size == accepted : size > 0)
                    {
                        MarkDownloadComplete(dest, probe.ETag ?? TryReadText(etagPath));
                        return (dest, false);
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Log.Info(TraceFlags.UpdatesFlag,
                    $"Загрузка обновления {versionKey} отменена пользователем (issue #247).");
                return (null, false);
            }
            catch
            {
                // Обрыв/ошибка соединения — частичный файл остаётся, повторяем с докачкой.
            }

            if (ct.IsCancellationRequested)
                return (null, false);

            if (attempt < maxAttempts)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(attempt, 5)), ct); }
                catch (OperationCanceledException) { return (null, false); }
            }
        }

        // Диагностика CM_UPDATES (issue #89, 1.0.1.11): исчерпание попыток — с причиной;
        // .etag недокачанной загрузки стирается (не остаётся мусора «в temp только .etag»).
        Log.Info(TraceFlags.UpdatesFlag,
            $"Загрузка обновления {versionKey}: не удалось скачать после {maxAttempts} попыток " +
            $"(URL={url}); скачано байт={TryGetFileLength(dest)}.");
        TryDelete(dest);
        TryDelete(etagPath);
        return (null, false);
    }

    /// <summary>
    /// Фиксирует успешную загрузку маркером <c>*.ready</c> (issue #129): размер, ETag
    /// и дата позволяют в следующий раз переиспользовать файл без сети.
    /// </summary>
    private static void MarkDownloadComplete(string dest, string? etag)
    {
        var size = TryGetFileLength(dest);
        if (size > 0)
            UpdateDownloadCache.WriteReadyMarker(dest, size, etag, null);
    }

    /// <summary>Имя временного файла загрузки, привязанное к версии релиза (issue #302).</summary>
    private static string TempFileName(string versionKey) =>
        $"Workspace1C.{SanitizeKey(versionKey)}.new.exe";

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

    /// <summary>
    /// Удаляет из каталога обновлений остатки загрузок других версий: раньше все
    /// версии качались в один и тот же «Workspace1C.new.exe», и такие
    /// файлы (включая части многопоточной загрузки) больше не должны занимать диск
    /// или выдавать себя за докачку (issue #302). Текущий файл версии и его метка
    /// ETag не трогаются.
    /// </summary>
    private static void CleanStaleUpdateFiles(string dir, string currentVersionKey)
    {
        try
        {
            var currentTemp = TempFileName(currentVersionKey);
            foreach (var file in Directory.EnumerateFiles(dir, "Workspace1C*"))
            {
                var name = Path.GetFileName(file);
                if (string.Equals(name, currentTemp, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, currentTemp + ".etag", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(
                        name,
                        currentTemp + UpdateDownloadCache.ReadyMarkerExtension,
                        StringComparison.OrdinalIgnoreCase))
                    continue;
                TryDelete(file);
            }
        }
        catch
        {
            // Очистка не критична: главный барьер против гибридов — версионное имя файла.
        }
    }

    /// <summary>
    /// Запрашивает один байт файла (Range 0-0), чтобы узнать ETag ассета и полный
    /// размер до начала загрузки или докачки (issue #302). Идентичность файла обязана
    /// совпадать с тем, что уже лежит во временном каталоге, иначе докачка смешала бы
    /// байты разных ассетов. При любой ошибке возвращает пустой результат: загрузка
    /// пойдёт без докачки, а размер сверится с ожидаемым из GitHub API.
    /// </summary>
    private async Task<(string? ETag, long TotalSize, DateTime? LastModifiedUtc)> ProbeAssetAsync(
        string url, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Range = new RangeHeaderValue(0, 0);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            response.EnsureSuccessStatusCode();

            var total = response.StatusCode == HttpStatusCode.PartialContent
                ? response.Content.Headers.ContentRange?.Length ?? -1
                : response.Content.Headers.ContentLength ?? -1;
            var etag = response.Headers.ETag?.ToString();
            var lastModified = response.Content.Headers.LastModified?.UtcDateTime;

            // Дренируем тело (1 байт), чтобы соединение вернулось в пул.
            try { await response.Content.ReadAsByteArrayAsync(cts.Token); }
            catch { /* не критично */ }

            return (etag, total, lastModified);
        }
        catch
        {
            return (null, -1, null);
        }
    }

    private static string? TryReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    private static void TryWriteText(string path, string content)
    {
        try
        {
            File.WriteAllText(path, content);
        }
        catch
        {
            // Метка идентичности не критична: без неё докачка просто не начнётся.
        }
    }

    /// <summary>
    /// Скачивает один фрагмент exe. Если <paramref name="start"/> > 0 — запрашивает
    /// остаток через HTTP Range и дописывает его в конец существующего файла. Если сервер
    /// не поддерживает Range (вернул 200 вместо 206) — файл перезаписывается с нуля.
    /// Возвращает признак успешного чтения потока до конца и полный размер файла.
    /// </summary>
    private async Task<(bool Completed, long FullTotal)> DownloadChunkAsync(
        string url, string dest, long start, long knownTotal, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (start > 0)
            request.Headers.Range = new RangeHeaderValue(start, null);

        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        // Режим записи: докачка в конец частичного файла (206) либо перезапись с нуля (200).
        var mode = FileMode.Create;
        var offset = 0L;
        if (response.StatusCode == HttpStatusCode.PartialContent)
        {
            mode = FileMode.Open;
            offset = start;
        }
        else if (start > 0)
        {
            // Сервер проигнорировал Range — начинаем заново с нуля, файл перезаписываем.
            mode = FileMode.Create;
            offset = 0;
        }

        // Полный размер файла для процентов прогресса: при докачке берём уже известный,
        // на первой попытке — из заголовка ответа (200: Content-Length, 206: Content-Range).
        var fullTotal = knownTotal > 0
            ? knownTotal
            : response.StatusCode == HttpStatusCode.PartialContent
                ? ParseContentRangeTotal(response.Content.Headers.ContentRange)
                : (response.Content.Headers.ContentLength ?? -1);

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using (var target = new FileStream(dest, mode, FileAccess.Write, FileShare.None))
        {
            target.Position = offset;
            // Крупный буфер (1 МБ) сокращает число системных вызовов чтения/записи,
            // а отчёт о прогрессе публикуется только на смене целого процента — иначе
            // на каждый блок приходилась бы отправка в поток интерфейса и замедляла бы
            // загрузку на Windows (issue #284). Если полный размер неизвестен — сообщаем
            // неопределённый прогресс раз в блок, что редко.
            var buffer = new byte[1024 * 1024];
            long readBytes = offset;
            var lastPercent = -1;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                readBytes += read;

                if (fullTotal > 0)
                {
                    var percent = (int)Math.Min(100, readBytes * 100 / fullTotal);
                    if (percent == lastPercent)
                        continue;
                    lastPercent = percent;
                }

                ReportDownloadProgress(fullTotal, readBytes);
            }
            await target.FlushAsync(cancellationToken);
        }

        return (true, fullTotal);
    }

    /// <summary>Извлекает полный размер файла из заголовка Content-Range или −1.</summary>
    private static long ParseContentRangeTotal(ContentRangeHeaderValue? range)
    {
        try { return range?.Length ?? -1; }
        catch { return -1; }
    }

    /// <summary>Возвращает размер файла или 0, если файл отсутствует.</summary>
    private static long TryGetFileLength(string path)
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
    /// Публикует прогресс скачивания. Если общий размер известен заранее — проценты 0–100,
    /// иначе −1 (означает «неопределённый прогресс»).
    /// </summary>
    private void ReportDownloadProgress(long totalBytes, long readBytes)
    {
        if (_downloadEntryToken.IsCancellationRequested)
            return;

        var progress = totalBytes > 0
            ? Math.Min(100, readBytes * 100.0 / totalBytes)
            : -1;

        if (DownloadProgressChanged is not null)
            DownloadProgressChanged(progress);

        ReportToBackgroundManager(progress);
    }

    /// <summary>
    /// Публикует процент скачивания многопоточной загрузки (сумма по сегментам / общий
    /// размер). Интерфейс события <see cref="DownloadProgressChanged"/> не меняется, чтобы
    /// окна прогресса и автообновление продолжали работать как раньше.
    /// </summary>
    private void ReportDownloadProgressPercent(double percent)
    {
        if (_downloadEntryToken.IsCancellationRequested)
            return;

        try
        {
            DownloadProgressChanged?.Invoke(percent);
        }
        catch
        {
            // Подписчик не должен ронять загрузку.
        }

        ReportToBackgroundManager(percent);
    }

    /// <summary>
    /// Публикует прогресс self-update в реестр фоновых загрузок (issue #22). Запись
    /// регистрируется в <see cref="DownloadAsync"/>; событие <see cref="DownloadProgressChanged"/>
    /// продолжает обслуживать полосу диалога <see cref="UpdateAvailableWindow"/> и строку
    /// состояния главного окна, а менеджер — индикатор фоновых загрузок: два разных
    /// отображения, прогресс не дублируется в одном месте.
    /// </summary>
    private void ReportToBackgroundManager(double percent)
    {
        var id = _downloadEntryId;
        if (id is null)
            return;
        try
        {
            BackgroundDownloadManager.Default.ReportProgress(id, percent >= 0 ? percent / 100.0 : 0);
        }
        catch
        {
            // Реестр не должен ронять загрузку.
        }
    }

    /// <summary>Уведомляет подписчиков о завершении попытки скачивания (успех или неудача).</summary>
    private void RaiseDownloadFinished()
    {
        try
        {
            DownloadFinished?.Invoke();
        }
        catch
        {
            // Подписчик не должен ронять процесс скачивания.
        }
    }

    /// <summary>Возвращает путь к текущему исполняемому файлу приложения или null.</summary>
    internal string? ResolveTargetExe()
    {
        var targetExe = Environment.ProcessPath
                        ?? Process.GetCurrentProcess().MainModule?.FileName;
        return string.IsNullOrWhiteSpace(targetExe) ? null : targetExe;
    }

    /// <summary>Целевой путь временного файла self-update для релиза (issue #22, 1.0.0.28);
    /// null — ключ версии невалиден (файл не участвует в проверке пересечения).</summary>
    internal string? GetUpdateDownloadTargetPath(ReleaseInfo release)
    {
        if (string.IsNullOrWhiteSpace(release?.TagName))
            return null;
        return Path.Combine(Path.GetTempPath(), UpdateTempDir, TempFileName(release.TagName));
    }

    /// <summary>True — загрузка self-update для этого релиза уже идёт (issue #22, 1.0.0.28):
    /// используется ручной проверкой, чтобы повторный запуск блокировался предупреждением.</summary>
    internal bool IsUpdateDownloadInProgress(ReleaseInfo release)
    {
        var dest = GetUpdateDownloadTargetPath(release);
        return dest is not null && BackgroundDownloadManager.Default.IsFileBeingDownloaded(dest);
    }

    /// <summary>
    /// Возвращает путь к уже скачанному полному файлу обновления для релиза или null
    /// (issue #129). Проверяется ТОЛЬКО точный размер ассета из GitHub API — сеть не
    /// нужна, поэтому файл из прошлого сеанса переиспользуется при каждом запуске.
    /// </summary>
    internal string? TryGetCachedUpdateFile(ReleaseInfo release)
    {
        if (release is null || string.IsNullOrWhiteSpace(release.TagName))
            return null;
        var dir = Path.Combine(Path.GetTempPath(), UpdateTempDir);
        return UpdateDownloadCache.ResolveCachedFile(
            dir, TempFileName(release.TagName), release.AssetSize);
    }

    /// <summary>
    /// Скачивает exe по прямой ссылке релиза и поднимает события прогресса/завершения
    /// для строки состояния главного окна. Возвращает путь к файлу или null при неудаче.
    /// Имя временного файла и проверка размера привязаны к версии релиза (issue #302).
    /// <para>
    /// С 0.3.11 скачанный файл дополнительно проходит проверку сигнатуры (issue #358):
    /// «MZ» (PE) — штатный путь; ZIP — из архива извлекается
    /// <c>Workspace1C.exe</c> и устанавливается он; HTML/иное — файл
    /// удаляется и загрузка считается неудачной (вместо установки битого файла).
    /// Проверка выполняется здесь, в единой точке, поэтому защищены и автообновление
    /// (<see cref="DownloadAndInstallAutoAsync"/>), и диалог
    /// <see cref="UpdateAvailableWindow"/> (перед ApplyRestartNow/ApplyAfterClose).
    /// </para>
    /// <para>
    /// Windows-путь валидации платформы (issue #89): <see cref="UpdatePayload.EnsureExecutablePayload"/>
    /// принимает только PE («MZ») и ZIP с exe внутри; скачанный ELF-файл (иный формат)
    /// отклоняется тем же механизмом, что и на Linux-пути
    /// (<see cref="UpdatePayload.ValidatePlatformMagic(ReadOnlySpan{byte}, bool)"/>),
    /// поэтому отдельная проверка магических байт здесь не требуется.
    /// </para>
    /// </summary>
    internal async Task<(string? Path, bool JoinedExisting)> DownloadNewExeCoreAsync(ReleaseInfo release)
    {
        string? result = null;
        bool joined = false;
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), UpdateTempDir);
            Directory.CreateDirectory(dir);

            // Issue #129: полный файл, скачанный в прошлом сеансе, переиспользуется —
            // повторной загрузки при каждом запуске больше нет. Файл обязан быть
            // точного размера и пройти проверку сигнатуры (PE/ZIP).
            var cached = TryGetCachedUpdateFile(release);
            if (cached is not null)
            {
                var cachedPayload = UpdatePayload.EnsureExecutablePayload(cached, dir);
                if (cachedPayload is not null)
                {
                    Log.Info(TraceFlags.UpdatesFlag,
                        $"Обновление {release.TagName}: используется уже скачанный файл {cached} " +
                        $"(размер {release.AssetSize} байт) — повторная загрузка не требуется.");
                    return (cachedPayload, false);
                }

                // Кэш повреждён/не тот формат — удаляем и качаем заново.
                UpdateDownloadCache.DeleteCachedFile(cached);
            }

            var (downloaded, joinedExisting) = await DownloadAsync(
                release.DownloadUrl!, release.TagName, release.AssetSize);
            joined = joinedExisting;
            if (downloaded is null)
                return (null, joined);

            // Защита от «не того» файла (issue #358): PE — как есть, ZIP — распаковать exe,
            // иное (HTML и пр.) — удалить и вернуть null (ошибка скачивания).
            result = UpdatePayload.EnsureExecutablePayload(downloaded, dir);
            return (result, false);
        }
        finally
        {
            // issue #22: фиксируем исход загрузки в реестре фоновых загрузок, чтобы
            // индикатор главного окна не «завис» на активной записи self-update.
            // При присоединении к уже идущей загрузке запись — не наша (её закрывает
            // первый запуск) — реестр не трогаем.
            var entryId = _downloadEntryId;
            if (entryId is not null)
            {
                if (result is not null)
                    BackgroundDownloadManager.Default.Complete(entryId);
                else if (!_downloadEntryToken.IsCancellationRequested)
                    BackgroundDownloadManager.Default.Fail(entryId, "Update.DownloadFailed");
                _downloadEntryId = null;
                _downloadEntryToken = default;
            }

            // Сообщаем подписчикам (главному окну), что попытка скачивания завершена,
            // чтобы скрыть индикатор прогресса в любом случае (успех или неудача).
            RaiseDownloadFinished();
        }
    }

    /// <summary>
    /// Применяет обновление режимом «Перезапустить сейчас». Возвращает true при успехе.
    /// Issue #216 (216.1): <paramref name="trigger"/> определяет, сворачивать ли окно
    /// при перезапуске (ручное применение окно не прячет).
    /// </summary>
    internal bool ApplyRestartNow(string targetExe, string newExe,
        UpdateInstallTrigger trigger = UpdateInstallTrigger.Manual)
    {
        var script = CreateUpdaterScript(targetExe, newExe, Environment.ProcessId, restart: true, trigger);
        var launched = LaunchUpdater(script, NeedsElevation(targetExe));
        if (launched)
            EffectiveVersionService.ResetPrevVersionFlag();
        return launched;
    }

    /// <summary>
    /// Применяет обновление режимом «Обновить после закрытия». Возвращает true при успехе.
    /// Issue #216 (216.1): режим не перезапускает приложение — аргументы перезапуска
    /// в скрипте не используются, но триггер передаётся для единообразия.
    /// </summary>
    internal bool ApplyAfterClose(string targetExe, string newExe,
        UpdateInstallTrigger trigger = UpdateInstallTrigger.Manual)
    {
        var script = CreateUpdaterScript(targetExe, newExe, Environment.ProcessId, restart: false, trigger);
        var launched = LaunchUpdater(script, NeedsElevation(targetExe));
        if (launched)
            EffectiveVersionService.ResetPrevVersionFlag();
        return launched;
    }

    /// <summary>Показывает локализованную ошибку в UI-потоке.</summary>
    internal void ShowErrorOnUi(string message) =>
        ShowOnUi(() => _dialogs.ShowError(message, LocalizationManager.T(CheckResultTitleKey)));

    /// <summary>Закрывает текущее приложение (вызывается после успешного запуска помощника).</summary>
    internal void ShutdownNow()
    {
        var app = Application.Current;
        app?.Dispatcher.Invoke(app.Shutdown);
    }

    /// <summary>
    /// Создаёт временный PowerShell-скрипт, который дожидается завершения основного процесса
    /// (по PID), заменяет текущий исполняемый файл скачанным и удаляет сам скрипт. Если
    /// параметр <paramref name="restart"/> равен true — после замены перезапускает приложение
    /// (режим «Перезапустить сейчас») и ждёт процесс с защитным таймаутом; если false —
    /// перезапуск не выполняется (режим «Обновить после закрытия») и ожидание длится до
    /// естественного завершения приложения. Возвращает путь к созданному скрипту.
    /// </summary>
    private static string CreateUpdaterScript(string targetExe, string newExe, int currentPid, bool restart,
        UpdateInstallTrigger trigger)
    {
        var dir = Path.Combine(Path.GetTempPath(), UpdateTempDir);
        Directory.CreateDirectory(dir);

        var id = Guid.NewGuid().ToString("N");
        var scriptPath = Path.Combine(dir, $"apply-update-{id}.ps1");
        var logPath = Path.Combine(dir, $"apply-update-{id}.log");

        // Ожидание завершения основного процесса: с таймаутом для перезапуска «сейчас»,
        // без ограничения — для режима «после закрытия». Каждый шаг фиксируется в логе.
        var waitBlock = restart
            ? @"
# Ожидание завершения основного процесса (с таймаутом), чтобы exe не был заблокирован.
$maxWait = 120
$elapsed = 0
while ($elapsed -lt $maxWait) {
    if (-not (Get-Process -Id $pidTarget -ErrorAction SilentlyContinue)) { break }
    Start-Sleep -Milliseconds 500
    $elapsed++
}
Start-Sleep -Seconds 1
if (Get-Process -Id $pidTarget -ErrorAction SilentlyContinue) {
    Log ('WARNING: target process still running after ' + $maxWait + 's; continuing anyway')
} else {
    Log ('Target process exited after ~' + ($elapsed / 2) + 's')
}"
            : @"
# Ожидание естественного завершения основного процесса (режим «после закрытия»).
while (Get-Process -Id $pidTarget -ErrorAction SilentlyContinue) {
    Start-Sleep -Seconds 1
}
Start-Sleep -Seconds 1
Log 'Target process exited (after-close mode).'";

        // Перезапуск приложения выполняем только по явному запросу пользователя.
        // Issue #216 (216.1): ключ сворачивания в трей передаётся новому процессу только при
        // АВТОматическом обновлении И запуске со сворачиванием (автозапуск ОС); ручное
        // применение обновления окно не прячет. Решение — чистая политика
        // StartupLaunchContext.RelaunchArgumentFor(trigger).
        var relaunchArgs = StartupLaunchContext.RelaunchArgumentFor(trigger);
        var relaunchBlock = restart
            ? $@"
try {{
    Start-Process -FilePath $target{(relaunchArgs is null ? "" : $" -ArgumentList '{relaunchArgs}'")}
    Log 'Relaunch started.'
}} catch {{
    Log ('Relaunch failed: ' + $_.Exception.Message)
}}"
            : @"
# Перезапуск не требуется — обновление применится при следующем закрытии приложения.
Log 'Restart not requested (after-close mode).'";

        // Весь скрипт собирается как verbatim-строка с плейсхолдерами, которые заменяются
        // после подстановки значений, чтобы не экранировать фигурные скобки PowerShell.
        const string scriptTemplate = @"
$ErrorActionPreference = 'Stop'
$target = '@@TARGET@@'
$new = '@@NEW@@'
$pidTarget = @@PID@@
$restart = @@RESTART@@
$logFile = '@@LOGFILE@@'
$scriptPath = '@@SCRIPTPATH@@'

function Log([string]$msg) {
    try {
        Add-Content -LiteralPath $logFile -Value (('[{0}] ' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss.fff')) + $msg) -Encoding UTF8
    } catch {}
}

Log ('Updater started. restart=' + $restart)
Log ('Target: ' + $target)
Log ('New: ' + $new)
Log ('PidTarget: ' + $pidTarget)

@@WAIT_BLOCK@@

# Заменяем текущий exe новым (с повторами на случай кратковременной блокировки файла).
$moved = $false
$attempts = 0
while (-not $moved -and $attempts -lt 10) {
    $attempts++
    try {
        Move-Item -Path $new -Destination $target -Force
        $moved = $true
        Log ('Move-Item succeeded on attempt ' + $attempts)
    } catch {
        Log ('Move-Item attempt ' + $attempts + ' failed: ' + $_.Exception.Message)
        Start-Sleep -Milliseconds 500
    }
}
if (-not $moved) {
    Log 'FATAL: failed to replace target executable.'
    # Оставленный гибрид/обрезок больше не должен выдавать себя за докачку
    # следующей попытки (issue #302).
    Remove-Item -LiteralPath $new -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $scriptPath -Force -ErrorAction SilentlyContinue
    exit 1
}

@@RELAUNCH_BLOCK@@

# Убираем временный скрипт.
Remove-Item -LiteralPath $scriptPath -Force -ErrorAction SilentlyContinue
Log 'Updater finished.'
";

        var script = scriptTemplate
            .Replace("@@TARGET@@", Pq(targetExe))
            .Replace("@@NEW@@", Pq(newExe))
            .Replace("@@PID@@", currentPid.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("@@RESTART@@", restart ? "1" : "0")
            .Replace("@@LOGFILE@@", Pq(logPath))
            .Replace("@@SCRIPTPATH@@", Pq(scriptPath))
            .Replace("@@WAIT_BLOCK@@", waitBlock)
            .Replace("@@RELAUNCH_BLOCK@@", relaunchBlock);

        // Кодировка с BOM обязательна: Windows PowerShell 5.1 читает .ps1 без BOM как ANSI
        // (активная кодовая страница, напр. cp1251), из-за чего не-ASCII пути портятся и
        // Move-Item «тихо» не находит файл. С BOM скрипт читается как UTF-8 корректно.
        File.WriteAllText(scriptPath, script, new UTF8Encoding(true));
        return scriptPath;
    }

    /// <summary>
    /// Запускает временный PowerShell-помощник скрытно, без ожидания его завершения.
    /// Используется 64-битная версия PowerShell (см. <see cref="ResolvePowerShellPath"/>) с
    /// политикой выполнения Bypass. Если целевой каталог установки не доступен на запись
    /// текущему пользователю (<paramref name="elevate"/> и процесс запущен не от
    /// администратора) — помощник запускается через UAC (<c>runas</c>) с правами
    /// администратора, что позволяет заменить exe в защищённой папке (например
    /// <c>C:\Program Files\...</c>). Возвращает true, если процесс удалось запустить
    /// (или запрос UAC подтверждён), иначе false (ошибку покажет вызывающий код в UI;
    /// отказ пользователя от UAC также даёт false). Все действия помощника пишутся в лог-файл
    /// рядом со скриптом, поэтому сбой на любом шаге (скрипт не стартовал / exe заблокирован /
    /// Move-Item упал / перезапуск не выполнен) доступен для диагностики.
    /// </summary>
    private static bool LaunchUpdater(string scriptPath, bool elevate)
    {
        try
        {
            if (!File.Exists(scriptPath))
                return false;

            // Когда каталог установки требует прав администратора, а текущий процесс не
            // повышен — запускаем помощник через ShellExecute с глаголом runas (UAC).
            // Отказ пользователя от запроса повышения выбрасывает Win32Exception → false.
            if (elevate && !IsCurrentProcessElevated())
            {
                var psiRunAs = new ProcessStartInfo
                {
                    FileName = ResolvePowerShellPath(),
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    Arguments = $"-NoProfile -ExecutionPolicy Bypass -NonInteractive -WindowStyle Hidden -File \"{scriptPath}\""
                };
                Process.Start(psiRunAs);
                // При ShellExecute/RunAs Process.Start может вернуть null даже при успехе
                // (граница повышения прав), поэтому считаем успехом отсутствие исключения.
                return true;
            }

            var psi = new ProcessStartInfo
            {
                FileName = ResolvePowerShellPath(),
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-NonInteractive");
            psi.ArgumentList.Add("-WindowStyle");
            psi.ArgumentList.Add("Hidden");
            psi.ArgumentList.Add("-File");
            // Путь передаётся отдельным аргументом списка — кавычки/пробелы в пути
            // обрабатываются корректно, без ручного экранирования строки Arguments.
            psi.ArgumentList.Add(scriptPath);

            var process = Process.Start(psi);
            return process is not null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Определяет, требуется ли повышение прав для замены исполняемого файла: целевой
    /// каталог установки не доступен текущему пользователю на запись. Иначе (обычная
    /// установка в папку пользователя) возвращает false и UAC не запрашивается.
    /// </summary>
    private static bool NeedsElevation(string targetExe)
    {
        try
        {
            var dir = Path.GetDirectoryName(targetExe);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                return false;
            return !IsDirectoryWritable(dir);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Проверяет, можно ли создать и удалить временный файл в указанном каталоге.</summary>
    private static bool IsDirectoryWritable(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".cm_write_probe_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Проверяет, запущен ли текущий процесс с правами администратора.</summary>
    private static bool IsCurrentProcessElevated()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Возвращает путь к PowerShell. Предпочитается 64-битная версия: из 32-битного процесса
    /// обращение к %SystemRoot%\System32 перенаправляется на SysWOW64 (32-битный PowerShell),
    /// поэтому сначала пробуется каталог Sysnative (доступен только из 32-битных процессов и
    /// указывает на настоящую 64-битную System32). Из 64-битного процесса Sysnative недоступен —
    /// тогда берётся System32 напрямую. Последний запасной вариант — powershell из PATH.
    /// </summary>
    private static string ResolvePowerShellPath()
    {
        var sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (string.IsNullOrEmpty(sysRoot))
            return "powershell.exe";

        var candidates = new[]
        {
            Path.Combine(sysRoot, "Sysnative", "WindowsPowerShell", "v1.0", "powershell.exe"),
            Path.Combine(sysRoot, "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        return "powershell.exe";
    }

    /// <summary>Экранирует строку для одинарных кавычек PowerShell.</summary>
    private static string Pq(string value) => value.Replace("'", "''");

    /// <summary>Выполняет действие в UI-потоке, если вызывающий поток — не UI.</summary>
    private static void ShowOnUi(Action action)
    {
        var app = Application.Current;
        if (app is null || app.Dispatcher.CheckAccess())
        {
            action();
            return;
        }

        app.Dispatcher.Invoke(action);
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
#endif
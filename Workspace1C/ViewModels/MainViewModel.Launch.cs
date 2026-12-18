#if WINDOWS
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>Main ViewModel (partial class split by feature blocks, see MainViewModel.*.cs).</summary>
public partial class MainViewModel : ViewModelBase
{
    private void ScheduleSave()
    {
        _saveDebounceCts?.Cancel();
        _saveDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _saveDebounceCts = cts;
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(SaveDebounceMs, token).ConfigureAwait(false);
                if (token.IsCancellationRequested)
                    return;

                // Снимок коллекции на UI-потоке, запись файла — в фоне.
                List<Infobase> snapshot = Application.Current?.Dispatcher is { } dispatcher
                    ? await dispatcher.InvokeAsync(() => Infobases.ToList())
                    : Infobases.ToList();

                if (token.IsCancellationRequested)
                    return;

                await _repository.SaveAsync(snapshot, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Новый клик отменил предыдущее сохранение — нормально.
            }
            catch (Exception ex)
            {
                _logger.Error("Ошибка отложенного сохранения баз", ex);
                try
                {
                    Application.Current?.Dispatcher.Invoke(() =>
                        _dialogs.ShowError(
                            string.Format(LocalizationManager.T("Main.ErrSaveBases"), ex.Message),
                            LocalizationManager.T("Main.ErrSaveBasesTitle")));
                }
                catch
                {
                    // ignore secondary UI failures
                }
            }
        }, token);
    }

    private void LaunchEnterpriseWithParams(object? parameter)
    {
        if (SelectedInfobase is null) return;
        var dlg = new Workspace1C.LaunchParametersWindow(
            SelectedInfobase.LaunchParameters ?? "",
            CustomLaunchParameters,
            SetCustomLaunchParameters)
        {
            Owner = Application.Current?.MainWindow
        };
        if (dlg.ShowDialog() != true) return;
        var ib = SelectedInfobase;
        var saved = ib.LaunchParameters ?? "";
        // Разовые параметры действуют только на этот запуск: pre-команда может
        // выполняться до 30 секунд, поэтому подменённое значение держим в ядре
        // и возвращаем в finally после фактического запуска 1С.
        _ = LaunchWithParamsCoreAsync(ib, saved, dlg.Result ?? "", OneCLaunchMode.Enterprise);
    }

    private void LaunchConfiguratorWithParams(object? parameter)
    {
        if (SelectedInfobase is null) return;
        var dlg = new Workspace1C.LaunchParametersWindow(
            SelectedInfobase.LaunchParameters ?? "",
            CustomLaunchParameters,
            SetCustomLaunchParameters)
        {
            Owner = Application.Current?.MainWindow
        };
        if (dlg.ShowDialog() != true) return;
        var ib = SelectedInfobase;
        var saved = ib.LaunchParameters ?? "";
        _ = LaunchWithParamsCoreAsync(ib, saved, dlg.Result ?? "", OneCLaunchMode.Configurator);
    }

    /// <summary>
    /// Ядро запуска с разовыми параметрами: подмена параметров → pre-команда →
    /// запуск → post-команда; исходные параметры возвращаются всегда.
    /// </summary>
    private async Task LaunchWithParamsCoreAsync(Infobase ib, string savedParameters, string newParameters, OneCLaunchMode mode)
    {
        try
        {
            ib.LaunchParameters = newParameters;
            var ok = await RunScriptedLaunchAsync(ib, () => _launcher.Launch(ib, mode));
            if (ok)
            {
                ib.LastLaunchDate = DateTime.Now;
                // Дата запуска влияет на «Недавние» — кэш сбрасываем (issue #21).
                _listFilter.Invalidate();
                Save();
            }
            else
            {
                ShowLaunchFailed(ib);
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Ошибка запуска базы «{ib.Name}» с параметрами", ex);
            ShowLaunchFailed(ib);
        }
        finally
        {
            ib.LaunchParameters = savedParameters;
        }
    }

    /// <summary>
    /// Запуск с запросом авторизации (issue #48): платформа обязательно спрашивает имя
    /// и пароль. Сохранённые учётные данные (общие и отдельные для режима) не
    /// подставляются, а ключ <c>/WA-</c> отключает автовход по учётной записи ОС —
    /// см. <see cref="OneCLauncher.RequestAuthPrompt"/>. Учётные данные базы не
    /// меняются (раньше они временно очищались, и Предприятию всё равно уходили
    /// отдельные учётные данные режима).
    /// </summary>
    private void LaunchWithAuth(LaunchKind kind)
    {
        if (SelectedInfobase is null) return;
        var ib = SelectedInfobase;
        var mode = kind == LaunchKind.Configurator ? OneCLaunchMode.Configurator : OneCLaunchMode.Enterprise;
        _ = LaunchWithAuthCoreAsync(ib, mode);
    }

    /// <summary>
    /// Ядро запуска с запросом авторизации: pre-команда → запуск с флагом запроса
    /// авторизации → post-команда. Флаг ставится непосредственно перед запуском
    /// (после pre-команды) и снимается в любом случае.
    /// </summary>
    private async Task LaunchWithAuthCoreAsync(Infobase ib, OneCLaunchMode mode)
    {
        try
        {
            var ok = await RunScriptedLaunchAsync(ib, () =>
            {
                OneCLauncher.RequestAuthPrompt(ib);
                return _launcher.Launch(ib, mode);
            });
            if (ok)
            {
                ib.LastLaunchDate = DateTime.Now;
                // Дата запуска влияет на «Недавние» — кэш сбрасываем (issue #21).
                _listFilter.Invalidate();
                Save();
            }
            else
            {
                ShowLaunchFailed(ib);
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Ошибка запуска базы «{ib.Name}» с запросом авторизации", ex);
            ShowLaunchFailed(ib);
        }
        finally
        {
            OneCLauncher.CancelAuthPrompt(ib);
        }
    }

    /// <summary>
    /// Обёртка запуска с пользовательскими скриптами (функция №8, 0.3.9.98):
    /// pre-команда (ожидание с таймаутом) → действие запуска → post-команда
    /// (fire-and-forget при успехе). Возвращает результат действия запуска.
    /// </summary>
    private async Task<bool> RunScriptedLaunchAsync(Infobase ib, Func<bool> launchAction)
    {
        await RunPreLaunchScriptAsync(ib);
        var ok = launchAction();
        if (ok)
            RunPostLaunchScript(ib);
        return ok;
    }

    private void LaunchNativeStarter()
    {
        if (!InfobaseMaintenanceService.OpenNativeStarter())
            _dialogs.ShowError(LocalizationManager.T("Main.ErrStartStarter"));
    }

    /// <summary>
    /// Единая точка запуска 1С. parameter — LaunchKind, строка имени enum или null (Enterprise).
    /// Для Enterprise учитываются переопределения «Текущая сессия» (клиент и разрядность).
    /// Перед запуском выполняется пользовательская pre-команда (функция №8, 0.3.9.98),
    /// после успешного старта — post-команда без ожидания.
    /// </summary>
    private void Launch(object? parameter, bool runAsAdmin = false, Infobase? target = null)
    {
        var ib = target ?? SelectedInfobase;
        if (ib is null)
            return;

        // Асинхронное ядро: pre-команда может ждать завершения до 30 секунд,
        // поэтому блокировать UI-поток нельзя — запуск продолжается после неё.
        _ = LaunchCoreAsync(ib, parameter, runAsAdmin);
    }

    /// <summary>
    /// Асинхронное ядро единой точки запуска: pre-команда → запуск 1С → post-команда.
    /// </summary>
    private async Task LaunchCoreAsync(Infobase ib, object? parameter, bool runAsAdmin, bool platformOverridden = false)
    {
        try
        {
            var kind = ResolveLaunchKind(parameter);
            if (!platformOverridden)
                await RunPreLaunchScriptAsync(ib);

            // Issue #156: фиксируем значения «Текущей сессии» ДО запуска — успешный
            // запуск «Предприятия» расходует разовый override (S1), а история запуска
            // должна показать фактически применённые клиент и разрядность.
            var sessionClient = _sessionClientMode;
            var sessionArch = _sessionArchitecture;

            bool ok;
            switch (kind)
            {
                case LaunchKind.Configurator:
                    // Issue #120: если окно Конфигуратора этой базы уже открыто —
                    // активируем его вместо запуска нового экземпляра. Если окно
                    // не найдено (флаг монитора устарел) или активация не удалась —
                    // выполняется обычный запуск.
                    if (await Task.Run(() => TryActivateConfiguratorWindow(ib)))
                    {
                        _logger.Info($"Активировано окно Конфигуратора базы «{ib.Name}» вместо запуска нового (issue #120)");
                        return;
                    }
                    ok = _launcher.Launch(ib, OneCLaunchMode.Configurator, runAsAdmin);
                    break;
                case LaunchKind.Thin32:
                    ok = _launcher.Launch(ib, OneCLaunchMode.Enterprise, OneCClientType.Thin, OneCArchitecture.x86, runAsAdmin);
                    break;
                case LaunchKind.Thick32:
                    ok = _launcher.Launch(ib, OneCLaunchMode.Enterprise, OneCClientType.Thick, OneCArchitecture.x86, runAsAdmin);
                    break;
                case LaunchKind.Thin64:
                    ok = _launcher.Launch(ib, OneCLaunchMode.Enterprise, OneCClientType.Thin, OneCArchitecture.x64, runAsAdmin);
                    break;
                case LaunchKind.Thick64:
                    ok = _launcher.Launch(ib, OneCLaunchMode.Enterprise, OneCClientType.Thick, OneCArchitecture.x64, runAsAdmin);
                    break;
                default:
                    ok = LaunchEnterpriseWithSessionOverrides(ib, runAsAdmin);
                    break;
            }

            if (ok)
            {
                RunPostLaunchScript(ib);
                var sessionDetails = string.Format(
                    LocalizationManager.T("Main.LaunchHistorySessionDetails"),
                    sessionClient, sessionArch);
                ib.AddLaunchHistory(kind.ToString(), BuildLaunchDetails(sessionDetails, ib));
                InfobasesView.Refresh();
                Save();
                // issue #80: INFO направления «запуск баз» — через категорийный гейт CM_BASE_RUN + CM_ON.
                Log.Info(LogCategory.BaseRun, $"Запущена база «{ib.Name}» ({kind}, клиент={_sessionClientMode}, арх={_sessionArchitecture})");
                NotifyAfterLaunch();
            }
            else
            {
                _logger.Warn($"Не удалось запустить базу «{ib.Name}» ({kind})");

                // Issue #218: заданной в карточке платформы нет — предлагаем установленную
                // (запуск только по явному согласию, настройка базы не меняется).
                if (!platformOverridden && OfferInstalledPlatform(ib, out var chosen))
                {
                    if (chosen is null)
                        return; // пользователь отказался — диалог уже был
                    OneCLauncher.SetPlatformVersionOverride(ib, chosen);
                    try
                    {
                        await LaunchCoreAsync(ib, parameter, runAsAdmin, platformOverridden: true);
                    }
                    finally
                    {
                        OneCLauncher.ClearPlatformVersionOverride(ib);
                    }
                    return;
                }

                ShowLaunchFailed(ib);
            }
        }
        catch (Exception ex)
        {
            // Скрипты не должны ронять запуск базы: любые ошибки логируем и продолжаем.
            _logger.Error($"Ошибка при запуске базы «{ib.Name}» ({ResolveLaunchKind(parameter)})", ex);
            ShowLaunchFailed(ib);
        }
    }

    /// <summary>
    /// Выполняет пользовательскую команду «перед запуском» (функция №8, 0.3.9.98):
    /// ожидание завершения с таймаутом 30 секунд. При ошибке/таймауте предупреждает
    /// пользователя, НО не блокирует запуск базы — он продолжается.
    /// </summary>
    private async Task RunPreLaunchScriptAsync(Infobase ib)
    {
        if (string.IsNullOrWhiteSpace(ib.PreLaunchCommand))
            return;

        var ok = await ExternalCommandRunner.RunAsync(
            ib.PreLaunchCommand, ExternalCommandRunner.DefaultPreCommandTimeoutMs).ConfigureAwait(true);

        if (ok)
        {
            _logger.Info($"Pre-команда базы «{ib.Name}» выполнена: {ib.PreLaunchCommand}");
        }
        else
        {
            _logger.Warn($"Pre-команда базы «{ib.Name}» завершилась с ошибкой или таймаутом: {ib.PreLaunchCommand}");
            _dialogs.ShowWarning(
                string.Format(LocalizationManager.T("Launch.PreCommandFailed"), ib.PreLaunchCommand),
                LocalizationManager.T("Launch.CommandsTitle"));
        }
    }

    /// <summary>
    /// Запускает пользовательскую команду «после запуска» (функция №8, 0.3.9.98)
    /// без ожидания завершения (fire-and-forget).
    /// </summary>
    private void RunPostLaunchScript(Infobase ib)
    {
        if (string.IsNullOrWhiteSpace(ib.PostLaunchCommand))
            return;

        ExternalCommandRunner.RunDetached(ib.PostLaunchCommand);
        _logger.Info($"Запущена post-команда базы «{ib.Name}»: {ib.PostLaunchCommand}");
    }

    /// <summary>
    /// Детали истории запуска с маркером пользовательских команд (0.3.9.98):
    /// например «pre: ras connect …; post: start …». Пустые части пропускаются.
    /// </summary>
    private static string BuildLaunchDetails(string baseDetails, Infobase ib)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(baseDetails))
            parts.Add(baseDetails);
        if (!string.IsNullOrWhiteSpace(ib.PreLaunchCommand))
            parts.Add("pre: " + ib.PreLaunchCommand);
        if (!string.IsNullOrWhiteSpace(ib.PostLaunchCommand))
            parts.Add("post: " + ib.PostLaunchCommand);
        return string.Join("; ", parts);
    }

    /// <summary>
    /// Issue #218: если запуск не удался из-за отсутствия запрошенной версии платформы, показывает
    /// список установленных версий и предлагает запустить базу новейшей из них.
    /// Возвращает false, если сценарий не применим (обычная ошибка); true — диалог показан,
    /// <paramref name="chosen"/> = версия для разового запуска или null, если пользователь отказался.
    /// </summary>
    private bool OfferInstalledPlatform(Infobase ib, out string? chosen)
    {
        chosen = null;
        var info = PlatformFallbackAdvisor.Describe(
            ib, OneCLauncher.ResolveArchitecture(ib.Architecture, ib.PlatformVersion));
        if (info is null)
            return false;

        var accepted = _dialogs.ConfirmWithButtons(
            PlatformFallbackAdvisor.BuildMessage(ib.Name, info, withOffer: true),
            LocalizationManager.T("Launcher.LaunchErrorTitle"),
            LocalizationManager.T("Launcher.PlatformUseInstalledButton") + " " + info.Suggested,
            LocalizationManager.T("Launcher.PlatformCancelButton"));
        if (!accepted)
        {
            _logger.Info($"Запуск «{ib.Name}»: отказ от запуска с установленной платформой {info.Suggested} (запрошена {info.Requested}, issue #218).");
            return true;
        }

        _logger.Info($"Запуск «{ib.Name}»: запрошена {info.Requested} (не установлена), по выбору пользователя запуск с {info.Suggested} (issue #218).");
        chosen = info.Suggested;
        return true;
    }

    /// <summary>Сообщение пользователю о неудачном запуске (детальная причина — в логе сервиса).</summary>
    private void ShowLaunchFailed(Infobase? ib = null)
    {
        // Issue #218: если причина — отсутствие запрошенной платформы, показываем её, а не
        // общее «Операция завершилась с ошибкой».
        var info = ib is null ? null : PlatformFallbackAdvisor.Describe(
            ib, OneCLauncher.ResolveArchitecture(ib.Architecture, ib.PlatformVersion));
        _dialogs.ShowError(
            info is not null
                ? PlatformFallbackAdvisor.BuildMessage(ib!.Name, info, withOffer: false)
                : LocalizationManager.T("Main.OperationFailedDefault"),
            LocalizationManager.T("Launcher.LaunchErrorTitle"));
    }

    /// <summary>
    /// Запуск 1С:Предприятие с учётом переключателей «Текущая сессия».
    /// <para>
    /// Issue #156: переопределение разовое — после успешного запуска «Предприятия»
    /// значения возвращаются в «Авто» (S1), если скрепка отжата (S2). Сброс не
    /// выполняется для «Конфигуратора» и явных Thin32/Thick32/Thin64/Thick64:
    /// эти ветки в <see cref="LaunchCoreAsync"/> вообще не вызывают этот метод (S6).
    /// </para>
    /// <para>
    /// Пути запуска: меню/контекстное меню/трей идут через этот метод — сброс
    /// работает для них. Alt+N (<see cref="LaunchFavoriteByHotkeyCoreAsync"/>) и
    /// групповой запуск (<see cref="ExecuteBatchLaunchCore"/>) вызывают лаунчер
    /// напрямую, override не применяют — поэтому и сбрасывать там нечего.
    /// </para>
    /// </summary>
    private bool LaunchEnterpriseWithSessionOverrides(Infobase ib, bool runAsAdmin = false)
    {
        // Полностью «Авто» — стандартная логика по настройкам базы; переопределений
        // нет, сбрасывать нечего (S5).
        if (_sessionClientMode == SessionClientMode.Auto &&
            _sessionArchitecture == SessionArchitectureMode.Auto)
        {
            return _launcher.Launch(ib, OneCLaunchMode.Enterprise, runAsAdmin);
        }

        OneCClientType? client = _sessionClientMode switch
        {
            SessionClientMode.Thin => OneCClientType.Thin,
            SessionClientMode.Thick => OneCClientType.Thick,
            // «Обычный режим» и «Толстый (обычные формы)» объединены в один пункт
            // (issue #144): толстый клиент в обычных формах.
            SessionClientMode.Ordinary => OneCClientType.Thick,
            _ => ResolveClientFromInfobase(ib)
        };

        // Разрядность полностью определяет лаунчер по приоритету (issue #146):
        // 1) «Текущая сессия» (передана через OneCLauncher.SessionArchitecture),
        // 2) суффикс версии, 3) глобальная настройка, 4) настройка базы / priority.
        var arch = OneCLauncher.ResolveArchitecture(ib.Architecture, ib.PlatformVersion);

        // Режим форм: «Толстый (управляемые формы)» и «Обычный режим» задают его явно;
        // в остальных случаях берём из настройки базы при автоматическом клиенте.
        // «Обычный режим» соответствует бывшему «Толстый (обычные формы)» (issue #144).
        OneCRunMode? runMode = _sessionClientMode switch
        {
            SessionClientMode.Thick => OneCRunMode.Managed,
            SessionClientMode.Ordinary => OneCRunMode.Ordinary,
            SessionClientMode.Auto => OneCLauncher.GetRunModeFromLaunchMode(ib.LaunchMode),
            _ => null
        };

        var ok = _launcher.Launch(ib, OneCLaunchMode.Enterprise, client, runMode, arch, runAsAdmin);

        // Issue #156 (S1/S6): разовый override расходуется только успешным запуском
        // «Предприятия» и только при отжатой скрепке (S2). Две быстрые команды запуска
        // безопасны: override фиксируется в момент вызова Launch, сброс идёт после старта.
        if (SessionLaunchPolicy.ShouldResetAfterLaunch(
                _sessionPinned, _sessionClientMode, _sessionArchitecture,
                OneCLaunchMode.Enterprise, ok))
        {
            ResetSessionOverridesAfterLaunch();
        }

        return ok;
    }

    /// <summary>
    /// Возвращает переключатели «Текущей сессии» в «Авто» после успешного запуска
    /// «Предприятия» (issue #156, S1). Вызывать только после проверки
    /// <see cref="SessionLaunchPolicy.ShouldResetAfterLaunch"/>; повторная проверка
    /// внутри защищает от вызова из будущих путей запуска.
    /// <para>
    /// Индивидуальные настройки баз (<see cref="Infobase.LaunchMode"/>) не меняются
    /// никогда (S5) — сбрасывается только runtime-переопределение сессии.
    /// </para>
    /// </summary>
    private void ResetSessionOverridesAfterLaunch()
    {
        if (!SessionLaunchPolicy.ShouldResetAfterLaunch(
                _sessionPinned, _sessionClientMode, _sessionArchitecture,
                OneCLaunchMode.Enterprise, launchSucceeded: true))
        {
            return;
        }

        SessionClientMode = SessionClientMode.Auto;
        SessionArchitecture = SessionArchitectureMode.Auto;
        // Страховка (issue #156, R3): сеттер разрядности не срабатывает при равенстве
        // значений, а в статике лаунчера могло остаться прежнее переопределение.
        OneCLauncher.SessionArchitecture = SessionArchitectureMode.Auto;
    }

    /// <summary>Тип клиента из настройки базы (LaunchMode).</summary>
    private static OneCClientType? ResolveClientFromInfobase(Infobase ib)
    {
        if (string.Equals(ib.LaunchMode, "Автоматический", StringComparison.OrdinalIgnoreCase))
            return null;
        if (string.Equals(ib.LaunchMode, "Толстый клиент (обычные формы)", StringComparison.OrdinalIgnoreCase))
            return OneCClientType.Thick;
        if (string.Equals(ib.LaunchMode, "Толстый клиент", StringComparison.OrdinalIgnoreCase))
            return OneCClientType.Thick;
        if (string.Equals(ib.LaunchMode, "Тонкий клиент", StringComparison.OrdinalIgnoreCase))
            return OneCClientType.Thin;
        // Веб и прочее — без принудительного /RunMode
        return null;
    }

    private static LaunchKind ResolveLaunchKind(object? parameter) => parameter switch
    {
        LaunchKind k => k,
        string s when Enum.TryParse<LaunchKind>(s, true, out var parsed) => parsed,
        _ => LaunchKind.Enterprise
    };

    private bool FilterInfobase(object item)
    {
        if (item is not Infobase infobase)
            return false;

        if (_listViewMode == ListViewMode.Favorites && !infobase.IsFavorite)
            return false;
        if (_listViewMode == ListViewMode.Recent && !infobase.LastLaunchDate.HasValue)
            return false;
        if (_listViewMode == ListViewMode.Running && !infobase.IsRunning)
            return false;

        if (_activeTagFilterSet.Count > 0
            && !_activeTagFilterSet.All(t =>
                infobase.Tags.Any(bt => string.Equals(bt, t, StringComparison.OrdinalIgnoreCase))))
            return false;

        var filter = SearchText?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(filter))
            return true;

        return InfobaseSearch.Matches(infobase, filter, NoteSearchText);
    }

    /// <summary>Сохранение списка баз после точечного изменения (версия платформы и т.п.).</summary>
    public void PersistInfobasesAfterInlineEdit()
    {
        // Точечные правки (очистка истории запусков и т.п.) меняют LastLaunchDate —
        // кэш «Избранное»/«Недавние» сбрасываем (issue #21).
        _listFilter.Invalidate();
        try
        {
            Save();
            InfobasesView?.Refresh();
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка сохранения после правки базы", ex);
            _dialogs.ShowError(
                string.Format(LocalizationManager.T("Main.ErrSaveChange"), ex.Message),
                LocalizationManager.T("Main.ErrSaveBasesTitle"));
        }
    }

    private void Save()
    {
        try
        {
            _repository.Save(Infobases.ToList());
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка сохранения баз", ex);
            throw;
        }
    }

    private async Task SaveAsync()
    {
        try
        {
            await _repository.SaveAsync(Infobases.ToList()).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка асинхронного сохранения баз", ex);
            _dialogs.ShowError(
                string.Format(LocalizationManager.T("Main.ErrSaveBases"), ex.Message),
                LocalizationManager.T("Main.ErrSaveBasesTitle"));
        }
    }

    private void SaveGroups()
    {
        try
        {
            _repository.SaveGroups(Groups.ToList());
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка сохранения групп", ex);
            throw;
        }
    }

    private async Task SaveGroupsAsync()
    {
        try
        {
            await _repository.SaveGroupsAsync(Groups.ToList()).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.Error("Ошибка асинхронного сохранения групп", ex);
        }
    }

    /// <summary>
    /// Применяет выбранный язык интерфейса и сохраняет его в настройках.
    /// Язык применяется сразу (окна с привязками Loc обновляются) и
    /// восстанавливается при следующем запуске.
    /// </summary>
    /// <param name="code">Код языка, например "ru", "en" или загруженного внешнего.</param>
    public void ApplyLanguage(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return;

        try
        {
            var settings = _repository.LoadSettings();
            settings.Language = code;
            _repository.SaveSettings(settings);
        }
        catch (Exception ex)
        {
            _logger.Error("Не удалось сохранить язык интерфейса", ex);
        }

        try
        {
            Workspace1C.Localization.LocalizationManager.Instance.SetLanguage(code);
        }
        catch (Exception ex)
        {
            _logger.Error("Не удалось применить язык интерфейса", ex);
        }
    }

    /// <summary>Интеграция с проводником Windows (функция №12): включена ли ассоциация .1CD и контекстное меню.</summary>
    public bool ExplorerIntegrationEnabled
    {
        get => _explorerIntegrationEnabled;
        set => SetProperty(ref _explorerIntegrationEnabled, value);
    }

    /// <summary>
    /// Применяет настройку интеграции с проводником Windows (функция №12): при включении
    /// регистрирует ассоциацию <c>.1CD</c> и команды контекстного меню, при выключении —
    /// удаляет их из реестра. Затем сохраняет настройку. Ошибки реестра не роняют приложение.
    /// </summary>
    public void ApplyExplorerIntegration(bool enabled)
    {
        try
        {
            var service = AppServices.GetRequiredService<IExplorerIntegrationService>();
            if (service.IsAvailable)
            {
                if (enabled) service.Register();
                else service.Unregister();
            }
        }
        catch (Exception ex)
        {
            try { _logger.Warn("[explorer] Не удалось изменить интеграцию с проводником: " + ex.Message); }
            catch { /* ignore */ }
        }

        ExplorerIntegrationEnabled = enabled;
        ScheduleSaveSettings();
    }

    public void SaveSettings()
    {
        // «Мутация» загруженного экземпляра вместо конструктора с нуля (issue #305):
        // файл настроек может содержать поля, которые VM не ведёт (LastCreateDbServer,
        // LastCreateDbPort, LastCreateDbType и др.), — перезапись новым AppSettings теряла
        // их (гонка с ScheduleSaveSettings после успешного создания базы).
        var s = _repository.LoadSettings();
        // Актуальный язык интерфейса сохраняется всегда, чтобы выбор
        // пользователя не затирался при закрытии окна (OnClosing).
        s.Language = Workspace1C.Localization.LocalizationManager.Instance.CurrentLanguage;
        s.ShowFavoritesOnly = _showFavoritesOnly;
        // Отбор «Только запущенные» (issue #339).
        s.ShowRunningOnly = _showRunningOnly;
        // Единый режим списка (issue #52): выбранная вкладка сохраняется автоматически.
        // Старые флаги выше продолжают писаться для обратной совместимости.
        s.ListMode = ListViewModes.ToSettingString(_listViewMode);
        // Режим отображения группы «Мои программы» (issue #91).
        s.CustomProgramsViewMode = _customProgramsViewMode;
        // Флаг автопереноса «1С:Стартер» в группу (issue #91): ставится один раз.
        s.CustomProgramsStarterMigrated = _customProgramsStarterMigrated;
        s.GroupByGroup = _groupByGroup;
        s.ShowEmptyGroups = _showEmptyGroups;
        s.Theme = _savedTheme;
        // Идентификатор полноценной темы: актуальный выбор сохраняется и восстанавливается
        // после перезапуска (см. NormalizeThemeSelection и ApplyFullTheme).
        s.FullTheme = _fullTheme;
        // Переопределения набора иконок и стиля кнопок окна (блок «Темы», 0.3.12.62):
        // источник истины — ThemeManager (заполняется из настроек при старте).
        s.IconSetOverride = Themes.ThemeManager.IconSetOverride is { } iconSetOverride
            ? Themes.ThemeFeatureMap.IconSetId(iconSetOverride)
            : string.Empty;
        s.WindowButtonStyleOverride = Themes.ThemeManager.WindowButtonStyleOverride is { } buttonStyleOverride
            ? Themes.ThemeFeatureMap.ButtonStyleId(buttonStyleOverride)
            : string.Empty;
        s.ActiveColorScheme = _activeColorScheme;
        // Устаревшие раздельные слоты больше не ведутся.
        s.LightColorScheme = null;
        s.DarkColorScheme = null;
        s.CollapsedGroups = _collapsedGroups.ToList();
        s.InstalledPlatformVersions = _installedPlatformVersions;
        s.AdditionalPlatformSearchPaths = _additionalPlatformSearchPaths;
        // Дополнительные корни кеша 1С (issue #109).
        s.AdditionalCacheRoots = _additionalCacheRoots.ToList();
        s.NameColumnWidth = _nameColumnWidth;
        s.VersionColumnWidth = _versionColumnWidth;
        s.LaunchModeColumnWidth = _launchModeColumnWidth;
        s.ServerColumnWidth = _serverColumnWidth;
        s.LastLaunchColumnWidth = _lastLaunchColumnWidth;
        s.ShowFavoritesButton = _showFavoritesButton;
        s.ShowPinnedButton = _showPinnedButton;
        s.ShowTags = _showTags;
        s.ShowTagFilterPanel = _showTagFilterPanel;
        s.TitleSuffixEnabled = _titleSuffixEnabled;
        s.TitleSuffixTemplate = _titleSuffixTemplate;
        s.AllowMultipleInstances = _allowMultipleInstances;
        // issue #116: режим обновления; устаревшие флаги синхронизируются внутри.
        s.SetUpdateMode(_updateMode);
        // issue #116 п.2 (v1.0.1.49): периодичность фоновой проверки обновлений.
        s.UpdateCheckIntervalMinutes = AppSettings.NormalizeUpdateInterval(_updateCheckIntervalMinutes);
        s.ComConnectorNameTemplate = _comConnectorNameTemplate;
        s.ComDetectTimeoutMs = _comDetectTimeoutMs;
        s.AvailabilityTcpPrecheckEnabled = _tcpPrecheckEnabled;
        // issue #143 (1.0.1.125): диагностика резервного копирования СУБД из UI.
        s.DbmsBackupDiagnosticsEnabled = _dbmsBackupDiagnosticsEnabled;
        // issue #197: подробное логирование создания ИБ из UI.
        s.CreateInfobaseVerboseLogging = _createInfobaseVerboseLogging;
        s.MaxLaunchHistoryPerBase = _maxLaunchHistoryPerBase;
        s.ShowVersionColumn = _showVersionColumn;
        s.ShowConfigurationColumn = _showConfigurationColumn;
        s.ShowConfigurationVersionColumn = _showConfigurationVersionColumn;
        s.ConfigurationColumnWidth = _configurationColumnWidth;
        s.ConfigurationVersionColumnWidth = _configurationVersionColumnWidth;
        s.ActionsColumnWidth = _actionsColumnWidth;
        s.ShowRightPanelDetails = _showRightPanelDetails;
        s.ShowSessionLaunchPanel = _showSessionLaunchPanel;
        // Issue #156 (S4): значения «Текущей сессии» в настройки не пишутся —
        // устаревшие поля SessionClientMode/SessionArchitecture остаются как были
        // (обратная совместимость чтения старых файлов), поведение от них не зависит.
        s.DefaultArchitecture = _defaultArchitecture;
        s.StatusShowConnectionPath = _statusShowConnectionPath;
        s.StatusShowArchitecture = _statusShowArchitecture;
        s.StatusShowLaunchMode = _statusShowLaunchMode;
        s.StatusShowPort = _statusShowPort;
        s.StatusShowPlatformVersion = _statusShowPlatformVersion;
        s.StatusShowClientType = _statusShowClientType;
        s.StatusShowConnectionType = _statusShowConnectionType;
        s.StatusShowUser = _statusShowUser;
        s.StatusShowId = _statusShowId;
        s.ShowLaunchModeColumn = _showLaunchModeColumn;
        s.ShowServerColumn = _showServerColumn;
        s.ShowLastLaunchColumn = _showLastLaunchColumn;
        s.ShowSizeColumn = _showSizeColumn;
        s.ShowActionsColumn = _showActionsColumn;
        s.ActionsHoverOnly = _actionsHoverOnly;
        // Issue #130: линии сетки списка баз.
        s.ShowHorizontalGridLines = _showHorizontalGridLines;
        s.ShowVerticalGridLines = _showVerticalGridLines;
        s.SizeColumnWidth = _sizeColumnWidth;
        s.ShowModifiedColumn = _showModifiedColumn;
        s.ModifiedColumnWidth = _modifiedColumnWidth;
        s.ShowLastBackupColumn = _showLastBackupColumn;
        s.LastBackupColumnWidth = _lastBackupColumnWidth;
        s.ColumnOrder = _columnOrder.ToList();
        s.WindowWidth = _windowWidth;
        s.WindowHeight = _windowHeight;
        s.WindowLeft = _windowLeft;
        s.WindowTop = _windowTop;
        s.WindowState = _windowState;
        s.RememberWindowLayout = _rememberWindowLayout;
        s.IbasesSyncMode = _ibasesSyncMode;
        s.IbasesSyncFilePath = _ibasesSyncFilePath;
        s.IbasesSyncTrigger = _ibasesSyncTrigger;
        s.IbasesSyncIntervalMinutes = _ibasesSyncIntervalMinutes;
        s.IbasesSyncScheduleTime = _ibasesSyncScheduleTime;
        s.IbasesBackupEnabled = _ibasesBackupEnabled;
        s.IbasesBackupKeepCount = _ibasesBackupKeepCount;
        s.IbasesLastSyncExportUtc = _ibasesLastSyncExportUtc;
        s.AddTimestampToExportFileName = _addTimestampToExportFileName;
        s.ExportTimestampFormat = _exportTimestampFormat;
        s.CloseToTray = _closeToTray;
        // Тема приложения следует за режимом ОС (issue #108).
        s.ThemeFollowsOs = _themeFollowsOs;
        // Системный заголовок окна на Windows (issue #183): сохраняем и значение,
        // и признак явного выбора, чтобы платформенный дефолт (системная рамка)
        // не перекрывал решение пользователя при следующем запуске.
        s.UseSystemTitleBar = _useSystemTitleBar;
        s.SystemTitleBarConfigured = _systemTitleBarConfigured;
        s.AfterLaunchAction = _afterLaunchAction;
        s.ShowTrayIcon = _showTrayIcon;
        s.ShowSystemNotifications = _showSystemNotifications;
        // issue #131: уведомления о длительных операциях. Флаги мониторинга режимов
        // в окне не редактируются — сохраняем значения, прочитанные из профиля.
        var existingLongOperation = s.LongOperationNotifications ?? new Models.LongOperationNotificationsSettings();
        s.LongOperationNotifications = new Models.LongOperationNotificationsSettings
        {
            Enabled = _longOperationNotificationsEnabled,
            Channel = LongOperationNotificationChannels.Normalize(_longOperationChannel),
            TelegramTarget = _longOperationTelegramTarget ?? "",
            ThresholdValue = _longOperationThresholdValue > 0 ? _longOperationThresholdValue : 30,
            ThresholdUnit = LongOperationThresholdUnits.Normalize(_longOperationThresholdUnit),
            MonitorEnterprise = existingLongOperation.MonitorEnterprise,
            MonitorConfigurator = existingLongOperation.MonitorConfigurator
        };
        s.CatchUpMissedTasks = _catchUpMissedTasks;
        s.MaintenanceFreeSpaceWarningGb = _maintenanceFreeSpaceWarningGb;
        // Общий тип СУБД по умолчанию (issue #106, v1.0.1.73).
        s.DefaultDbmsKind = _defaultDbmsKind;
        s.EscapeToTray = _escapeToTray;
        s.ConfirmCustomActions = _confirmCustomActions;
        // Правка структуры меню «Утилиты» (issue #374). Флаг инициализации (issue #146)
        // отличает явное решение пользователя от «настройка ещё не сохранялась».
        s.UtilitiesMenuEditingEnabled = _utilitiesMenuEditingEnabled;
        s.UtilitiesMenuEditingEnabledInitialized = true;
        // Правка структуры меню трея (issue #62).
        s.TrayMenuEditingEnabled = _trayMenuEditingEnabled;
        // Правка структуры контекстного меню базы (issue #56).
        s.ContextMenuEditingEnabled = _contextMenuEditingEnabled;
        // Общая авторизация для всех ИБ (issue #57): прежняя (legacy) и раздельные
        // по режимам запуска (Enterprise/Configurator).
        s.CommonAuthorization = _commonAuthorization;
        s.CommonEnterpriseAuth = _commonEnterpriseAuth;
        s.CommonConfiguratorAuth = _commonConfiguratorAuth;
        s.CompactMode = _compactMode;
        s.ExplorerIntegrationEnabled = _explorerIntegrationEnabled;
        // Автозапуск при старте ОС (функция №31) и копия экрана (функция №30, Этап 8).
        s.AutoStartEnabled = _autoStartEnabled;
        // «Сворачивать после запуска» (issue #198).
        s.MinimizeOnStartup = _minimizeOnStartup;
        s.ScreenshotHotkey = _screenshotHotkey;
        s.ScreenshotSaveDirectory = _screenshotSaveDirectory;
        s.TemplateCatalogPaths = _templateCatalogPaths.ToList();
        s.HotkeyEnterprise = _hotkeyEnterprise;
        s.HotkeyConfigurator = _hotkeyConfigurator;
        s.HotkeyFavorite = _hotkeyFavorite;
        s.HotkeyEdit = _hotkeyEdit;
        s.HotkeyDelete = _hotkeyDelete;
        s.HotkeyClearCache = _hotkeyClearCache;
        s.HotkeyAdd = _hotkeyAdd;
        s.HotkeyPin = _hotkeyPin;
        s.HotkeyShowAll = _hotkeyShowAll;
        s.HotkeyShowFavorites = _hotkeyShowFavorites;
        s.HotkeyShowRecent = _hotkeyShowRecent;
        s.HotkeyShowRunning = _hotkeyShowRunning;
        s.HotkeyClearSearch = _hotkeyClearSearch;
        s.HotkeyClearTags = _hotkeyClearTags;
        s.HotkeyRightPanelDetails = _hotkeyRightPanelDetails;
        s.HotkeyFindInList = _hotkeyFindInList;
        // Меню закладок (issue #356): настраиваемый хоткей, по умолчанию Ctrl+B.
        s.HotkeyBookmarksMenu = _hotkeyBookmarksMenu;
        s.HotkeySwitchUser = _hotkeySwitchUser;
        // «Собрать диагностику» (issue #99, v1.0.1.23).
        s.HotkeyCollectDiagnostics = _hotkeyCollectDiagnostics;
        s.HotkeyCheckUpdate = _hotkeyCheckUpdate;
        s.HotkeyActualReleases = _hotkeyActualReleases;
        s.HotkeyPlatformUpdate = _hotkeyPlatformUpdate;
        // Глобальная горячая клавиша «показать главное окно» (issue #82).
        s.GlobalShowWindowHotkey = _globalShowWindowHotkey;
        // Учётная запись ИТС (issue #333): выбранная запись справочника its_accounts.json
        // (пусто — «Основная»). Старые поля UpdatesLogin/UpdatesPassword не записываются —
        // они нужны только для однократной миграции в справочник.
        s.ItsAccountId = _itsAccountId;
        // Блокировка сеансов ИБ (функция №20, Ctrl+Alt+L) и временная блокировка приложения (функция №19).
        s.HotkeySessionLock = _hotkeySessionLock;
        s.HotkeyLockApp = _hotkeyLockApp;
        // Администрирование ИБ (Этап 6, функция №29 + консоль серверов).
        s.HotkeyCheckIntegrity = _hotkeyCheckIntegrity;
        s.HotkeyServerConsole = _hotkeyServerConsole;
        // Инспектор процессов 1С (issue #134, доработка ArtyoZ).
        s.HotkeyProcessInspector = _hotkeyProcessInspector;
        // Выбранная версия платформы для внешней консоли (issue #135).
        s.ServerConsolePlatformVersion = _serverConsolePlatformVersion;
        // Управление службами (issue #11): хоткей по умолчанию Ctrl+Shift+S.
        s.HotkeyServices = _hotkeyServices;
        // Меню служб (issue #11, пункт 6): настраиваемый хоткей, по умолчанию Ctrl+Shift+Alt+S.
        s.HotkeyServicesMenu = _hotkeyServicesMenu;
        s.AppLockPasswordHash = _appLockPasswordHash;
        // Активная блокировка переживает перезапуск приложения (issue #294).
        s.AppLockActive = _appLockActive;
        // Масштаб строк списка и его хоткеи (issue #303).
        s.ListZoomFactor = _listZoomFactor;
        s.HotkeyZoomIn = _hotkeyZoomIn;
        s.HotkeyZoomOut = _hotkeyZoomOut;
        s.HotkeyZoomReset = _hotkeyZoomReset;
        s.SortField = _sortField;
        s.SortAscending = _sortAscending;
        s.FavoriteHotkeyIds = _favoriteHotkeyIds.ToList();
        s.NoGroupColor = _noGroupColor;
        s.NoGroupIconColor = _noGroupIconColor;
        s.NoGroupIcon = _noGroupIcon;
        s.PinnedColor = _pinnedColor;
        s.PinnedIconColor = _pinnedIconColor;
        // Доли цвета строки-папки (issue #145) сохраняются вместе с остальными
        // настройками и применяются сразу при изменении.
        s.GroupColorTintPercent = AppSettings.NormalizeGroupColorTintPercent(_groupColorTintPercent);
        s.GroupColorHoverTintPercent = AppSettings.NormalizeGroupColorTintPercent(_groupColorHoverTintPercent);
        s.PinnedIcon = _pinnedIcon;
        s.FontFamily = _fontFamily;
        s.FontSize = _fontSize;
        s.FontWeight = _fontWeight;
        s.FontStyle = _fontStyle;
        s.ElementFonts = _elementFonts;
        s.LastSelectedInfobaseId = _lastSelectedInfobaseId;
        s.LastSelectedGroupPath = _lastSelectedGroupPath;
        // issue #187: где именно было выделение (Pinned/Home), чтобы после перезапуска
        // восстановить нужную копию строки, а не всегда «Закреплённые».
        s.LastSelectionScope = LastSelectionScope;
        s.CustomLaunchParameters = _customLaunchParameters.ToList();
        // Глобальное действие по двойному щелчку на базе (функция №28 StartManager).
        s.DefaultDoubleClickAction = _defaultDoubleClickAction;
        s.ProfileBackupDirectory = _profileBackupDirectory;
        s.ProfileRestoreOnStartup = _profileRestoreOnStartup;
        s.FileSizeCache = new Dictionary<string, Models.FileSizeCacheEntry>(_fileSizeCache);
        // Режим функциональности (Этап 10 StartManager): «Пользователь»/«Специалист»/«Разработчик».
        s.FunctionalMode = _functionalMode;
        s.LaunchConfigDefaults = _launchConfigDefaults;
        _repository.SaveSettings(s);
    }

    /// <summary>
    /// Сохраняет ширины колонок списка баз в настройках.
    /// </summary>
    public void SaveColumnWidths(double nameWidth, double versionWidth, double configurationWidth, double configurationVersionWidth, double launchModeWidth, double serverWidth, double lastLaunchWidth, double actionsWidth)
    {
        NameColumnWidth = nameWidth;
        VersionColumnWidth = versionWidth;
        ConfigurationColumnWidth = configurationWidth;
        ConfigurationVersionColumnWidth = configurationVersionWidth;
        LaunchModeColumnWidth = launchModeWidth;
        ServerColumnWidth = serverWidth;
        LastLaunchColumnWidth = lastLaunchWidth;
        ActionsColumnWidth = actionsWidth;
        SaveSettings();
    }

    /// <summary>
    /// Обновляет ширины колонок в памяти (без сохранения в файл).
    /// Используется для синхронизации колонок строк во время перетаскивания разделителя.
    /// </summary>
    public void UpdateColumnWidths(double nameWidth, double versionWidth, double configurationWidth, double configurationVersionWidth, double launchModeWidth, double serverWidth, double lastLaunchWidth, double actionsWidth)
    {
        NameColumnWidth = nameWidth;
        VersionColumnWidth = versionWidth;
        ConfigurationColumnWidth = configurationWidth;
        ConfigurationVersionColumnWidth = configurationVersionWidth;
        LaunchModeColumnWidth = launchModeWidth;
        ServerColumnWidth = serverWidth;
        LastLaunchColumnWidth = lastLaunchWidth;
        ActionsColumnWidth = actionsWidth;
    }
}
#endif

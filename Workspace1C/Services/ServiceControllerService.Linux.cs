#if LINUX
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace Workspace1C.Services;

/// <summary>
/// Управление системными службами Linux (issue #11) поверх <c>systemctl</c>.
/// Список — <c>systemctl list-units --type=service --all</c>, статус из колонок
/// ACTIVE/SUB; команды — <c>start/stop/restart</c>. Пауза/продолжение НЕ поддерживаются
/// (systemd не имеет аналога SERVICE_PAUSE_CONTINUE) — у всех служб
/// <see cref="ServiceInfo.CanPauseAndContinue"/> == false, кнопки «Пауза/Восстановить»
/// неактивны. Если systemd недоступен (<c>systemctl is-system-running</c> не отвечает),
/// <see cref="IsAvailable"/> == false, окно показывает подсказку и блокирует действия.
/// Системного диалога (<c>services.msc</c>) на Linux нет — <see cref="CanOpenSystemDialog"/> == false.
/// </summary>
public sealed class ServiceControllerService : IServiceControllerService
{
    /// <summary>Таймаут выполнения команды systemctl, миллисекунды (~15 с).</summary>
    private const int CommandTimeoutMs = 15000;

    /// <inheritdoc />
    /// <remarks>
    /// Issue #241: <c>systemctl is-system-running</c> возвращает код выхода 1 при состоянии
    /// <c>degraded</c> (когда на машине есть хотя бы один упавший unit), хотя сам systemd
    /// полностью работоспособен. Поэтому проверяем наличие <c>/run/systemd/system</c>
    /// (официальный критерий <c>sd_booted(3)</c>) и вывод <c>is-system-running</c>
    /// независимо от кода выхода (кроме состояния <c>offline</c>).
    /// </remarks>
    public bool IsAvailable
    {
        get
        {
            if (!System.IO.Directory.Exists("/run/systemd/system"))
                return false;
            var res = RunSystemCtlWithOutput("is-system-running --no-pager");
            if (res is null)
                return false;
            var state = res.Value.Stdout.Trim().ToLowerInvariant();
            if (state.Length == 0)
                return res.Value.ExitCode == 0;
            return state is not "offline";
        }
    }

    /// <inheritdoc />
    public bool CanOpenSystemDialog => false;

    /// <inheritdoc />
    /// <remarks>
    /// Issue #241: на Linux права на управление выбранными службами systemd без постоянного
    /// запроса пароля выдаются одной кнопкой через правило Polkit (<see cref="ServiceRights.LinuxPolkitRulePath"/>)
    /// и единственный запрос пароля через <c>pkexec</c>.
    /// </remarks>
    public bool CanGrantControlRights => IsAvailable && IsPolkitGrantSupported();

    /// <inheritdoc />
    public ServiceRightsResult GrantControlRights(IReadOnlyList<string> serviceNames)
    {
        var result = new ServiceRightsResult();
        if (!CanGrantControlRights)
            return ServiceRightsResult.Unsupported();
        if (serviceNames is null || serviceNames.Count == 0)
            return result;

        var userName = (Environment.UserName ?? string.Empty).Trim();
        if (!ServiceRights.IsSafePolkitIdentifier(userName))
        {
            result.Error = "Не удалось определить имя текущего пользователя.";
            return result;
        }

        string? existingContent = null;
        try
        {
            if (System.IO.File.Exists(ServiceRights.LinuxPolkitRulePath))
                existingContent = System.IO.File.ReadAllText(ServiceRights.LinuxPolkitRulePath, Encoding.UTF8);
        }
        catch
        {
            // Файл может быть недоступен на чтение без root — продолжим со свежим списком.
        }

        var existingUnits = ServiceRights.ParsePolkitRuleUnits(existingContent, userName);
        var toAdd = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in serviceNames)
        {
            var unit = NormalizeUnit(raw);
            if (!seen.Add(unit))
                continue;
            if (!ServiceRights.IsSafePolkitIdentifier(unit))
            {
                result.Failed[raw ?? string.Empty] = "недопустимое имя службы";
                continue;
            }
            if (existingUnits.Contains(unit))
                result.AlreadyGranted.Add(unit);
            else
                toAdd.Add(unit);
        }

        if (toAdd.Count == 0)
            return result;

        var merged = new HashSet<string>(existingUnits, StringComparer.Ordinal);
        foreach (var u in toAdd)
            merged.Add(u);

        var ruleText = ServiceRights.BuildPolkitRule(userName, merged);
        var tempFile = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"workspace1c-polkit-{Guid.NewGuid():N}.rules");

        try
        {
            System.IO.File.WriteAllText(tempFile, ruleText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            var psi = new ProcessStartInfo("pkexec")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add("install");
            psi.ArgumentList.Add("-m");
            psi.ArgumentList.Add("0644");
            psi.ArgumentList.Add("-o");
            psi.ArgumentList.Add("root");
            psi.ArgumentList.Add("-g");
            psi.ArgumentList.Add("root");
            psi.ArgumentList.Add(tempFile);
            psi.ArgumentList.Add(ServiceRights.LinuxPolkitRulePath);

            using var process = Process.Start(psi);
            if (process is null)
            {
                result.Error = "Не удалось запустить pkexec.";
                return result;
            }

            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(120_000))
            {
                try { process.Kill(); } catch { /* процесс мог завершиться */ }
                result.Error = "Превышено время ожидания выдачи прав.";
                return result;
            }

            var stderr = stderrTask.GetAwaiter().GetResult().Trim();
            if (process.ExitCode == 126 || process.ExitCode == 127)
            {
                result.Canceled = true;
                return result;
            }
            if (process.ExitCode != 0)
            {
                result.Error = string.IsNullOrEmpty(stderr) ? $"pkexec: код {process.ExitCode}" : stderr;
                return result;
            }

            result.Granted.AddRange(toAdd);
            return result;
        }
        catch (Exception ex)
        {
            result.Error = ex.Message;
            return result;
        }
        finally
        {
            try { if (System.IO.File.Exists(tempFile)) System.IO.File.Delete(tempFile); } catch { /* temp */ }
        }
    }

    private static bool IsPolkitGrantSupported()
    {
        try
        {
            if (!System.IO.Directory.Exists("/etc/polkit-1/rules.d"))
                return false;
            return System.IO.File.Exists("/usr/bin/pkexec") || System.IO.File.Exists("/bin/pkexec");
        }
        catch
        {
            return false;
        }
    }

    /// <inheritdoc />
    public void OpenSystemServicesDialog()
    {
        // На Linux системного диалога служб нет; кнопка не показывается (CanOpenSystemDialog == false).
    }

    /// <inheritdoc />
    public IReadOnlyList<ServiceInfo> GetAllServices()
    {
        var result = new List<ServiceInfo>();
        // --plain — без «цветных» маркеров, -p/--no-pager — без пейджера.
        var output = RunSystemCtl("list-units --type=service --all --no-legend --no-pager --plain");
        if (string.IsNullOrWhiteSpace(output))
            return result;

        foreach (var line in output.Split('\n'))
        {
            var parsed = ParseUnitLine(line.TrimEnd('\r'));
            if (parsed is null)
                continue;
            var (unit, active, description) = parsed.Value;
            result.Add(new ServiceInfo
            {
                ServiceName = unit,
                DisplayName = string.IsNullOrWhiteSpace(description) ? unit : description,
                Status = MapActiveState(active),
                CanPauseAndContinue = false,
                CanStop = true
            });
        }
        return result;
    }

    /// <inheritdoc />
    public ServiceInfo GetStatus(string serviceName)
    {
        var unit = NormalizeUnit(serviceName);
        if (unit.Length == 0)
            return NotFound(serviceName);

        // Issue #241: systemctl is-active возвращает код выхода 3 для остановленных (inactive/failed)
        // служб — проверяем вывод независимо от кода выхода, иначе остановленные службы считались NotFound.
        var res = RunSystemCtlWithOutput("is-active " + Quote(unit));
        if (res is null)
            return NotFound(serviceName);

        var active = res.Value.Stdout.Trim();
        if (active.Length == 0 || res.Value.ExitCode == 4)
            return NotFound(serviceName);

        var status = MapActiveState(active);
        if (status == ServiceStatus.Stopped)
        {
            var load = RunSystemCtlWithOutput("show -p LoadState --value " + Quote(unit));
            if (load is not null && string.Equals(load.Value.Stdout.Trim(), "not-found", StringComparison.OrdinalIgnoreCase))
                return NotFound(serviceName);
        }

        return new ServiceInfo
        {
            ServiceName = unit,
            DisplayName = unit,
            Status = status,
            CanPauseAndContinue = false,
            CanStop = true
        };
    }

    /// <inheritdoc />
    public bool Start(string serviceName) => RunSystemCtl("start " + Quote(NormalizeUnit(serviceName))) is not null;

    /// <inheritdoc />
    public bool Stop(string serviceName) => RunSystemCtl("stop " + Quote(NormalizeUnit(serviceName))) is not null;

    /// <inheritdoc />
    public bool Continue(string serviceName) => false;

    /// <inheritdoc />
    public bool Pause(string serviceName) => false;

    /// <inheritdoc />
    public bool Restart(string serviceName) => RunSystemCtl("restart " + Quote(NormalizeUnit(serviceName))) is not null;

    // ===================== Вспомогательное =====================

    /// <summary>Дополняет имя unit'а суффиксом .service, если его нет.</summary>
    private static string NormalizeUnit(string serviceName)
    {
        var name = (serviceName ?? string.Empty).Trim();
        if (name.Length == 0)
            return string.Empty;
        return name.EndsWith(".service", StringComparison.Ordinal) ? name : name + ".service";
    }

    /// <summary>Экранирует аргумент для командной строки (пробелы/кавычки).</summary>
    private static string Quote(string value)
    {
        if (value.Length == 0)
            return "\"\"";
        return "\"" + value.Replace("\"", "\\\"") + "\"";
    }

    /// <summary>
    /// Запускает systemctl с аргументами и возвращает stdout при нулевом коде выхода
    /// (null — недоступен/ошибка/таймаут). Процесс с захватом stdout/stderr и
    /// «тихим» окном, таймаут <see cref="CommandTimeoutMs"/> мс (паттерн RacClient).
    /// </summary>
    private static string? RunSystemCtl(string arguments)
    {
        var res = RunSystemCtlWithOutput(arguments);
        return res is { ExitCode: 0 } ? res.Value.Stdout : null;
    }

    private static (int ExitCode, string Stdout)? RunSystemCtlWithOutput(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo("systemctl", arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using var process = Process.Start(psi);
            if (process is null)
                return null;

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(CommandTimeoutMs))
            {
                try { process.Kill(); } catch { /* процесс мог завершиться */ }
                return null;
            }

            var stdout = stdoutTask.GetAwaiter().GetResult();
            _ = stderrTask.GetAwaiter().GetResult(); // прочитали, чтобы канал не заблокировал процесс
            return (process.ExitCode, stdout);
        }
        catch
        {
            // systemctl не найден / нет прав на запуск — считаем недоступным.
            return null;
        }
    }

    /// <summary>
    /// Разбирает строку вывода <c>list-units --plain</c>:
    /// UNIT LOAD ACTIVE SUB DESCRIPTION (описание может содержать пробелы).
    /// </summary>
    private static (string Unit, string Active, string Description)? ParseUnitLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return null;

        var parts = line.Split((char[]?)null, 4, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
            return null;

        var unit = parts[0].Trim();
        if (!unit.EndsWith(".service", StringComparison.Ordinal))
            return null; // интересуют только службы (не sockets/timers/...)

        var active = parts[2].Trim();
        var description = parts.Length >= 4 ? parts[3].Trim() : string.Empty;
        return (unit, active, description);
    }

    /// <summary>Маппинг состояния ACTIVE (или вывода is-active) на операционный статус.</summary>
    private static ServiceStatus MapActiveState(string active)
    {
        switch (active.Trim().ToLowerInvariant())
        {
            case "active":
                return ServiceStatus.Running;
            case "activating":
                return ServiceStatus.Starting;
            case "deactivating":
                return ServiceStatus.Stopping;
            case "inactive":
            case "failed":
                return ServiceStatus.Stopped;
            default:
                return ServiceStatus.Unknown;
        }
    }

    private static ServiceInfo NotFound(string serviceName) => new()
    {
        ServiceName = serviceName,
        DisplayName = serviceName,
        Status = ServiceStatus.NotFound,
        CanPauseAndContinue = false,
        CanStop = false
    };
}
#endif
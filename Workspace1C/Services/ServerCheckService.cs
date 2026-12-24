using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Сбор данных и запуск экспресс-проверки базы и сервера (пункт 2 бесплатной редакции):
/// версии платформы (<see cref="IPlatformVersionService"/>), службы 1С
/// (<see cref="IServiceControllerService"/>), порты сервера (TCP-зонд), свободное место
/// (<see cref="DiskFreeSpaceHelper"/>), давность копии (<see cref="Infobase.LastBackupUtc"/>)
/// и публикация. Решение о статусах принимает чистый <see cref="ServerCheckEvaluator"/>.
/// Функция только читающая.
/// </summary>
public static class ServerCheckService
{
    /// <summary>Таймаут одного TCP-зонда порта, мс.</summary>
    public const int PortProbeTimeoutMs = 1500;

    public static async Task<ServerCheckReport> RunAsync(
        Infobase infobase,
        ServerCheckOptions? options,
        CancellationToken ct)
    {
        if (infobase is null)
            throw new ArgumentNullException(nameof(infobase));
        options ??= ServerCheckOptions.CreateDefault();

        var measurements = await CollectAsync(infobase, options, ct).ConfigureAwait(false);
        return ServerCheckEvaluator.Evaluate(measurements, options);
    }

    /// <summary>Собирает измерения по базе (без оценки) — вынесено для тестов/повторного использования.</summary>
    public static async Task<ServerCheckMeasurements> CollectAsync(
        Infobase infobase,
        ServerCheckOptions options,
        CancellationToken ct)
    {
        var connection = infobase.Connection;
        var isFile = connection?.Type == ConnectionType.File;
        var isServer = connection?.Type == ConnectionType.ClientServer;

        // ---- Платформа ----
        var installed = new List<string>();
        try
        {
            var platformService = AppServices.TryGetService<IPlatformVersionService>();
            if (platformService is not null)
                installed = platformService.FindInstalledVersions() ?? new List<string>();
        }
        catch
        {
            // служба недоступна — показываем «нет данных»
        }

        // ---- Службы 1С ----
        var running = 0;
        var stopped = 0;
        var servicesApplicable = true;
        try
        {
            var controller = AppServices.TryGetService<IServiceControllerService>();
            if (controller is not null)
            {
                var filters = (options.ServiceNameFilters ?? new List<string>())
                    .Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim()).ToList();
                foreach (var service in controller.GetAllServices())
                {
                    if (service is null || !MatchesAny(service, filters))
                        continue;
                    if (service.Status == ServiceStatus.Running)
                        running++;
                    else
                        stopped++;
                }
            }
            else
            {
                servicesApplicable = false;
            }
        }
        catch
        {
            servicesApplicable = false;
        }

        // ---- Порты (только клиент-серверная база) ----
        var ports = new List<(int Port, bool Reachable)>();
        if (isServer && !string.IsNullOrWhiteSpace(connection!.Server))
        {
            var host = connection.Server;
            var map = ServerPortsGuesser.Guess(connection.Port);
            foreach (var port in new[] { map.Agent, map.Cluster, map.Ras }.Distinct())
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var probe = await NetworkDiagnosticsService
                        .TcpPortCheckAsync(host, port, PortProbeTimeoutMs, ct).ConfigureAwait(false);
                    ports.Add((port, probe.Reachable));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    ports.Add((port, false));
                }
            }
        }

        // ---- Свободное место (только файловая база) ----
        long? freeBytes = null;
        if (isFile && !string.IsNullOrWhiteSpace(connection!.FilePath))
        {
            try
            {
                freeBytes = DiskFreeSpaceHelper
                    .TryGetInfo(connection.FilePath, DiskFreeSpaceHelper.DefaultDriveResolver)?.FreeBytes;
            }
            catch
            {
                freeBytes = null;
            }
        }

        return new ServerCheckMeasurements
        {
            InfobaseName = infobase.Name ?? string.Empty,
            NowLocal = DateTime.Now,
            PlatformApplicable = true,
            ExpectedPlatform = infobase.PlatformVersion,
            InstalledPlatforms = installed,
            ServicesApplicable = servicesApplicable,
            ServicesRunning = running,
            ServicesStopped = stopped,
            PortsApplicable = isServer,
            Ports = ports,
            FreeSpaceApplicable = isFile,
            FreeBytes = freeBytes,
            HasBackup = infobase.LastBackupUtc.HasValue,
            LastBackupUtc = infobase.LastBackupUtc,
            WebUrl = connection?.WebUrl
        };
    }

    private static bool MatchesAny(ServiceInfo service, IReadOnlyList<string> filters)
    {
        if (filters.Count == 0)
            return true;
        var name = service.ServiceName ?? string.Empty;
        var display = service.DisplayName ?? string.Empty;
        foreach (var filter in filters)
        {
            if (name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                || display.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }
}

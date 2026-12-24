using System;
using System.Collections.Generic;
using System.Linq;

namespace Workspace1C.Models;

/// <summary>Вид проверки экспресс-проверки базы и сервера (пункт 2 бесплатной редакции).</summary>
public enum ServerCheckId
{
    /// <summary>Установленные версии платформы 1С.</summary>
    Platform,

    /// <summary>Службы сервера 1С.</summary>
    Services,

    /// <summary>Порты сервера 1С.</summary>
    Ports,

    /// <summary>Свободное место на диске.</summary>
    FreeSpace,

    /// <summary>Давность резервной копии.</summary>
    Backup,

    /// <summary>Публикация на веб-сервере.</summary>
    Publications
}

/// <summary>Статус проверки: норма / внимание / проблема. Порядок важен (Max = худший).</summary>
public enum ServerCheckStatus
{
    Normal = 0,
    Attention = 1,
    Problem = 2
}

/// <summary>
/// Одна проверка экспресс-проверки: что проверяли, статус и нейтральное измеренное
/// значение (числа/даты/имена). Текст «что делать» формируется в ViewModel по
/// локализации — модель и оценщик остаются чистыми.
/// </summary>
public sealed class ServerCheckItem
{
    public ServerCheckId Id { get; init; }

    public ServerCheckStatus Status { get; init; }

    /// <summary>Измеренное значение (нейтральное): «8.3.25.1394», «3/4», «12,4 GB», «5» и т. п.</summary>
    public string Measured { get; init; } = string.Empty;
}

/// <summary>Сводный отчёт экспресс-проверки.</summary>
public sealed class ServerCheckReport
{
    public string InfobaseName { get; init; } = string.Empty;

    public DateTime GeneratedLocal { get; init; }

    public List<ServerCheckItem> Items { get; init; } = new();

    /// <summary>Худший статус среди проверок (нет проверок — норма).</summary>
    public ServerCheckStatus Overall => Items.Count == 0
        ? ServerCheckStatus.Normal
        : Items.Max(i => i.Status);
}

/// <summary>
/// Настройки экспресс-проверки (пороги). Сохраняются в <c>server_check.json</c>
/// в каталоге данных профиля (см. <see cref="Services.ServerCheckStore"/>).
/// </summary>
public sealed class ServerCheckOptions
{
    /// <summary>Порог «мало места», ГБ (свободно меньше — проблема; менее 1.5× — внимание).</summary>
    public int MinFreeSpaceGb { get; set; } = 10;

    /// <summary>Максимальный возраст резервной копии, дней (старше — проблема).</summary>
    public int MaxBackupAgeDays { get; set; } = 7;

    /// <summary>Подстроки имён служб 1С (по имени или отображаемому имени).</summary>
    public List<string> ServiceNameFilters { get; set; } = new()
    {
        "1cv8", "srv1cv8", "1C:Enterprise", "ras", "rmngr", "rphost"
    };

    public static ServerCheckOptions CreateDefault() => new();

    public const string DefaultServiceFiltersText = "1cv8, srv1cv8, 1C:Enterprise, ras, rmngr, rphost";
}

/// <summary>
/// Собранные «сырые» измерения для одной базы — вход чистого
/// <see cref="Services.ServerCheckEvaluator"/>. Заполняется
/// <see cref="Services.ServerCheckService"/> из существующих сервисов.
/// </summary>
public sealed class ServerCheckMeasurements
{
    public string InfobaseName { get; init; } = string.Empty;

    public DateTime NowLocal { get; init; } = DateTime.Now;

    // ---- Платформа ----
    public bool PlatformApplicable { get; init; } = true;
    public string? ExpectedPlatform { get; init; }
    public IReadOnlyList<string> InstalledPlatforms { get; init; } = Array.Empty<string>();

    // ---- Службы ----
    public bool ServicesApplicable { get; init; } = true;
    public int ServicesRunning { get; init; }
    public int ServicesStopped { get; init; }

    // ---- Порты ----
    public bool PortsApplicable { get; init; }
    public IReadOnlyList<(int Port, bool Reachable)> Ports { get; init; } = Array.Empty<(int, bool)>();

    // ---- Свободное место ----
    public bool FreeSpaceApplicable { get; init; }
    public long? FreeBytes { get; init; }

    // ---- Резервные копии ----
    public bool HasBackup { get; init; }
    public DateTime? LastBackupUtc { get; init; }

    // ---- Публикации ----
    public string? WebUrl { get; init; }
}

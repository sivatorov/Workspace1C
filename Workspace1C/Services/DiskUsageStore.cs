using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>Данные файла <c>disk_usage.json</c>: снимки «Что заняло диск» всех баз.</summary>
public sealed class DiskUsageData
{
    public List<DiskUsageSnapshot> Snapshots { get; set; } = new();
}

/// <summary>
/// Хранилище снимков «Что заняло диск» (пункт 3 бесплатной редакции): файл
/// <c>disk_usage.json</c> в каталоге данных профиля (через
/// <see cref="FeatureDataStore.DataDirectory"/>; тесты задают явный каталог).
/// Снимки хранятся по базе, ротация — не более <see cref="DefaultMaxPerBase"/>
/// последних снимков на базу. Битый файл не роняет функцию — пустая история.
/// Ничего не удаляет: это только журнал замеров.
/// </summary>
public sealed class DiskUsageStore
{
    /// <summary>Имя файла хранилища.</summary>
    public const string FileName = "disk_usage.json";

    /// <summary>Сколько последних снимков хранится на базу по умолчанию.</summary>
    public const int DefaultMaxPerBase = 30;

    /// <summary>Максимально допустимый предел снимков на базу (защита от опечаток).</summary>
    public const int MaxAllowedPerBase = 1000;

    private readonly string? _directoryOverride;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private List<DiskUsageSnapshot>? _cache;

    /// <param name="directoryOverride">Явный каталог хранения (юнит-тесты); null — каталог данных профиля.</param>
    public DiskUsageStore(string? directoryOverride = null)
    {
        _directoryOverride = directoryOverride;
    }

    /// <summary>Каталог хранения: переопределение (тесты) → каталог данных профиля.</summary>
    public string DataDirectory =>
        !string.IsNullOrWhiteSpace(_directoryOverride)
            ? _directoryOverride!
            : FeatureDataStore.DataDirectory;

    /// <summary>Полный путь к файлу истории.</summary>
    public string FilePath => Path.Combine(DataDirectory, FileName);

    /// <summary>Все снимки, отсортированные по моменту замера.</summary>
    public IReadOnlyList<DiskUsageSnapshot> GetAll()
    {
        var all = Load();
        return all;
    }

    /// <summary>Читает файл целиком; битый файл — пустая история (не роняет вызов).</summary>
    public List<DiskUsageSnapshot> Load()
    {
        if (_cache is not null)
            return _cache;
        try
        {
            if (!File.Exists(FilePath))
            {
                _cache = new List<DiskUsageSnapshot>();
                return _cache;
            }
            var data = JsonSerializer.Deserialize<DiskUsageData>(File.ReadAllText(FilePath), _jsonOptions);
            _cache = data?.Snapshots ?? new List<DiskUsageSnapshot>();
            _cache.Sort((a, b) => a.TakenAtUtc.CompareTo(b.TakenAtUtc));
            return _cache;
        }
        catch
        {
            _cache = new List<DiskUsageSnapshot>();
            return _cache;
        }
    }

    /// <summary>
    /// Добавляет снимок базы, применяет ротацию (<paramref name="maxPerBase"/> последних
    /// снимков на базу) и сохраняет файл. Пустой <see cref="DiskUsageSnapshot.InfobaseId"/>
    /// игнорируется. Возвращает true, если снимок добавлен.
    /// </summary>
    public bool Add(DiskUsageSnapshot snapshot, int maxPerBase = DefaultMaxPerBase)
    {
        if (snapshot is null || string.IsNullOrWhiteSpace(snapshot.InfobaseId))
            return false;

        var all = Load();
        all.Add(snapshot);
        var rotated = Rotate(all, maxPerBase);
        all.Clear();
        all.AddRange(rotated);
        Save(all);
        return true;
    }

    /// <summary>Сохраняет список снимков (сортировка по моменту замера).</summary>
    public void Save(IReadOnlyList<DiskUsageSnapshot> snapshots)
    {
        var list = snapshots is List<DiskUsageSnapshot> l ? l : snapshots.ToList();
        list.Sort((a, b) => a.TakenAtUtc.CompareTo(b.TakenAtUtc));

        var dir = DataDirectory;
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(new DiskUsageData { Snapshots = list }, _jsonOptions);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, FilePath, overwrite: true);

        _cache = list;
    }

    /// <summary>
    /// Снимки базы, от новых к старым. <paramref name="excludeSnapshot"/> (обычно
    /// только что добавленный) исключается из выдачи — он нужен как «прошлый».
    /// </summary>
    public IReadOnlyList<DiskUsageSnapshot> GetHistory(
        string infobaseId, DiskUsageSnapshot? excludeSnapshot = null)
    {
        if (string.IsNullOrWhiteSpace(infobaseId))
            return Array.Empty<DiskUsageSnapshot>();
        return Load()
            .Where(s => s.InfobaseId == infobaseId && !ReferenceEquals(s, excludeSnapshot))
            .OrderByDescending(s => s.TakenAtUtc)
            .ToList();
    }

    /// <summary>
    /// Предыдущий снимок базы относительно <paramref name="current"/> (ближайший
    /// более ранний). null — прошлого снимка нет.
    /// </summary>
    public DiskUsageSnapshot? GetPrevious(string infobaseId, DiskUsageSnapshot current)
    {
        if (string.IsNullOrWhiteSpace(infobaseId) || current is null)
            return null;
        return Load()
            .Where(s => s.InfobaseId == infobaseId && !ReferenceEquals(s, current))
            .Where(s => s.TakenAtUtc < current.TakenAtUtc)
            .OrderByDescending(s => s.TakenAtUtc)
            .FirstOrDefault();
    }

    /// <summary>Последний снимок базы или null.</summary>
    public DiskUsageSnapshot? GetLatest(string infobaseId)
    {
        if (string.IsNullOrWhiteSpace(infobaseId))
            return null;
        return Load()
            .Where(s => s.InfobaseId == infobaseId)
            .OrderByDescending(s => s.TakenAtUtc)
            .FirstOrDefault();
    }

    /// <summary>
    /// Чистая функция ротации: на каждую базу оставляет не более <paramref name="maxPerBase"/>
    /// последних снимков. maxPerBase ≤ 0 — ротация не выполняется. Исходный список не меняется.
    /// </summary>
    public static List<DiskUsageSnapshot> Rotate(
        IReadOnlyList<DiskUsageSnapshot> snapshots, int maxPerBase)
    {
        if (snapshots is null || snapshots.Count == 0 || maxPerBase <= 0)
            return snapshots?.ToList() ?? new List<DiskUsageSnapshot>();

        var keep = new List<DiskUsageSnapshot>();
        foreach (var group in snapshots.GroupBy(s => s.InfobaseId ?? string.Empty))
        {
            keep.AddRange(group
                .OrderByDescending(s => s.TakenAtUtc)
                .Take(maxPerBase)
                .OrderBy(s => s.TakenAtUtc));
        }
        keep.Sort((a, b) => a.TakenAtUtc.CompareTo(b.TakenAtUtc));
        return keep;
    }

    /// <summary>Сброс кэша загрузки (для тестов между сценариями).</summary>
    public void Invalidate() => _cache = null;
}

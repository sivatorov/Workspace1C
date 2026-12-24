using System;
using System.Collections.Generic;

namespace Workspace1C.Models;

/// <summary>
/// Секция отчёта «Что заняло диск» (пункт 3 бесплатной редакции): кэш 1С, журналы
/// регистрации, резервные копии, временные файлы и сама информационная база.
/// </summary>
public enum DiskUsageSection
{
    /// <summary>Локальный кэш 1С (программный и пользовательский).</summary>
    Cache,

    /// <summary>Журнал регистрации файловой базы (1Cv8Log).</summary>
    Journals,

    /// <summary>Каталог резервных копий базы.</summary>
    Copies,

    /// <summary>Временные файлы (папка Temp и каталоги приложения).</summary>
    Temp,

    /// <summary>Сама информационная база (1Cv8.1CD).</summary>
    Database
}

/// <summary>Характер изменения строки отчёта относительно прошлого снимка.</summary>
public enum DiskUsageChange
{
    /// <summary>Прошлого снимка нет или размер не измерен — сравнить не с чем.</summary>
    Unknown,

    /// <summary>Размер не изменился.</summary>
    Same,

    /// <summary>Размер вырос.</summary>
    Grown,

    /// <summary>Размер уменьшился.</summary>
    Shrunk,

    /// <summary>Строки не было в прошлом снимке.</summary>
    Added,

    /// <summary>Строка исчезла (каталог удалён или больше не находится).</summary>
    Removed
}

/// <summary>
/// Одна строка снимка «Что заняло диск»: секция, подпись (ключ локализации),
/// путь и измеренный размер. <see cref="Bytes"/> = null — размер не измерен
/// (нет доступа, журнал на сервере, каталог не настроен).
/// </summary>
public sealed class DiskUsageItem
{
    /// <summary>Секция отчёта.</summary>
    public DiskUsageSection Section { get; set; }

    /// <summary>
    /// Стабильный ключ строки для сравнения снимков (например, <c>cache:ib</c>,
    /// <c>journal</c>, <c>copies</c>); не зависит от локали и пути.
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Ключ локализации подписи строки (<c>DiskUsage.Item.*</c>).</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Путь к каталогу/файлу; пусто — строка без пути (кнопка «Открыть папку» недоступна).</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Размер в байтах; null — не измерен.</summary>
    public long? Bytes { get; set; }

    /// <summary>True — прочитать размер не удалось (нет доступа, журнал на сервере).</summary>
    public bool AccessDenied { get; set; }

    /// <summary>Ключ локализации примечания (<c>DiskUsage.Note.*</c>) или null.</summary>
    public string? Note { get; set; }
}

/// <summary>
/// Снимок «Что заняло диск» по одной базе: момент замера, строки секций и
/// свободное место на диске. Хранится в <c>disk_usage.json</c> (см.
/// <see cref="Services.DiskUsageStore"/>); ничего не удаляет.
/// </summary>
public sealed class DiskUsageSnapshot
{
    /// <summary>Идентификатор базы (<see cref="Infobase.Id"/>).</summary>
    public string InfobaseId { get; set; } = string.Empty;

    /// <summary>Имя базы на момент снимка.</summary>
    public string InfobaseName { get; set; } = string.Empty;

    /// <summary>Момент замера (UTC).</summary>
    public DateTime TakenAtUtc { get; set; }

    /// <summary>Строки отчёта.</summary>
    public List<DiskUsageItem> Items { get; set; } = new();

    /// <summary>Диск, на котором лежит база или каталог копий (если определён).</summary>
    public string? DriveName { get; set; }

    /// <summary>Свободное место на диске в байтах; null — недоступно.</summary>
    public long? DriveFreeBytes { get; set; }
}

/// <summary>
/// Строка сравнения «было → стало» между прошлым и текущим снимками. Ключ
/// сопоставления — пара (секция, <see cref="Key"/>).
/// </summary>
public sealed class DiskUsageDiffRow
{
    /// <summary>Секция отчёта.</summary>
    public DiskUsageSection Section { get; set; }

    /// <summary>Стабильный ключ строки.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Ключ локализации подписи.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Путь из текущего снимка (или прошлого, если строка исчезла).</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Размер в прошлом снимке; null — прошлого снимка нет или строки не было.</summary>
    public long? PreviousBytes { get; set; }

    /// <summary>Размер в текущем снимке; null — не измерен или строки больше нет.</summary>
    public long? CurrentBytes { get; set; }

    /// <summary>Характер изменения.</summary>
    public DiskUsageChange Change { get; set; }

    /// <summary>Изменение в байтах (для Added/Removed — относительно нуля); null — не определено.</summary>
    public long? DeltaBytes { get; set; }

    /// <summary>Изменение в процентах от прошлого размера; null — не определено.</summary>
    public double? DeltaPercent { get; set; }

    /// <summary>Ключ локализации примечания или null.</summary>
    public string? Note { get; set; }

    /// <summary>True — прочитать размер не удалось.</summary>
    public bool AccessDenied { get; set; }
}

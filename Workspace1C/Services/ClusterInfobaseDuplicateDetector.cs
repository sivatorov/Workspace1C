using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Проверка дубликата привязки к базе ИБ в кластере серверов 1С (issue #197, последний
/// комментарий 7OH от 2026-12-04 20:27). Проверки существования базы на сервере 1С и для
/// файловой базы (1.0.1.149) работали, но при добавлении базы в <b>кластер</b> проверки не
/// было: 7OH добавил базы <c>ERP_1S</c> и <c>ERP_2S</c>, указав одну и ту же базу ИБ
/// <c>ERP_SQL</c>, — rac создал обе.
/// <para>
/// Дубликат (принятая трактовка, утверждена владельцем) — совпадение привязки к базе ИБ:
/// <see cref="RacInfobaseSummary.DbServer"/> + <see cref="RacInfobaseSummary.DbName"/>
/// (регистронезависимо, с <c>trim</c>) у существующей базы кластера и у создаваемой. Имя
/// базы в кластере (<see cref="RacInfobaseSummary.Name"/>) — НЕ признак дубликата: у двух
/// разных баз кластера может быть одна база ИБ. Пустые <c>DbServer</c>/<c>DbName</c>
/// дубликатом не считаются (иначе две «неполные» записи rac ложно блокировали бы создание).
/// </para>
/// <para>
/// Чистая логика без платформенных зависимостей, rac и UI — покрыта юнит-тестами. Проверка
/// выполняется ТОЛЬКО в интерактивном сценарии «Добавить базу» (вкладка «Базы» окна
/// «Серверы 1С»), а не в миграции/клонировании.
/// </para>
/// </summary>
public static class ClusterInfobaseDuplicateDetector
{
    /// <summary>
    /// Ищет в <paramref name="existing"/> базу кластера с той же привязкой к базе ИБ, что и
    /// создаваемая (<paramref name="request"/>): совпадение нормализованных
    /// <see cref="RacInfobaseSummary.DbServer"/> и <see cref="RacInfobaseSummary.DbName"/>
    /// (регистронезависимо). Возвращает <c>true</c> и найденную запись (для текста
    /// предупреждения) при обнаружении дубликата; иначе — <c>false</c> и <c>null</c>.
    /// </summary>
    /// <param name="existing">Уже загруженный список баз кластера («infobase summary list»).</param>
    /// <param name="request">Параметры создаваемой базы (поля диалога «Добавить базу»).</param>
    /// <param name="duplicate">Найденная существующая база с той же привязкой (или <c>null</c>).</param>
    public static bool TryFindDuplicate(
        IEnumerable<RacInfobaseSummary> existing,
        RacInfobaseCreateRequest request,
        out RacInfobaseSummary? duplicate)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(request);

        duplicate = null;

        var requestServer = NormalizeDbServer(request.DbServer);
        var requestName = NormalizeDbName(request.DbName);
        // Пустая привязка не может быть дубликатом: сравнивать нечего.
        if (requestServer.Length == 0 || requestName.Length == 0)
            return false;

        foreach (var candidate in existing)
        {
            if (candidate is null)
                continue;

            var existingServer = NormalizeDbServer(candidate.DbServer);
            var existingName = NormalizeDbName(candidate.DbName);
            if (existingServer.Length == 0 || existingName.Length == 0)
                continue;

            if (string.Equals(existingServer, requestServer, StringComparison.OrdinalIgnoreCase)
                && string.Equals(existingName, requestName, StringComparison.OrdinalIgnoreCase))
            {
                duplicate = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Нормализация сервера СУБД для сравнения: <c>trim</c> + учёт порта, если он явно указан.
    /// Порт входит в сравнение (разные порты — разные привязки), при этом разделитель
    /// приводится к <c>':'</c> и убираются пробелы, чтобы одинаковые «сервер+порт» в разном
    /// написании совпадали («srv, 1433» ≡ «srv:1433»). Без порта строка не меняется;
    /// IPv6-адреса и именованные экземпляры не затрагиваются.
    /// </summary>
    internal static string NormalizeDbServer(string? dbServer)
    {
        var value = (dbServer ?? string.Empty).Trim();
        if (value.Length == 0)
            return string.Empty;

        var separator = value.LastIndexOfAny(new[] { ':', ',' });
        if (separator > 0 && separator < value.Length - 1)
        {
            var host = value[..separator].Trim();
            var port = value[(separator + 1)..].Trim();
            // Порт — только цифры; иначе (IPv6-адрес «[::1]», экземпляр «srv\inst») строку не трогаем.
            if (host.Length > 0 && port.Length > 0 && port.All(char.IsAsciiDigit))
                return host + ":" + port;
        }

        return value;
    }

    /// <summary>Нормализация имени базы ИБ для сравнения: <c>trim</c> (регистр учитывается вызывающим).</summary>
    internal static string NormalizeDbName(string? dbName) => (dbName ?? string.Empty).Trim();

    /// <summary>
    /// Части привязки существующей базы для локализованного текста предупреждения (issue #197):
    /// имя базы в кластере и нормализованные сервер/имя БД. Текст собирает вызывающая сторона
    /// через <c>string.Format</c> с ключом <c>ServerMonitor.Infobase.DuplicateBindingFormat</c>.
    /// </summary>
    public static DuplicateBinding Describe(RacInfobaseSummary duplicate)
    {
        ArgumentNullException.ThrowIfNull(duplicate);

        return new DuplicateBinding(
            NormalizeDbName(duplicate.DbName),
            NormalizeDbServer(duplicate.DbServer),
            (duplicate.Name ?? string.Empty).Trim());
    }
}

/// <summary>
/// Описание найденного дубликата привязки к базе ИБ (issue #197) для текста предупреждения:
/// имя базы ИБ, сервер СУБД и имя базы в кластере.
/// </summary>
/// <param name="DbName">Имя базы ИБ на сервере СУБД (нормализованное).</param>
/// <param name="DbServer">Сервер СУБД (нормализованный, с учётом порта).</param>
/// <param name="ClusterName">Имя существующей базы в кластере.</param>
public readonly record struct DuplicateBinding(string DbName, string DbServer, string ClusterName);

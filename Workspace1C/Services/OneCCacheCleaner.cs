using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Workspace1C.Models;
#if WINDOWS
using Microsoft.Win32;
#endif

namespace Workspace1C.Services;

/// <summary>
/// Тип локального кеша платформы 1С.
/// </summary>
[Flags]
public enum OneCCacheKind
{
    /// <summary>Не очищать кеш.</summary>
    None = 0,

    /// <summary>
    /// Программный кеш: %LOCALAPPDATA%\1C\1cv8…
    /// </summary>
    Program = 1,

    /// <summary>
    /// Пользовательский кеш: %APPDATA%\1C\1cv8…
    /// </summary>
    User = 2,

    /// <summary>Программный и пользовательский кеш одновременно.</summary>
    All = Program | User
}

/// <summary>
/// Сервис очистки локального кеша платформы 1С для одной или нескольких информационных баз.
/// </summary>
public static class OneCCacheCleaner
{
    // Дополнительные корни кеша из настроек пользователя (issue #109): каталоги, где 1С
    // хранит кеш в нестандартном расположении (перенос копированием, junction на уровне
    // родителя «1C» и т.п.). Применяются дополнительно к штатным корням платформы;
    // заполнение — Settings.SetAdditionalCacheRoots → OneCCacheCleaner.SetAdditionalRoots.
    private static readonly object s_additionalRootsLock = new();
    private static List<string> s_additionalRoots = new();

    /// <summary>
    /// Задаёт дополнительные корни кеша 1С (issue #109). Вызывается при старте приложения
    /// и после изменения настроек. Пустые/нулевые значения игнорируются, дубликаты
    /// (без учёта регистра) убираются. Null сбрасывает список.
    /// </summary>
    public static void SetAdditionalRoots(IEnumerable<string?>? roots)
    {
        var normalized = (roots ?? Enumerable.Empty<string?>())
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        lock (s_additionalRootsLock)
        {
            s_additionalRoots = normalized;
        }
    }

    /// <summary>Снимок дополнительных корней (для тестов и диагностики).</summary>
    internal static IReadOnlyList<string> GetAdditionalRootsSnapshot()
    {
        lock (s_additionalRootsLock)
        {
            return s_additionalRoots.ToList();
        }
    }

    /// <summary>
    /// Возвращает все реально существующие каталоги кеша указанной базы (issue #110):
    /// публичная обёртка над перечислением кеша для команд «Открыть папку кеша».
    /// Пути дедуплицированы и отсортированы.
    /// </summary>
    public static IReadOnlyList<string> GetCacheDirectories(Infobase infobase, OneCCacheKind kind)
    {
        if (infobase is null || kind == OneCCacheKind.None)
            return Array.Empty<string>();
        return EnumerateCacheDirectories(infobase, kind)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Очищает программный и пользовательский кеш 1С для указанной информационной базы.
    /// </summary>
    /// <param name="infobase">Информационная база, кеш которой нужно очистить.</param>
    /// <returns>Количество фактически удалённых каталогов кеша.</returns>
    public static int Clear(Infobase infobase)
    {
        return Clear(infobase, OneCCacheKind.All);
    }

    /// <summary>
    /// Очищает кеш указанного типа для одной информационной базы.
    /// </summary>
    /// <param name="infobase">Информационная база, кеш которой нужно очистить.</param>
    /// <param name="kind">Тип очищаемого кеша (программный и/или пользовательский).</param>
    /// <returns>Количество фактически удалённых каталогов кеша.</returns>
    public static int Clear(Infobase infobase, OneCCacheKind kind)
    {
        return Clear(new[] { infobase }, kind);
    }

    /// <summary>
    /// Очищает кеш указанного типа для набора информационных баз.
    /// </summary>
    /// <param name="infobases">Набор информационных баз, кеш которых нужно очистить.</param>
    /// <param name="kind">Тип очищаемого кеша (программный и/или пользовательский).</param>
    /// <returns>Количество фактически удалённых каталогов кеша.</returns>
    public static int Clear(IEnumerable<Infobase> infobases, OneCCacheKind kind)
    {
        if (infobases is null || kind == OneCCacheKind.None)
            return 0;

        var removed = 0;
        foreach (var infobase in infobases)
        {
            if (infobase is null)
                continue;
            removed += ClearSingle(infobase, kind);
        }

        return removed;
    }

    /// <summary>
    /// Очищает кеш 1С указанного типа для конкретной информационной базы.
    /// Каталоги кеша ищутся по карте IdConnStrMap из 1cv8u.pfl (имя каталога — собственный
    /// GUID платформы), а также по имени клиент-серверного каталога Srvr__…__Ref__…__,
    /// ID базы и имени базы. Удаляются только реально существующие и действительно удалённые
    /// каталоги.
    /// </summary>
    private static int ClearSingle(Infobase infobase, OneCCacheKind kind)
    {
        var removed = 0;
        foreach (var dir in EnumerateCacheDirectories(infobase, kind).Distinct())
        {
            if (TryDeleteDirectory(dir))
                removed++;
        }

        return removed;
    }

    /// <summary>
    /// Определяет имя каталога кеша базы по старым правилам (используется как запасной
    /// вариант, если карту IdConnStrMap прочитать не удалось).
    /// Для клиент-серверной базы — имя базы на сервере, для файловой — имя файла без расширения.
    /// </summary>
    private static string GetCacheName(Infobase infobase)
    {
        var conn = infobase.Connection;
        return conn.Type switch
        {
            ConnectionType.File => Path.GetFileNameWithoutExtension(conn.FilePath),
            _ => conn.DatabaseName
        };
    }

    /// <summary>
    /// Запись карты IdConnStrMap: строка соединения, разобранная в настройки, и GUID каталога кеша.
    /// </summary>
    private sealed class IdConnStrEntry
    {
        public required ConnectionSettings Settings { get; init; }
        public required string CacheGuid { get; init; }
    }

    // Кэш разобранной карты IdConnStrMap: повторно файл 1cv8u.pfl читается, только если он
    // изменился. Доступ синхронизируется — чтение может выполняться из фоновых потоков.
    private static readonly object PflLock = new();
    private static string? _pflCachedPath;
    private static DateTime _pflCachedMtimeUtc;
    private static IReadOnlyList<IdConnStrEntry>? _pflCachedEntries;

    // Подмена карты IdConnStrMap в тестах (issue #209): реальный файл 1cv8u.pfl на машине
    // тестов может отсутствовать или быть недоступным. s_mapOverrideActive = true —
    // использовать подмену; s_mapOverrideEntries = null моделирует нечитаемую карту.
    // В проде подмена не устанавливается — поведение не меняется.
    private static bool s_mapOverrideActive;
    private static IReadOnlyList<IdConnStrEntry>? s_mapOverrideEntries;

    /// <summary>
    /// Возвращает путь к файлу карты IdConnStrMap (1cv8u.pfl) в корне пользовательского кеша,
    /// если файл существует, иначе null.
    /// </summary>
    private static string? GetPflPath()
    {
#if LINUX
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home))
        {
            foreach (var rel in new[] { ".1cv8/1C/1cv8/1cv8u.pfl", ".1cv8/1cv8/1cv8u.pfl" })
            {
                var p = Path.Combine(home, rel);
                if (File.Exists(p))
                    return p;
            }
        }
#else
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrEmpty(appData))
        {
            var p = Path.Combine(appData, "1C", "1cv8", "1cv8u.pfl");
            if (File.Exists(p))
                return p;
        }
#endif
        return null;
    }

    /// <summary>
    /// Читает и разбирает карту IdConnStrMap из файла 1cv8u.pfl. Карта содержит пары
    /// «строка соединения → GUID каталога кеша». Результат кэшируется до изменения файла.
    /// </summary>
    private static IReadOnlyList<IdConnStrEntry>? LoadIdConnStrMap()
    {
        lock (PflLock)
        {
            // Тестовая подмена карты (issue #209): в проде флаг не устанавливается.
            if (s_mapOverrideActive)
                return s_mapOverrideEntries;

            var path = GetPflPath();
            if (path is null)
                return null;

            try
            {
                var mtime = File.GetLastWriteTimeUtc(path);
                if (_pflCachedPath == path && _pflCachedMtimeUtc == mtime && _pflCachedEntries is not null)
                    return _pflCachedEntries;
            }
            catch
            {
                return null;
            }

            List<IdConnStrEntry>? entries = null;
            try
            {
                // ReadAllText автоматически распознаёт BOM и декодирует UTF-8.
                var text = File.ReadAllText(path);

                // Пары «{"S","<строка соединения>"},{"S","<GUID>"}». Кавычки внутри
                // строки соединения удвоены (""), их нужно развернуть обратно в одну.
                const string pattern =
                    @"\{\s*""S""\s*,\s*""(?<conn>(?:[^""]|"""")*)""\s*\}\s*,\s*" +
                    @"\{\s*""S""\s*,\s*""(?<guid>[0-9A-Fa-f\-]{36})""\s*\}";
                var options = RegexOptions.IgnoreCase | RegexOptions.Singleline;

                foreach (Match m in Regex.Matches(text, pattern, options))
                {
                    var connRaw = m.Groups["conn"].Value.Replace("\"\"", "\"");
                    var settings = ConnectionSettings.ParseConnectionString(connRaw);
                    if (settings is null || string.IsNullOrWhiteSpace(m.Groups["guid"].Value))
                        continue;

                    (entries ??= new List<IdConnStrEntry>()).Add(new IdConnStrEntry
                    {
                        Settings = settings,
                        CacheGuid = m.Groups["guid"].Value
                    });
                }
            }
            catch
            {
                entries = null;
            }

            if (entries is not null)
            {
                try { _pflCachedMtimeUtc = File.GetLastWriteTimeUtc(path); } catch { _pflCachedMtimeUtc = DateTime.MinValue; }
                _pflCachedPath = path;
                _pflCachedEntries = entries;
            }
            return entries;
        }
    }

    /// <summary>
    /// Подменяет карту IdConnStrMap в тестах (issue #209). Задаёт разобранные пары
    /// «строка соединения → GUID каталога кэша»; <c>null</c> моделирует нечитаемую карту
    /// (как если бы файл 1cv8u.pfl отсутствовал). Строки, которые не разбираются, и пары
    /// с пустым GUID отбрасываются. Вызывать только из тестов; в проде поведение не меняется.
    /// </summary>
    internal static void SetIdConnStrMapForTests(
        IEnumerable<(string ConnectionString, string CacheGuid)>? entries)
    {
        List<IdConnStrEntry>? parsed = null;
        if (entries is not null)
        {
            parsed = new List<IdConnStrEntry>();
            foreach (var (connStr, guid) in entries)
            {
                if (string.IsNullOrWhiteSpace(guid))
                    continue;
                var settings = ConnectionSettings.ParseConnectionString(connStr);
                if (settings is null)
                    continue;
                parsed.Add(new IdConnStrEntry { Settings = settings, CacheGuid = guid });
            }
        }

        lock (PflLock)
        {
            s_mapOverrideActive = true;
            s_mapOverrideEntries = parsed;
        }
    }

    /// <summary>Сбрасывает тестовую подмену карты IdConnStrMap (issue #209).</summary>
    internal static void ResetIdConnStrMapForTests()
    {
        lock (PflLock)
        {
            s_mapOverrideActive = false;
            s_mapOverrideEntries = null;
        }
    }

    /// <summary>
    /// Проверяет, соответствует ли запись карты IdConnStrMap информационной базе.
    /// Хост сравнивается без учёта порта (одна база встречается в карте и с портом,
    /// и без него), имя базы — без учёта регистра.
    /// </summary>
    private static bool MatchesBase(IdConnStrEntry entry, Infobase infobase)
    {
        var conn = infobase.Connection;
        switch (entry.Settings.Type)
        {
            case ConnectionType.File:
                if (conn.Type != ConnectionType.File)
                    return false;
                return string.Equals(
                    NormalizePathForCompare(entry.Settings.FilePath),
                    NormalizePathForCompare(conn.FilePath),
                    StringComparison.OrdinalIgnoreCase);

            case ConnectionType.WebServer:
                if (conn.Type != ConnectionType.WebServer)
                    return false;
                return string.Equals(
                    (entry.Settings.WebUrl ?? string.Empty).Trim(),
                    (conn.WebUrl ?? string.Empty).Trim(),
                    StringComparison.OrdinalIgnoreCase);

            default: // ClientServer
                if (conn.Type != ConnectionType.ClientServer)
                    return false;
                if (!string.Equals(
                        (entry.Settings.DatabaseName ?? string.Empty).Trim(),
                        (conn.DatabaseName ?? string.Empty).Trim(),
                        StringComparison.OrdinalIgnoreCase))
                    return false;
                // Хост сравниваем без учёта порта с обеих сторон: платформа в 1cv8u.pfl
                // хранит одну и ту же базу и как «host», и как «host:port», а в настройках
                // приложения порт может быть как вынесен в отдельное поле, так и вписан
                // прямо в имя сервера (issue #178).
                return string.Equals(
                    NormalizeHost(entry.Settings.Server),
                    NormalizeHost(conn.Server),
                    StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Приводит имя хоста к единому виду без учёта порта: «host», «host:1541»,
    /// «[2001:db8::1]:1541» → «host» / «2001:db8::1» соответственно. Пустое значение
    /// возвращается как есть.
    /// </summary>
    private static string NormalizeHost(string? server)
    {
        var temp = new ConnectionSettings();
        ConnectionSettings.ParseServerAndPort(server, temp);
        return (temp.Server ?? string.Empty).Trim();
    }

    /// <summary>
    /// Проверяет, принадлежит ли запись карты какой-либо из текущих баз. Кроме точного
    /// <see cref="MatchesBase"/> клиент-серверная база засчитывается и при совпадении
    /// одного имени базы: одна и та же база попадает в карту столько раз, сколькими
    /// написаниями хоста к ней подключались (localhost, короткое имя, FQDN, имя с портом),
    /// и её кеш не должен становиться «остатком» из-за написания, которого нет в списке.
    /// </summary>
    private static bool BelongsToAnyBase(IdConnStrEntry entry, IReadOnlyList<Infobase> bases)
    {
        foreach (var ib in bases)
        {
            if (MatchesBase(entry, ib))
                return true;

            if (entry.Settings.Type == ConnectionType.ClientServer
                && ib.Connection.Type == ConnectionType.ClientServer
                && !string.IsNullOrWhiteSpace(entry.Settings.DatabaseName)
                && string.Equals(
                    entry.Settings.DatabaseName.Trim(),
                    (ib.Connection.DatabaseName ?? string.Empty).Trim(),
                    StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Приводит путь к единому виду для сравнения: прямой слэш, без завершающего слэша.
    /// </summary>
    private static string NormalizePathForCompare(string path)
    {
        var s = (path ?? string.Empty).Trim();
        if (s.Length == 0)
            return s;
        s = s.Replace('\\', '/');
        while (s.EndsWith('/'))
            s = s.Substring(0, s.Length - 1);
        return s;
    }

    /// <summary>
    /// Возвращает GUID каталогов кеша, которые платформа сопоставила строке соединения базы.
    /// </summary>
    private static IEnumerable<string> GetGuidCacheNames(Infobase infobase)
    {
        var map = LoadIdConnStrMap();
        if (map is null)
            yield break;
        foreach (var entry in map)
        {
            if (MatchesBase(entry, infobase))
                yield return entry.CacheGuid;
        }
    }

    /// <summary>
    /// Возвращает имя клиент-серверного каталога кеша вида Srvr__<сервер>__Ref__<база>__
    /// (для сервера с портом и без — два варианта имени) или пустую строку для не
    /// клиент-серверной базы.
    /// </summary>
    private static IEnumerable<string> GetClientServerDirNames(Infobase infobase)
    {
        var conn = infobase.Connection;
        if (conn.Type != ConnectionType.ClientServer)
            yield break;

        var db = SanitizeDirPart(conn.DatabaseName);
        if (string.IsNullOrWhiteSpace(db))
        {
            // Issue #109а: у клиент-серверной базы может быть пустое имя БД (строка
            // соединения без Ref=). Раньше имя каталога вообще не строилось и кэш
            // такой базы не находился; платформа в этом случае называет каталог по
            // имени базы из списка — пробуем его как запасной вариант.
            db = SanitizeDirPart(infobase.Name);
            if (string.IsNullOrWhiteSpace(db))
                yield break;
        }

        var server = SanitizeDirPart(conn.Server);
        if (!string.IsNullOrWhiteSpace(server))
            yield return $"Srvr__{server}__Ref__{db}__";

        var serverWithPort = SanitizeDirPart(conn.GetServerWithPort());
        if (!string.IsNullOrWhiteSpace(serverWithPort) &&
            !string.Equals(serverWithPort, server, StringComparison.OrdinalIgnoreCase))
            yield return $"Srvr__{serverWithPort}__Ref__{db}__";
    }

    /// <summary>
    /// Заменяет символы, недопустимые в имени каталога, на подчёркивание (как делает платформа).
    /// </summary>
    private static string SanitizeDirPart(string value)
    {
        if (string.IsNullOrEmpty(value))
            return value ?? string.Empty;

        var sb = new StringBuilder(value.Length);
        foreach (var c in value)
            sb.Append(IsInvalidDirChar(c) ? '_' : c);
        return sb.ToString();
    }

    private static bool IsInvalidDirChar(char c) =>
        c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' ||
        c == '"' || c == '<' || c == '>' || c == '|';

    /// <summary>
    /// Собирает множество имён каталогов кеша, соответствующих информационной базе:
    /// GUID из карты IdConnStrMap, клиент-серверное имя Srvr__…__Ref__…__, ID базы и имя базы.
    /// </summary>
    private static IEnumerable<string> GetCacheNames(Infobase infobase)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var g in GetGuidCacheNames(infobase))
            set.Add(g);

        foreach (var cs in GetClientServerDirNames(infobase))
            set.Add(cs);

        // Запасные варианты: если карту не удалось прочитать, а также для баз,
        // чьи каталоги называются по ID или по имени (созданные вручную).
        if (!string.IsNullOrWhiteSpace(infobase.Id))
            set.Add(infobase.Id);

        var legacy = GetCacheName(infobase);
        if (!string.IsNullOrWhiteSpace(legacy))
            set.Add(legacy);

        return set;
    }

    /// <summary>
    /// Собирает множество «защищённых» имён каталогов кеша — имён, соответствующих текущим
    /// информационным базам (GUID из карты IdConnStrMap, имена Srvr__…__Ref__…__,
    /// ID и имена баз). Каталоги с такими именами не считаются «остатками» от удалённых
    /// баз и не подлежат автоматической очистке.
    /// </summary>
    private static HashSet<string> BuildProtectedNames(IEnumerable<Infobase> allBases)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (allBases is null)
            return set;

        foreach (var ib in allBases)
        {
            if (ib is null)
                continue;
            foreach (var name in GetCacheNames(ib))
                set.Add(name);
        }

        return set;
    }

    /// <summary>
    /// Определяет, является ли имя каталога именем версии платформы (например, «8.3.24.1234»).
    /// Каталоги версий не являются каталогами кеша отдельных баз — внутри них хранятся кеши.
    /// </summary>
    private static bool IsVersionDirName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        foreach (var c in name)
        {
            if (!char.IsDigit(c) && c != '.' && c != '-')
                return false;
        }
        return true;
    }

    /// <summary>
    /// Определяет, является ли имя каталога именем кеша информационной базы, названного
    /// собственным GUID платформы. Служебные каталоги платформы (conf, logs, ExtCompT, STT,
    /// tmplts, distr) названы словами, под правило не подходят и остатками не считаются.
    /// Клиент-серверные каталоги <c>Srvr__…__Ref__…__</c> распознаёт
    /// <see cref="IsClientServerCacheDirName"/> (issue #209).
    /// </summary>
    private static bool IsBaseCacheDirName(string name)
        => !string.IsNullOrWhiteSpace(name) && Guid.TryParseExact(name, "D", out _);

    // Строгий шаблон клиент-серверного каталога кэша платформы: Srvr__<сервер>__Ref__<база>__.
    // Повторяет выход GetClientServerDirNames (регистронезависимо); «сырой» StartsWith("Srvr__")
    // намеренно не используется, чтобы случайные каталоги не попадали в остатки.
    private static readonly Regex s_clientServerCacheDirRegex =
        new(@"^Srvr__.+__Ref__.*__$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Определяет, является ли имя каталога именем клиент-серверного каталога кэша платформы
    /// <c>Srvr__<сервер>__Ref__<база>__</c>. Шаблон повторяет выход
    /// <see cref="GetClientServerDirNames"/>, поэтому защита живых баз по именам
    /// <see cref="BuildProtectedNames"/> продолжает работать.
    /// </summary>
    private static bool IsClientServerCacheDirName(string name)
        => !string.IsNullOrWhiteSpace(name) && s_clientServerCacheDirRegex.IsMatch(name);

    /// <summary>
    /// Единый предикат «имя похоже на каталог кэша платформы» (issue #209): «голый» GUID
    /// формата <c>D</c> либо клиент-серверный каталог <c>Srvr__…__Ref__…__</c>. Используется
    /// детектором остатков вместо GUID-only, чтобы устранить асимметрию с поиском живых баз.
    /// </summary>
    private static bool IsPlatformCacheDirName(string name)
        => IsBaseCacheDirName(name) || IsClientServerCacheDirName(name);

    /// <summary>
    /// Определяет, является ли имя каталога временным именем удаления (<c><имя>.deleting_<guid></c>).
    /// Такие каталоги — остатки прерванного удаления; их не нужно ни считать остатками
    /// от удалённых баз, ни переименовывать повторно (иначе имя растёт на 41 символ за раз).
    /// </summary>
    private static bool IsDeletingName(string name) =>
        name is not null && name.Contains(".deleting_", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Перечисляет каталоги кеша, не принадлежащие ни одной текущей информационной базе.
    /// Это «остатки» от удалённых из списка или созданных вне приложения баз: каталоги,
    /// имя которых не совпадает ни с одним «защищённым» именем (см. <see cref="BuildProtectedNames"/>)
    /// и которые при этом похожи на каталог кэша платформы (см. <see cref="IsPlatformCacheDirName"/>):
    /// «голый» GUID или клиент-серверное имя <c>Srvr__…__Ref__…__</c> (issue #209). Каталоги
    /// версий платформы (например, «8.3.24.1234») не удаляются — они анализируются, и удаляются
    /// только их вложенные каталоги-кеши (рекурсивно, с ограничением глубины). Временные
    /// каталоги *.deleting_* чистятся как следы оборванного удаления (issue #178).
    /// <para>
    /// При нечитаемой карте IdConnStrMap поиск не отключается: <c>Srvr__…__Ref__…__</c> и
    /// *.deleting_* распознаются по имени, а «голые» GUID учитываются только при доступной
    /// карте (без неё нельзя отличить кэш живой базы от остатка). В корне профиля
    /// (~/.1cv8/1C/1cv8) остатки ищутся отдельно (см. <see cref="EnumerateProfileRootOrphans"/>).
    /// </para>
    /// </summary>
    private static IEnumerable<string> EnumerateOrphanDirectories(OneCCacheKind kind, IEnumerable<Infobase> allBases, Action<string>? unverified = null)
    {
        var protectedNames = BuildProtectedNames(allBases);
        var mapGuids = GetMapCacheGuids();

        // Issue #209: карта IdConnStrMap больше не отключает поиск остатков целиком.
        // Без неё нельзя защитить GUID-имена живых баз, поэтому «голые» GUID считаются
        // остатками только при mapAvailable; имена Srvr__…__Ref__…__ и *.deleting_*
        // распознаются по имени (их защита — protectedNames, карта не нужна).
        var map = LoadIdConnStrMap();
        var mapAvailable = map is not null;

        // Каталоги, которые карта сопоставила базам из списка: они не остатки, даже если
        // написание хоста в карте и в списке разное.
        var bases = (allBases ?? Enumerable.Empty<Infobase>()).Where(b => b is not null).ToList();
        var mappedToBase = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (mapAvailable)
        {
            foreach (var entry in map!)
            {
                if (BelongsToAnyBase(entry, bases))
                    mappedToBase.Add(entry.CacheGuid);
            }
        }

        foreach (var root in GetCacheRoots(kind, forOrphanScan: true))
        {
            if (!Directory.Exists(root))
                continue;

            // Корень профиля 1С (~/.1cv8/1C/1cv8 на Linux) рядом с кешем баз содержит
            // служебные каталоги платформы, поэтому «остатком» здесь считается только
            // каталог, который есть в карте IdConnStrMap и строка соединения которого
            // не соответствует ни одной текущей базе (issue #178). Клиент-серверные
            // каталоги Srvr__…__Ref__…__ разбираются по имени; *.deleting_* чистятся
            // как следы оборванного удаления.
            if (IsLinuxProfileCacheRoot(root))
            {
                foreach (var dir in EnumerateProfileRootOrphans(root, protectedNames, mapGuids))
                    yield return dir;
                continue;
            }

            foreach (var dir in EnumerateOrphanCacheDirsUnder(
                         root, CacheDirScanDepth, protectedNames, mappedToBase, mapAvailable, unverified))
                yield return dir;
        }
    }

    /// <summary>
    /// Обход поддерева кэша под <paramref name="dir"/> в поиске «остатков» (issue #209):
    /// каталоги версий платформы обходятся рекурсивно (с ограничением <paramref name="depth"/>),
    /// остатком считается каталог с именем <c>Srvr__…__Ref__…__</c> либо «голым» GUID
    /// (GUID — только при доступной карте IdConnStrMap, <paramref name="mapAvailable"/>), не
    /// совпавший с «защищёнными» именами живых баз. Каталоги *.deleting_* чистятся как следы
    /// оборванного удаления (issue #178).
    /// </summary>
    private static IEnumerable<string> EnumerateOrphanCacheDirsUnder(
        string dir,
        int depth,
        HashSet<string> protectedNames,
        HashSet<string> mappedToBase,
        bool mapAvailable, Action<string>? unverified)
    {
        string[] subDirs;
        try { subDirs = Directory.GetDirectories(dir); }
        catch { yield break; }

        foreach (var sub in subDirs)
        {
            var name = Path.GetFileName(sub);

            if (IsDeletingName(name))
            {
                // След оборванного удаления — находим и чистим (issue #178).
                yield return sub;
                continue;
            }

            // Каталог-«кандидат» в остатки: клиент-серверное имя Srvr__…__Ref__…__ либо
            // «голый» GUID (GUID — только при доступной карте). Проверка кандидата идёт
            // РАНЬШЕ проверки каталога версии: GUID-имена, состоящие только из цифр и
            // дефисов, формально подходят под правило версии (issue #209).
            if (!mapAvailable && IsBaseCacheDirName(name))
            {
                if (!protectedNames.Contains(name) && !IsReparsePoint(sub))
                    unverified?.Invoke(sub);
                continue;
            }

            var isCandidate = IsClientServerCacheDirName(name) || IsBaseCacheDirName(name);
            if (isCandidate)
            {
                // Живой каталог базы (совпал с защищённым именем) остатком не считается.
                if (!protectedNames.Contains(name) && !mappedToBase.Contains(name))
                    yield return sub;
                continue;
            }

            if (IsVersionDirName(name) && depth > 0)
            {
                // Каталог версии: внутри лежат кеши баз и, возможно, вложенные версии.
                foreach (var nested in EnumerateOrphanCacheDirsUnder(
                             sub, depth - 1, protectedNames, mappedToBase, mapAvailable, unverified))
                    yield return nested;
            }
        }
    }

    /// <summary>
    /// Проверяет, является ли путь корнем профиля 1С (~/.1cv8/1C/1cv8 на Linux), где
    /// рядом с кешем баз лежат служебные каталоги платформы. Для такого корня поиск
    /// остатков ведётся по карте IdConnStrMap, а не по жёсткому списку исключений.
    /// </summary>
    private static bool IsLinuxProfileCacheRoot(string path)
    {
#if LINUX
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home))
            return false;
        return string.Equals(
            NormalizePathForCompare(path),
            NormalizePathForCompare(Path.Combine(home, ".1cv8", "1C", "1cv8")),
            StringComparison.OrdinalIgnoreCase);
#else
        return false;
#endif
    }

    /// <summary>
    /// Возвращает множество GUID каталогов кеша из карты IdConnStrMap (1cv8u.pfl).
    /// Пустое, если карту прочитать не удалось.
    /// </summary>
    private static HashSet<string> GetMapCacheGuids()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var map = LoadIdConnStrMap();
        if (map is null)
            return set;
        foreach (var entry in map)
            set.Add(entry.CacheGuid);
        return set;
    }

    /// <summary>
    /// Перечисляет «остатки» кеша в корне профиля 1С (~/.1cv8/1C/1cv8 на Linux).
    /// Остатком считается каталог из карты IdConnStrMap, строка соединения которого не
    /// соответствует ни одной текущей базе (GUID нет в защищённых), либо клиент-серверный
    /// каталог Srvr__…__Ref__…__ без совпадения по имени. Служебные каталоги платформы
    /// (conf, logs, ExtCompT, STT, standalone-server и т. п.) в карте не значатся и под
    /// очистку не попадают. Каталоги *.deleting_* чистятся как следы оборванного удаления.
    /// </summary>
    private static IEnumerable<string> EnumerateProfileRootOrphans(
        string root, HashSet<string> protectedNames, HashSet<string> mapGuids)
    {
        if (!Directory.Exists(root))
            yield break;

        string[] dirs;
        try { dirs = Directory.GetDirectories(root); }
        catch { yield break; }

        foreach (var dir in dirs)
        {
            var name = Path.GetFileName(dir);

            if (IsDeletingName(name))
            {
                yield return dir;
                continue;
            }

            if (IsVersionDirName(name))
            {
                foreach (var child in EnumerateProfileRootOrphans(dir, protectedNames, mapGuids))
                    yield return child;
                continue;
            }

            // Issue #209: клиент-серверное имя распознаётся строгим предикатом
            // (Srvr__…__Ref__…__), а не «сырым» StartsWith — единая семантика с Windows-веткой.
            var orphan = !protectedNames.Contains(name)
                         && (mapGuids.Contains(name) || IsClientServerCacheDirName(name));
            if (orphan)
                yield return dir;
        }
    }

    /// <summary>
    /// Вычисляет суммарный размер «остатков» кеша от удалённых баз — каталогов кеша,
    /// не принадлежащих ни одной текущей информационной базе.
    /// </summary>
    /// <param name="kind">Тип кеша (программный и/или пользовательский).</param>
    /// <param name="allBases">Все текущие информационные базы (для определения «защищённых» имён).</param>
    /// <returns>Суммарный размер в байтах.</returns>
    public static long GetOrphanSize(OneCCacheKind kind, IEnumerable<Infobase> allBases)
    {
        long total = 0;
        foreach (var dir in EnumerateOrphanDirectories(kind, allBases))
            total += GetDirectorySize(dir);
        return total;
    }

    // Каталоги без карты удаляются только при отдельном выборе пользователя.
    internal static int ClearLostBases(OneCCacheKind kind, IEnumerable<Infobase> bases)
    {
        if (kind == OneCCacheKind.None) return 0;
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var _ in EnumerateOrphanDirectories(kind, bases, path => candidates.Add(path))) { }
        return candidates.Count(path => !IsReparsePoint(path) && TryDeleteDirectory(path));
    }

    internal static (long Confirmed, long Unknown) GetOrphanSummary(OneCCacheKind kind, IEnumerable<Infobase> bases)
    {
        long unknown = 0;
        var confirmed = EnumerateOrphanDirectories(kind, bases, path => unknown += GetDirectorySize(path))
            .Sum(path => GetDirectorySize(path));
        return (confirmed, unknown);
    }
    /// <summary>
    /// Удаляет «остатки» кеша от удалённых баз — каталоги кеша, не принадлежащие ни одной
    /// текущей информационной базе.
    /// </summary>
    /// <param name="kind">Тип кеша (программный и/или пользовательский).</param>
    /// <param name="allBases">Все текущие информационные базы (для определения «защищённых» имён).</param>
    /// <returns>Количество фактически удалённых каталогов кеша.</returns>
    public static int ClearOrphans(OneCCacheKind kind, IEnumerable<Infobase> allBases)
    {
        if (kind == OneCCacheKind.None)
            return 0;

        var removed = 0;
        foreach (var dir in EnumerateOrphanDirectories(kind, allBases))
        {
            if (TryDeleteDirectory(dir))
                removed++;
        }

        return removed;
    }

    /// <summary>
    /// Вычисляет честный общий объём кэша указанного типа (issue #109а): сумму ВСЕХ
    /// каталогов в корнях кэша — включая каталоги, не сопоставленные ни одной базе
    /// (нестандартные имена, «осиротевший» кэш, кэши версий), и служебные файлы платформы.
    /// <para>
    /// Используется для строк «общий объём» в окне очистки кэша: прежний расчёт
    /// <see cref="GetSize(OneCCacheKind, IEnumerable{Infobase})"/> суммировал только
    /// каталоги, найденные по именам текущих баз, из-за чего окно показывало «15 МБ»
    /// при фактических 15 ГБ. Размер по базам считается отдельно (см. перегрузки
    /// <see cref="GetSize"/>).
    /// </para>
    /// Корни дедуплицируются канонизацией путей: junction/symlink-дубликаты корней
    /// (в т. ч. перенесённый на другой диск кэш, issue #109б) считаются один раз.
    /// </summary>
    /// <param name="kind">Тип кеша (программный и/или пользовательский).</param>
    /// <returns>Суммарный размер в байтах.</returns>
    public static long GetRootTotalSize(OneCCacheKind kind)
    {
        if (kind == OneCCacheKind.None)
            return 0;

        long total = 0;
        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rootsToScan = new List<string>();
        foreach (var root in GetCacheRoots(kind))
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;

            string trimmed;
            try { trimmed = root.Trim(); }
            catch { continue; }

            // Проверка существования не должна ронять расчёт объёма: недоступный
            // сетевой диск или «битая» ссылка просто не участвуют в итоге.
            if (!SafeDirectoryExists(trimmed))
                continue;

            // Два корня, ведущие в один каталог (например, junction и его цель),
            // дают один и тот же канонический путь — считаем только первый.
            if (!seenRoots.Add(ResolveCanonicalPath(trimmed)))
                continue;

            rootsToScan.Add(trimmed);
        }

        if (rootsToScan.Count == 0)
        {
            Log.Info(LogCategory.Cache, $"CACHE root total kind={kind}: корней для сканирования нет");
            return 0;
        }

        // Issue #109 (v1.0.1.55): корни сканируются параллельно — при перенесённом
        // на другой диск кэше полный обход одного корня может занимать минуты, и
        // последовательный обход нескольких корней растягивал расчёт ещё сильнее.
        // Свежее множество visited на корень: рекурсия внутри корня защищена своим
        // набором (циклы через ссылки внутри цели перенесённого кэша).
        var rootTotals = new long[rootsToScan.Count];
        if (rootsToScan.Count == 1)
        {
            rootTotals[0] = GetDirectorySize(rootsToScan[0], new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }
        else
        {
            var options = new ParallelOptions
            {
                // Узкое место — диск, а не CPU: больше четырёх корней одновременно
                // не ускоряет обход и лишь увеличивает нагрузку на накопитель.
                MaxDegreeOfParallelism = Math.Min(rootsToScan.Count, 4)
            };
            Parallel.For(0, rootsToScan.Count, options, i =>
                rootTotals[i] = GetDirectorySize(rootsToScan[i], new HashSet<string>(StringComparer.OrdinalIgnoreCase)));
        }

        // Issue #109: диагностика CM_CACHE — по diagnostics-ZIP видно, какие корни
        // сканировались и сколько байт дал каждый (в т. ч. серверный кэш из реестра).
        for (var i = 0; i < rootsToScan.Count; i++)
        {
            total += rootTotals[i];
            Log.Info(LogCategory.Cache,
                $"CACHE root total kind={kind}: корень «{rootsToScan[i]}» = {rootTotals[i]} байт");
        }

        Log.Info(LogCategory.Cache,
            $"CACHE root total kind={kind}: корней={rootsToScan.Count}, всего={total} байт");

        return total;
    }

    /// <summary>
    /// Проверяет существование каталога, не выпуская наружу исключения файловой системы
    /// (недоступный сетевой диск, «битая» ссылка, удалённый на лету каталог).
    /// </summary>
    private static bool SafeDirectoryExists(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Вычисляет суммарный размер кеша указанного типа (программного и/или пользовательского)
    /// по каталогам, принадлежащим текущим информационным базам. Служебные файлы платформы
    /// в корнях кеша (helpsynt.dat, логи и т. п.) не учитываются.
    /// </summary>
    /// <param name="kind">Тип кеша (программный и/или пользовательский).</param>
    /// <param name="infobases">Все текущие информационные базы.</param>
    /// <returns>Суммарный размер в байтах.</returns>
    public static long GetSize(OneCCacheKind kind, IEnumerable<Infobase> infobases)
    {
        if (kind == OneCCacheKind.None || infobases is null)
            return 0;

        long total = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ib in infobases)
        {
            if (ib is null)
                continue;
            foreach (var dir in EnumerateCacheDirectories(ib, kind))
            {
                if (seen.Add(dir))
                    total += GetDirectorySize(dir);
            }
        }

        return total;
    }

    /// <summary>
    /// Вычисляет суммарный размер кеша указанного типа для одной информационной базы.
    /// Учитываются только реально существующие каталоги кеша этой базы.
    /// </summary>
    /// <param name="infobase">Информационная база, для которой вычисляется размер кеша.</param>
    /// <param name="kind">Тип кеша (программный и/или пользовательский).</param>
    /// <returns>Суммарный размер кеша базы в байтах.</returns>
    public static long GetSize(Infobase infobase, OneCCacheKind kind)
    {
        if (infobase is null || kind == OneCCacheKind.None)
            return 0;

        long total = 0;
        var dirs = EnumerateCacheDirectories(infobase, kind).Distinct().ToList();
        // Диагностика «нулей» (issue #109): при включённой категории CM_CACHE журнал
        // показывает, какие корни проверялись и сколько каталогов кеша найдено —
        // чтобы по diagnostics-ZIP сразу было видно, где искали и почему 0.
        Log.Info(LogCategory.Cache,
            $"CACHE size «{infobase.Name}» kind={kind}: найдено каталогов={dirs.Count}, " +
            $"корни=[{string.Join("; ", GetCacheRoots(kind))}]");
        foreach (var dir in dirs)
            total += GetDirectorySize(dir);

        return total;
    }

    /// <summary>
    /// Перечисляет реально существующие каталоги кеша указанной информационной базы
    /// для заданного типа кеша. Имена каталогов берутся из карты IdConnStrMap (GUID
    /// платформы), клиент-серверных имён Srvr__…__Ref__…__, а также ID и имени базы.
    /// Каталоги ищутся и непосредственно в корне кеша, и в подкаталогах версий
    /// (1cv8\<версия>\<имя>) — включая вложенные каталоги версий глубже одного уровня
    /// (issue #109а: обход поддерева версий рекурсивно).
    /// </summary>
    internal static IEnumerable<string> EnumerateCacheDirectories(Infobase infobase, OneCCacheKind kind)
    {
        var names = GetCacheNames(infobase).ToList();
        if (names.Count == 0)
            yield break;

        foreach (var root in GetCacheRoots(kind))
        {
            if (!Directory.Exists(root))
                continue;

            foreach (var dir in EnumerateCacheDirsUnder(root, names, CacheDirScanDepth))
                yield return dir;
        }
    }

    /// <summary>
    /// Глубина рекурсивного обхода поддерева версий при поиске каталогов кеша
    /// (1cv8\<версия>\<имя>; вложенные версии 1cv8\<версия>\<версия-подкаталог>\<имя>
    /// и глубже — issue #109а). Ограничение защищает от бесконечной рекурсии по циклам
    /// ссылок: реальная раскладка кеша 1С не превышает трёх-четырёх уровней.
    /// </summary>
    private const int CacheDirScanDepth = 4;

    /// <summary>
    /// Обход поддерева кеша под <paramref name="root"/>: прямые каталоги с именами из
    /// <paramref name="names"/> считаются каталогами кеша, каталоги версий (имя — версия
    /// платформы) обходятся рекурсивно, остальное игнорируется. Внутренняя раскладка
    /// srvinfo серверного агента намеренно не «угадывается»: серверные корни
    /// добавляются в <see cref="GetCacheRoots"/>, а поиск идёт по уже известным именам
    /// каталогов кеша (Srvr__…__Ref__…__, GUID, имя базы) — issue #109.
    /// </summary>
    private static IEnumerable<string> EnumerateCacheDirsUnder(string root, List<string> names, int depth)
    {
        string[] subDirs;
        try { subDirs = Directory.GetDirectories(root); }
        catch { yield break; }

        foreach (var sub in subDirs)
        {
            var name = Path.GetFileName(sub);

            // Сначала проверяем совпадение с именами каталогов кеша: GUID-имена каталогов
            // баз состоят только из цифр и дефисов и формально подходят под правило
            // IsVersionDirName — проверка версии до совпадения имён сделала бы каталоги
            // баз в корне ненайденными (регресс старого теста issue #109/#110).
            foreach (var n in names)
            {
                if (string.Equals(name, n, StringComparison.OrdinalIgnoreCase))
                    yield return sub;
            }

            if (!IsVersionDirName(name))
                continue;

            // Каталог версии: внутри него лежат кеши баз (и, возможно, вложенные версии).
            if (depth > 0)
            {
                foreach (var nested in EnumerateCacheDirsUnder(sub, names, depth - 1))
                    yield return nested;
            }
        }
    }

    /// <summary>
    /// Рекурсивно вычисляет суммарный размер всех файлов в каталоге (в байтах).
    /// Ошибки доступа к отдельным файлам игнорируются.
    /// <para>
    /// Рекурсия выполняется вручную, а не через <c>SearchOption.AllDirectories</c>:
    /// встроенная рекурсия .NET не заходит в reparse points (junction/symlink), из-за
    /// чего размер кэша, перенесённого на другой диск ссылкой (issue #109), считался
    /// нулевым. Здесь ссылки обходятся по их цели; защита от циклов — множество
    /// уже посещённых полных путей.
    /// </para>
    /// </summary>
    /// <remarks>internal (не private): юнит-тесты junction/symlink (issue #109) в Workspace1C.Tests.</remarks>
    internal static long GetDirectorySize(string path)
        => GetDirectorySize(path, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    private static long GetDirectorySize(string path, HashSet<string> visited)
    {
        long total = 0;
        try
        {
            if (!visited.Add(ResolveCanonicalPath(path)))
                return 0;

            // Issue #109 (v1.0.1.55): EnumerateFiles/EnumerateDirectories DirectoryInfo
            // возвращают FileInfo/DirectoryInfo с данными, уже собранными при перечислении,
            // — без повторного обращения к диску на каждый файл, как было с
            // new FileInfo(path). На больших кэшах (сотни тысяч файлов) это кратно
            // ускоряет расчёт «честного» общего объёма.
            var dirInfo = new DirectoryInfo(path);

            // Issue #109: «битая» ссылка (цель удалена/недоступна) не обходится —
            // иначе каждое обращение к ней даёт исключение на ровном месте.
            if (IsBrokenDirectoryLink(dirInfo))
                return 0;

            // Перечисление ведётся через безопасные обёртки: ошибка на отдельной записи
            // (файл исчез, нет прав, обрыв сетевого диска) не отменяет подсчёт остальных
            // файлов каталога — на больших кэшах это иначе давало заметно заниженный объём.
            foreach (var file in EnumerateFilesSafe(dirInfo))
            {
                try
                {
                    total += file.Length;
                }
                catch
                {
                    // Игнорируем недоступные файлы (могут быть заняты запущенной 1С).
                }
            }

            foreach (var dir in EnumerateDirectoriesSafe(dirInfo))
            {
                try
                {
                    total += GetDirectorySize(dir.FullName, visited);
                }
                catch
                {
                    // Игнорируем недоступные подкаталоги.
                }
            }
        }
        catch
        {
            // Игнорируем ошибки перечисления (каталог может исчезнуть или быть недоступен).
        }

        return total;
    }

    /// <summary>
    /// Проверяет, является ли каталог «битой» ссылкой (reparse point с отсутствующей
    /// или недоступной целью). Для обычных каталогов — false. Ошибки чтения атрибутов
    /// трактуются как «недоступен» (issue #109).
    /// </summary>
    private static bool IsBrokenDirectoryLink(DirectoryInfo dir)
    {
        try
        {
            if ((dir.Attributes & FileAttributes.ReparsePoint) == 0)
                return false;

            var target = dir.ResolveLinkTarget(returnFinalTarget: true);
            return target is null || !SafeDirectoryExists(target.FullName);
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// Безопасное перечисление файлов каталога: исключения на отдельной записи
    /// (файл исчез, нет прав) прекращают перечисление этого каталога, но не роняют
    /// расчёт объёма целиком (issue #109).
    /// </summary>
    private static IEnumerable<FileInfo> EnumerateFilesSafe(DirectoryInfo dir)
    {
        IEnumerator<FileInfo> enumerator;
        try { enumerator = dir.EnumerateFiles("*").GetEnumerator(); }
        catch { yield break; }

        using (enumerator)
        {
            while (true)
            {
                FileInfo current;
                try
                {
                    if (!enumerator.MoveNext())
                        yield break;
                    current = enumerator.Current;
                }
                catch
                {
                    yield break;
                }

                yield return current;
            }
        }
    }

    /// <summary>
    /// Безопасное перечисление подкаталогов (см. <see cref="EnumerateFilesSafe"/>).
    /// </summary>
    private static IEnumerable<DirectoryInfo> EnumerateDirectoriesSafe(DirectoryInfo dir)
    {
        IEnumerator<DirectoryInfo> enumerator;
        try { enumerator = dir.EnumerateDirectories("*").GetEnumerator(); }
        catch { yield break; }

        using (enumerator)
        {
            while (true)
            {
                DirectoryInfo current;
                try
                {
                    if (!enumerator.MoveNext())
                        yield break;
                    current = enumerator.Current;
                }
                catch
                {
                    yield break;
                }

                yield return current;
            }
        }
    }

    /// <summary>
    /// Канонический путь каталога для защиты от циклов при обходе ссылок: для reparse
    /// points (junction/symlink) возвращается финальная цель ссылки, иначе — сам путь.
    /// Ссылки могут достигаться по разным путям («real\sub» и «link\sub», где link —
    /// ссылка на real), и без канонизации цикл не распознаётся (issue #109).
    /// </summary>
    private static string ResolveCanonicalPath(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                var final = info.ResolveLinkTarget(returnFinalTarget: true);
                if (final is not null && !string.IsNullOrEmpty(final.FullName))
                    return NormalizePathForCompare(final.FullName);
            }
        }
        catch
        {
            // Недоступный каталог — используем путь как есть.
        }

        return NormalizePathForCompare(path);
    }

    /// <summary>
    /// Возвращает корневые каталоги, где 1С хранит кеш, с учётом выбранного типа кеша.
    /// </summary>
    /// <param name="forOrphanScan">
    /// True, если корни запрашиваются для поиска «осиротевшего» кеша. В этом режиме
    /// корень профиля ~/.1cv8/1C/1cv8 отдаётся всегда, но остатки в нём определяются
    /// по карте IdConnStrMap (см. <see cref="EnumerateProfileRootOrphans"/>), поэтому
    /// служебные каталоги платформы под очистку не попадают (issue #178).
    /// </param>
    /// <remarks>internal (не private): юнит-тесты доп. корней и легаси 1Cv82 (issue #109)
    /// в Workspace1C.Tests проверяют состав корней.</remarks>
    internal static IEnumerable<string> GetCacheRoots(OneCCacheKind kind, bool forOrphanScan = false)
    {
        var roots = new List<string>();

#if LINUX
        // Linux: пользовательский кеш баз платформа держит в ~/.1cv8/1C/1cv8,
        // каталоги баз по GUID лежат прямо в нём (проверено на 8.3.27).
        // ~/.cache/1cv8 и ~/.local/share/1cv8 это данные встроенного браузера,
        // а не кеш баз; оставлены как были, вместе с прежним ~/.1cv8/1cv8
        // на случай других раскладок дистрибутива.
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (kind.HasFlag(OneCCacheKind.Program))
        {
            var xdgCache = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            if (!string.IsNullOrWhiteSpace(xdgCache))
                roots.Add(Path.Combine(xdgCache, "1cv8"));
            else if (!string.IsNullOrEmpty(home))
                roots.Add(Path.Combine(home, ".cache", "1cv8"));
        }

        if (kind.HasFlag(OneCCacheKind.User))
        {
            var xdgData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (!string.IsNullOrWhiteSpace(xdgData))
                roots.Add(Path.Combine(xdgData, "1cv8"));
            else if (!string.IsNullOrEmpty(home))
                roots.Add(Path.Combine(home, ".local", "share", "1cv8"));
            // Общая для всех версий каталог кэша в профиле 1С.
            if (!string.IsNullOrEmpty(home))
            {
                // В ~/.1cv8/1C/1cv8 рядом с кешем баз платформа держит свои служебные
                // каталоги (conf, logs, ExtCompT, STT, standalone-server), а каталоги
                // кеша серверных баз называются Srvr__<сервер>__Ref__<база>__. Поиск
                // осиротевшего кеша в этом корне ведётся не по именам, а по карте
                // IdConnStrMap (см. EnumerateProfileRootOrphans): остатком считается
                // только каталог удалённой базы из карты, поэтому корень включается
                // в скан остатков (issue #178), а служебные каталоги под очистку
                // не попадают.
                roots.Add(Path.Combine(home, ".1cv8", "1C", "1cv8"));
                roots.Add(Path.Combine(home, ".1cv8", "1cv8"));
            }
        }
#else
        // Программный кеш — %LOCALAPPDATA%\1C\1cv8.
        if (kind.HasFlag(OneCCacheKind.Program))
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localAppData))
                roots.Add(Path.Combine(localAppData, "1C", "1cv8"));
        }

        // Пользовательский кеш — %APPDATA%\1C\1cv8.
        if (kind.HasFlag(OneCCacheKind.User))
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrEmpty(appData))
            {
                roots.Add(Path.Combine(appData, "1C", "1cv8"));
                // Легаси-корень платформы 8.2 (issue #109): часть старых установок
                // держит кеш в 1Cv82.
                roots.Add(Path.Combine(appData, "1C", "1Cv82"));
            }
        }

        // Легаси-корень платформы 8.2 для программного кеша (issue #109).
        if (kind.HasFlag(OneCCacheKind.Program))
        {
            var localAppDataLegacy = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localAppDataLegacy))
                roots.Add(Path.Combine(localAppDataLegacy, "1C", "1Cv82"));
        }
#endif

        // Реестровые параметры переноса кэша 1С и переменная среды 1SCACHE (issue #109б,
        // Windows): кэш, перенесённый на другой диск штатными средствами платформы
        // (параметры в HKCU/HKLM Software\1C\1Cv8) или через 1SCACHE, раньше не был виден
        // приложению. Найденные пути — дополнение к AdditionalCacheRoots, не замена;
        // дубликаты отфильтровываются канонизацией в GetRootTotalSize и Distinct при
        // перечислении каталогов.
#if WINDOWS
        if (kind != OneCCacheKind.None)
        {
            foreach (var registryRoot in GetRegistryCacheRoots())
                roots.Add(registryRoot);

            // Переменная среды 1SCACHE — официально поддерживаемый платформой способ
            // переноса каталога кэша (значение — полный путь к каталогу кэша).
            var envCache = Environment.GetEnvironmentVariable("1SCACHE");
            if (!string.IsNullOrWhiteSpace(envCache))
                roots.Add(envCache.Trim());
        }
#endif

        // Серверный кэш, перенесённый параметрами серверного агента 1С (issue #109):
        // каталоги из -d/-srvinfo/-cache/--cache/--cache-dir/CachePath службы ragent и
        // веток Software\1C. На не-Windows платформах провайдер пуст. В поиск «остатков»
        // (forOrphanScan) серверные корни не добавляются: удалять серверные данные вне
        // подтверждённой принадлежности базе недопустимо.
        if (kind != OneCCacheKind.None && !forOrphanScan)
        {
            foreach (var serverRoot in GetServerCacheRoots())
                roots.Add(serverRoot);
        }

        // Дополнительные корни из настроек пользователя (issue #109): ищем в них кеш
        // любого типа — пользователь объявил каталог как корень кеша 1С целиком.
        if (kind != OneCCacheKind.None)
        {
            string[] additional;
            lock (s_additionalRootsLock)
            {
                additional = s_additionalRoots.ToArray();
            }
            foreach (var root in additional)
                roots.Add(root);
        }

        return roots;
    }

#if WINDOWS
    // Кэш реестровых корней на сеанс: реестр читается один раз (issue #109б).
    private static readonly object s_registryRootsLock = new();
    private static IReadOnlyList<string>? s_registryRootsCache;

    /// <summary>
    /// Базовые ветки реестра, в которых 1С хранит параметры расположения кэша.
    /// Перебираются варианты написания с «cv8» и «Cv8», как в OneCTemplateService.
    /// </summary>
    private static readonly string[] RegistryBaseKeys =
    {
        @"Software\1C\1cv8",
        @"Software\1C\1Cv8",
        @"Software\1C\1cestart"
    };

    /// <summary>
    /// Возвращает корни кэша из реестровых параметров переноса 1С (issue #109б, Windows).
    /// Считываются строковые значения веток HKCU и HKLM Software\1C\1cv8|1Cv8 (включая
    /// подветки версий 8.3…, Common и 1cestart), имя которых говорит о расположении кэша
    /// (CacheLocation, CacheDir и т. п.). Все строковые значения веток дампятся в журнал
    /// CM_CACHE — по diagnostics-ZIP видно, что нашлось и почему путь не распознан.
    /// Консервативно: значение добавляется как корень, только если это абсолютный путь
    /// Windows; результат кэшируется на сеанс.
    /// </summary>
    /// <remarks>internal (не private): юнит-тесты кэширования на сеанс в Workspace1C.Tests.</remarks>
    internal static IReadOnlyList<string> GetRegistryCacheRoots()
    {
        lock (s_registryRootsLock)
        {
            if (s_registryRootsCache is not null)
                return s_registryRootsCache;

            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (var basePath in RegistryBaseKeys)
            foreach (var sub in EnumerateRegistrySubKeys(hive, basePath, RegistryScanDepth))
            {
                try
                {
                    using var key = hive.OpenSubKey(sub);
                    if (key is null)
                        continue;

                    foreach (var name in key.GetValueNames())
                    {
                        // Значение может быть как одиночной строкой, так и REG_MULTI_SZ
                        // (несколько строк параметров запуска агента).
                        var value = GetRegistryValueText(key.GetValue(name));
                        if (string.IsNullOrWhiteSpace(value))
                            continue;

                        // Диагностика (issue #109б): дамп строковых значений веток 1С.
                        Log.Info(LogCategory.Cache, $"CACHE registry: {sub}\\{name} = {value}");

                        // Issue #109: значение может быть путём к каталогу кэша (CacheLocation,
                        // CachePath, srvinfo) либо строкой параметров запуска серверного
                        // агента («-d D:\1c\srvinfo», «--cache=D:\cache»).
                        var dir = TryExtractCachePathFromServerParameters(value);
                        if (dir is null && (IsCacheLocationValueName(name) || IsServerInfoValueName(name)))
                            dir = NormalizeRegistryDir(value);
                        if (dir is null)
                        {
                            Log.Info(LogCategory.Cache,
                                $"CACHE registry: значение «{name}» не похоже на каталог кэша, пропущено: {value}");
                            continue;
                        }

                        // Дедупликация: один путь из разных веток/с разным регистром.
                        if (!seen.Add(NormalizePathForCompare(dir)))
                            continue;

                        found.Add(dir);
                        Log.Info(LogCategory.Cache,
                            $"CACHE registry root добавлен: {dir} (из {sub}\\{name})");
                    }
                }
                catch
                {
                    // Ключ недоступен (права, выгрузка на лету) — пропускаем.
                }
            }

            s_registryRootsCache = found;
            return s_registryRootsCache;
        }
    }

    /// <summary>
    /// Глубина обхода подветок реестра: базовая ветка + версии 8.3.x.x / Common / 1cestart
    /// и их подветки — реестровые параметры переноса кэша лежат не глубже.
    /// </summary>
    private const int RegistryScanDepth = 2;

    /// <summary>
    /// Перечисляет <paramref name="path"/> и его подветки до глубины <paramref name="depth"/>
    /// (включительно). Отсутствующие/недоступные ветки пропускаются.
    /// </summary>
    private static IEnumerable<string> EnumerateRegistrySubKeys(RegistryKey hive, string path, int depth)
    {
        // Материализуем список: yield запрещён в блоке try с catch, а ветка реестра
        // может исчезнуть/быть недоступна в любой момент — ошибки пропускаются.
        var results = new List<string>();
        try
        {
            using var key = hive.OpenSubKey(path);
            if (key is null)
                return results;

            results.Add(path);

            if (depth > 0)
            {
                foreach (var child in key.GetSubKeyNames())
                {
                    results.AddRange(EnumerateRegistrySubKeys(hive, path + "\\" + child, depth - 1));
                }
            }
        }
        catch
        {
            // Недоступная ветка — отдаём то, что успели собрать.
        }

        return results;
    }
#endif

    /// <summary>
    /// Определяет, является ли имя реестрового значения параметром расположения кэша
    /// (issue #109б). Консервативно: имя должно явно говорить о кэше — CacheLocation,
    /// CacheDir, CachedDataLocation и т. п. Прочие значения (InstalledLocation,
    /// DistributionLocation, DefaultVersion и т. д.) корнями кэша не считаются, чтобы
    /// не очистить лишнее.
    /// </summary>
    /// <remarks>internal: юнит-тесты фильтра имён (без реестра) в Workspace1C.Tests.</remarks>
    internal static bool IsCacheLocationValueName(string? name)
        => !string.IsNullOrWhiteSpace(name) &&
           name.Contains("cache", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Нормализует значение реестрового параметра в путь каталога кэша или null, если
    /// значение не похоже на абсолютный путь Windows (issue #109б, консервативное
    /// поведение: не распознано — не добавляем в корни очистки).
    /// </summary>
    /// <remarks>internal: юнит-тесты нормализации значений в Workspace1C.Tests.</remarks>
    internal static string? NormalizeRegistryDir(string? value)
    {
        var dir = value?.Trim().Trim('"').Trim();
        if (string.IsNullOrWhiteSpace(dir))
            return null;

        dir = dir.TrimEnd('\\', '/');
        if (dir.Length == 0)
            return null;

        // Абсолютный путь Windows: «X:\…», «X:\» или UNC «\\server\share\…».
        if (dir.Length == 2 && dir[1] == ':')
            return dir + Path.DirectorySeparatorChar;
        if (dir.Length > 2 && dir[1] == ':')
            return dir;
        if (dir.StartsWith(@"\\", StringComparison.Ordinal) && dir.Length > 2)
            return dir;

        return null;
    }

    // ===================== Серверный кэш: параметры агента 1С (issue #109) =====================

    // Подмена серверных корней в тестах: реестр служб серверного агента на машине
    // тестов может быть пуст или недоступен. Null — использовать реальное чтение реестра.
    private static readonly object s_serverRootsLock = new();
    private static IReadOnlyList<string>? s_serverRootsOverride;
#if WINDOWS
    // Кэш реального чтения реестра служб на сеанс (issue #109).
    private static IReadOnlyList<string>? s_serverAgentRootsCache;
#endif

    /// <summary>
    /// Подменяет список серверных корней кэша в тестах (issue #109). Null возвращает
    /// реальное чтение реестра. Значения нормализуются и дедуплицируются.
    /// </summary>
    internal static void SetServerCacheRootsForTests(IEnumerable<string?>? roots)
    {
        lock (s_serverRootsLock)
        {
            s_serverRootsOverride = roots is null
                ? null
                : roots
                    .Where(r => !string.IsNullOrWhiteSpace(r))
                    .Select(r => r!.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
        }
    }

    /// <summary>
    /// Корни серверного кэша, найденные по параметрам серверного агента 1С (issue #109).
    /// Учитывает тестовую подмену; на не-Windows платформах реальный провайдер пуст.
    /// </summary>
    internal static IReadOnlyList<string> GetServerCacheRoots()
    {
        lock (s_serverRootsLock)
        {
            if (s_serverRootsOverride is not null)
                return s_serverRootsOverride;
        }

        return GetServerAgentCacheRoots();
    }

#if WINDOWS
    /// <summary>
    /// Читает параметры служб серверного агента 1С (ragent) и возвращает существующие
    /// каталоги, в которых может лежать серверный кэш (issue #109): разбирается
    /// <c>ImagePath</c> службы (ключи -d/-srvinfo/-cache/--cache/--cache-dir) и строковые
    /// параметры её ветки <c>Parameters</c> (CachePath, CacheDir, srvinfo и т. п.).
    /// Консервативно: несуществующие каталоги не добавляются; результат кэшируется
    /// на сеанс. Недоступный реестр не роняет приложение — корней просто нет.
    /// </summary>
    internal static IReadOnlyList<string> GetServerAgentCacheRoots()
    {
        lock (s_serverRootsLock)
        {
            if (s_serverAgentRootsCache is not null)
                return s_serverAgentRootsCache;

            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddCandidate(string? candidate, string source)
            {
                var dir = NormalizeServerCachePath(candidate);
                if (dir is null)
                    return;

                // Безопасная проверка существования: битый/отсутствующий путь не должен
                // попадать в корни очистки (issue #109: «не добавлять мусорные пути»).
                if (!SafeDirectoryExists(dir))
                {
                    Log.Info(LogCategory.Cache,
                        $"CACHE server: каталог из {source} не существует, пропущен: {dir}");
                    return;
                }

                if (!seen.Add(NormalizePathForCompare(dir)))
                    return;

                found.Add(dir);
                Log.Info(LogCategory.Cache, $"CACHE server root добавлен: {dir} (из {source})");
            }

            const string servicesPath = @"SYSTEM\CurrentControlSet\Services";
            try
            {
                using var services = Registry.LocalMachine.OpenSubKey(servicesPath);
                if (services is not null)
                {
                    foreach (var serviceName in services.GetSubKeyNames())
                    {
                        try
                        {
                            using var service = services.OpenSubKey(serviceName);
                            if (service is null)
                                continue;

                            var imagePath = service.GetValue("ImagePath") as string;
                            var looksLikeAgent =
                                (!string.IsNullOrWhiteSpace(imagePath)
                                 && imagePath.Contains("ragent", StringComparison.OrdinalIgnoreCase))
                                || serviceName.Contains("ragent", StringComparison.OrdinalIgnoreCase)
                                || (serviceName.Contains("1C", StringComparison.OrdinalIgnoreCase)
                                    && serviceName.Contains("Server", StringComparison.OrdinalIgnoreCase));
                            if (!looksLikeAgent)
                                continue;

                            Log.Info(LogCategory.Cache,
                                $"CACHE server service: {serviceName}, ImagePath={imagePath}");
                            AddCandidate(ExtractCachePathFromCommandLine(imagePath),
                                $"{serviceName}\\ImagePath");

                            using var parameters = service.OpenSubKey("Parameters");
                            if (parameters is null)
                                continue;

                            foreach (var name in parameters.GetValueNames())
                            {
                                var text = GetRegistryValueText(parameters.GetValue(name));
                                if (string.IsNullOrWhiteSpace(text))
                                    continue;

                                Log.Info(LogCategory.Cache,
                                    $"CACHE server service {serviceName}\\Parameters\\{name} = {text}");

                                var parsed = TryExtractCachePathFromServerParameters(text)
                                             ?? TryExtractCachePathFromServerParameters($"{name}={text}");
                                if (parsed is not null)
                                {
                                    AddCandidate(parsed, $"{serviceName}\\Parameters\\{name}");
                                }
                                else if (IsCacheLocationValueName(name) || IsServerInfoValueName(name))
                                {
                                    AddCandidate(NormalizeServerCachePath(text),
                                        $"{serviceName}\\Parameters\\{name}");
                                }
                            }
                        }
                        catch
                        {
                            // Служба недоступна (права, удаляется) — пропускаем.
                        }
                    }
                }
            }
            catch
            {
                // Ветка служб недоступна — серверных корней нет, приложение работает дальше.
            }

            s_serverAgentRootsCache = found;
            return s_serverAgentRootsCache;
        }
    }
#else
    /// <summary>
    /// На не-Windows платформах параметров серверного агента 1С в реестре нет —
    /// автоопределение серверного кэша не выполняется (issue #109).
    /// </summary>
    internal static IReadOnlyList<string> GetServerAgentCacheRoots() => Array.Empty<string>();
#endif

    /// <summary>
    /// Разбирает строку параметров запуска серверного агента 1С (issue #109) и возвращает
    /// первый каталог, похожий на серверный кэш/srvinfo. Поддерживаются ключи
    /// -d/-srvinfo/-cache/--cache/--cache-dir/CachePath/CacheDir в формах «ключ значение»,
    /// «ключ=значение», «ключ:значение» и слитной форме -d<путь>. Чистая функция:
    /// ни реестр, ни файловая система не читаются.
    /// </summary>
    /// <remarks>internal: юнит-тесты разбора строки запуска службы в Workspace1C.Tests.</remarks>
    internal static string? ExtractCachePathFromCommandLine(string? commandLine)
    {
        var tokens = TokenizeCommandLine(commandLine);
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (string.IsNullOrWhiteSpace(token) || token == "=")
                continue;

            var (key, inlineValue) = SplitParameter(token);
            if (key is null || (!IsCacheDirParameterName(key) && !IsServerInfoParameterName(key)))
                continue;

            var value = inlineValue;
            if (value is null)
            {
                // Форма «CachePath = D:\cache»: пропускаем отдельный токен «=».
                if (i + 1 < tokens.Count && tokens[i + 1] == "=")
                    i++;

                value = i + 1 < tokens.Count ? tokens[++i] : null;
            }

            var dir = NormalizeServerCachePath(value);
            if (dir is not null)
                return dir;
        }

        return null;
    }

    /// <summary>
    /// Разбирает значение реестра/параметра службы как строку параметров серверного кэша
    /// (issue #109): поддерживает как «CachePath=D:\cache», так и «-d D:\srvinfo».
    /// </summary>
    /// <remarks>internal: юнит-тесты разбора параметров в Workspace1C.Tests.</remarks>
    internal static string? TryExtractCachePathFromServerParameters(string? text)
        => ExtractCachePathFromCommandLine(text);

    /// <summary>
    /// Нормализует путь серверного кэша (issue #109): снимает кавычки и завершающие
    /// разделители, принимает только абсолютные пути Windows (X:\…, \\server\share\…)
    /// и Unix (/…). Относительные пути и «мусорные» значения возвращают null.
    /// </summary>
    /// <remarks>internal: юнит-тесты нормализации пути в Workspace1C.Tests.</remarks>
    internal static string? NormalizeServerCachePath(string? value)
    {
        var dir = value?.Trim().Trim('"').Trim();
        if (string.IsNullOrWhiteSpace(dir))
            return null;

        dir = dir.TrimEnd('\\', '/');
        if (dir.Length == 0)
            return null;

        // Абсолютный путь Windows: «X:\…», «X:\» или UNC «\\server\share\…».
        if (dir.Length == 2 && dir[1] == ':')
            return dir + Path.DirectorySeparatorChar;
        if (dir.Length > 2 && dir[1] == ':')
            return dir;
        if (dir.StartsWith(@"\\", StringComparison.Ordinal) && dir.Length > 2)
            return dir;

        // Абсолютный путь Unix (Linux-сервер 1С).
        if (dir.StartsWith("/", StringComparison.Ordinal) && dir.Length > 1)
            return dir;

        return null;
    }

    /// <summary>
    /// Разбивает строку параметров на токены с учётом кавычек (пробелы внутри кавычек
    /// не разделяют параметры). Кавычки в токены не попадают.
    /// </summary>
    internal static IReadOnlyList<string> TokenizeCommandLine(string? commandLine)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(commandLine))
            return tokens;

        var sb = new StringBuilder();
        var inQuotes = false;
        foreach (var c in commandLine)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (!inQuotes && char.IsWhiteSpace(c))
            {
                if (sb.Length > 0)
                {
                    tokens.Add(sb.ToString());
                    sb.Clear();
                }

                continue;
            }

            sb.Append(c);
        }

        if (sb.Length > 0)
            tokens.Add(sb.ToString());

        return tokens;
    }

    /// <summary>
    /// Делит токен на ключ и встроенное значение («--cache=путь», «/cache:путь»,
    /// «-dпуть»). Для токена без значения возвращает сам токен как ключ.
    /// </summary>
    private static (string? Key, string? Value) SplitParameter(string token)
    {
        if (string.IsNullOrEmpty(token))
            return (null, null);

        var separator = token.IndexOfAny(new[] { '=', ':' });
        if (separator > 0)
        {
            var key = token.Substring(0, separator);
            var value = token.Substring(separator + 1);
            if (IsCacheDirParameterName(key) || IsServerInfoParameterName(key))
                return (key, value);
        }

        // Слитная форма: -dC:\1c\srvinfo (кавычки уже сняты токенизатором).
        if (token.Length > 2 && token.StartsWith("-d", StringComparison.OrdinalIgnoreCase))
        {
            var rest = token.Substring(2);
            if (LooksLikePathStart(rest))
                return ("-d", rest);
        }

        return (token, null);
    }

    /// <summary>
    /// Проверяет, что остаток токена после ключа -d начинается как путь: «C:\…», «\\…»,
    /// «/…» или кавычка. Отсекает чужие ключи вроде -debug.
    /// </summary>
    private static bool LooksLikePathStart(string value)
    {
        if (string.IsNullOrEmpty(value))
            return false;

        if (value[0] == '"' || value[0] == '/' || value[0] == '\\')
            return true;

        return value.Length >= 2 && char.IsLetter(value[0]) && value[1] == ':';
    }

    /// <summary>
    /// Ключи параметров запуска, задающие каталог кэша серверного агента 1С (issue #109).
    /// </summary>
    private static bool IsCacheDirParameterName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        var n = name.Trim();
        return n.Equals("-cache", StringComparison.OrdinalIgnoreCase)
            || n.Equals("--cache", StringComparison.OrdinalIgnoreCase)
            || n.Equals("/cache", StringComparison.OrdinalIgnoreCase)
            || n.Equals("-cachedir", StringComparison.OrdinalIgnoreCase)
            || n.Equals("--cache-dir", StringComparison.OrdinalIgnoreCase)
            || n.Equals("--cachedir", StringComparison.OrdinalIgnoreCase)
            || n.Equals("/cachedir", StringComparison.OrdinalIgnoreCase)
            || n.Equals("-cachepath", StringComparison.OrdinalIgnoreCase)
            || n.Equals("--cachepath", StringComparison.OrdinalIgnoreCase)
            || n.Equals("/cachepath", StringComparison.OrdinalIgnoreCase)
            || n.Equals("cache", StringComparison.OrdinalIgnoreCase)
            || n.Equals("cachedir", StringComparison.OrdinalIgnoreCase)
            || n.Equals("cachepath", StringComparison.OrdinalIgnoreCase)
            || n.Equals("cachefolder", StringComparison.OrdinalIgnoreCase)
            || n.Equals("cachelocation", StringComparison.OrdinalIgnoreCase)
            || n.Equals("cachedatalocation", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Ключи параметров запуска, задающие каталог серверных данных 1С (srvinfo),
    /// внутри которого платформа держит серверный кэш (issue #109).
    /// </summary>
    private static bool IsServerInfoParameterName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        var n = name.Trim();
        return n.Equals("-d", StringComparison.OrdinalIgnoreCase)
            || n.Equals("-srvinfo", StringComparison.OrdinalIgnoreCase)
            || n.Equals("--srvinfo", StringComparison.OrdinalIgnoreCase)
            || n.Equals("/srvinfo", StringComparison.OrdinalIgnoreCase)
            || n.Equals("srvinfo", StringComparison.OrdinalIgnoreCase)
            || n.Equals("srvpath", StringComparison.OrdinalIgnoreCase)
            || n.Equals("srvdir", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Определяет, является ли имя реестрового значения путём серверных данных 1С
    /// (srvinfo), внутри которых лежит серверный кэш (issue #109).
    /// </summary>
    /// <remarks>internal: юнит-тесты фильтра имён в Workspace1C.Tests.</remarks>
    internal static bool IsServerInfoValueName(string? name)
        => !string.IsNullOrWhiteSpace(name) &&
           (name.Contains("srvinfo", StringComparison.OrdinalIgnoreCase)
            || name.Equals("srvpath", StringComparison.OrdinalIgnoreCase)
            || name.Equals("srvdir", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Приводит значение реестра к строке: REG_SZ — как есть, REG_MULTI_SZ — построчно.
    /// Прочие типы (DWORD, BINARY) для путей кэша не используются и игнорируются.
    /// </summary>
    private static string? GetRegistryValueText(object? value) => value switch
    {
        string s => s,
        string[] many => string.Join(Environment.NewLine, many),
        _ => null
    };

    /// <summary>
    /// Удаляет каталог кеша. Каталог сначала переименовывается во временное имя
    /// (<c><имя>.deleting_<guid></c>), у всех файлов рекурсивно снимается атрибут
    /// ReadOnly (платформа кладёт в кеш файлы с этим атрибутом, из-за которого обычное
    /// рекурсивное удаление падает с UnauthorizedAccessException), после чего каталог удаляется.
    /// <para>
    /// Если каталог — ссылка (junction/symlink, issue #109: пользователь перенёс кэш 1С
    /// на другой диск через <c>mklink /j</c>), ссылка НЕ переименовывается и НЕ удаляется —
    /// очищается только содержимое её цели. Иначе пользователь потерял бы ссылку и весь
    /// перенесённый кэш перестал бы быть виден ни платформе, ни приложению.
    /// </para>
    /// </summary>
    /// <returns>True, если каталог был найден и удалён (или очищен как ссылка); иначе False.</returns>
    /// <remarks>internal (не private): юнит-тесты junction/symlink (issue #109) в Workspace1C.Tests.</remarks>
    internal static bool TryDeleteDirectory(string path)
    {
        try
        {
            if (!Directory.Exists(path))
                return false;

            // Ссылка (junction/symlink) не переименовывается и не удаляется — удаляем
            // только содержимое цели (issue #109). Вызывается для каталогов кеша баз,
            // которые по построению не совпадают с корнями кэша (GetCacheRoots),
            // поэтому сами корни со ссылками здесь недостижимы.
            if (IsReparsePoint(path))
                return TryDeleteDirectoryContents(path);

            // Переименовываем каталог во временное имя — это мгновенная операция,
            // и если удаление прервётся, каталог больше не будет найден как кеш базы.
            var tempPath = path + ".deleting_" + Guid.NewGuid().ToString("N");
            Directory.Move(path, tempPath);

            ClearReadOnlyAttributes(tempPath);

            Directory.Delete(tempPath, recursive: true);
            return true;
        }
        catch
        {
            // Игнорируем ошибки (каталог может быть занят запущенной 1С или
            // отсутствовать); считаем, что каталог не удалён.
            return false;
        }
    }

    /// <summary>
    /// Определяет, является ли каталог ссылкой (junction/symlink/reparse point).
    /// </summary>
    /// <remarks>internal (не private): юнит-тесты junction/symlink (issue #109) в Workspace1C.Tests.</remarks>
    internal static bool IsReparsePoint(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            return (info.Attributes & FileAttributes.ReparsePoint) != 0
                || info.LinkTarget is not null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Очищает содержимое каталога-ссылки (issue #109): удаляет все вложенные файлы
    /// и каталоги, не затрагивая саму ссылку. Вложенные ссылки удаляются как ссылки
    /// (цель не затрагивается), обычные каталоги — рекурсивно.
    /// </summary>
    private static bool TryDeleteDirectoryContents(string path)
    {
        try
        {
            string[] children;
            try { children = Directory.GetFileSystemEntries(path); }
            catch { return false; }

            foreach (var child in children)
                TryDeleteAnyEntry(child);

            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Удаляет файл, каталог или ссылку. Ссылка (junction/symlink) удаляется как ссылка —
    /// её цель не затрагивается; обычный каталог удаляется рекурсивно со снятием ReadOnly.
    /// </summary>
    private static void TryDeleteAnyEntry(string path)
    {
        try
        {
            if (File.Exists(path) && !Directory.Exists(path))
            {
                try { File.SetAttributes(path, FileAttributes.Normal); } catch { }
                File.Delete(path);
                return;
            }

            if (Directory.Exists(path))
            {
                if (IsReparsePoint(path))
                {
                    // Directory.Delete без recursive удаляет только саму ссылку.
                    Directory.Delete(path, recursive: false);
                    return;
                }

                ClearReadOnlyAttributes(path);
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Игнорируем ошибки (элемент может быть занят запущенной 1С).
        }
    }

    /// <summary>
    /// Рекурсивно снимает атрибут ReadOnly со всех файлов и каталогов внутри <paramref name="path"/>.
    /// </summary>
    private static void ClearReadOnlyAttributes(string path)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try { File.SetAttributes(file, FileAttributes.Normal); }
                catch { /* Игнорируем отдельные недоступные файлы. */ }
            }

            foreach (var dir in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var attributes = File.GetAttributes(dir);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(dir, attributes & ~FileAttributes.ReadOnly);
                }
                catch { /* Игнорируем отдельные недоступные каталоги. */ }
            }
        }
        catch
        {
            // Игнорируем ошибки перечисления.
        }
    }
}
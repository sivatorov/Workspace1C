using Workspace1C.Localization;
using Workspace1C.Models;

namespace Workspace1C.ViewModels;

/// <summary>
/// Строка вкладки «Базы» окна «Серверы 1С» (issue #3): отображение
/// <see cref="RacInfobaseSummary"/> (команда rac «infobase summary list») —
/// имя, описание, тип СУБД, сервер СУБД, имя БД, пользователь СУБД, локаль,
/// уровень безопасности и признак лицензирования. Чистый .NET — без
/// платформенных зависимостей.
/// <para>
/// issue #217 (217.5): дополнительно представляет служебную головную строку списка
/// «Показать ВСЕ» (<see cref="ShowAll"/>, <see cref="IsShowAll"/> = true) — пункт снятия
/// фильтра по базе. Служебная строка НЕ является базой кластера и в коллекцию
/// <c>Infobases</c> ViewModel не попадает (только в список отображения
/// <c>InfobaseListRows</c>).
/// </para>
/// </summary>
public sealed class RacInfobaseRow
{
    private readonly RacInfobaseSummary? _info;

    public RacInfobaseRow(RacInfobaseSummary info)
    {
        _info = info ?? throw new System.ArgumentNullException(nameof(info));
    }

    private RacInfobaseRow()
    {
        IsShowAll = true;
    }

    /// <summary>
    /// issue #217 (217.5): единственный экземпляр служебной строки «Показать ВСЕ» —
    /// головной пункт списка баз, снимающий фильтр по базе (аналог кнопки «Сбросить»).
    /// </summary>
    public static RacInfobaseRow ShowAll { get; } = new();

    /// <summary>true — служебная строка «Показать ВСЕ» (не база кластера).</summary>
    public bool IsShowAll { get; }

    /// <summary>Идентификатор информационной базы в кластере (для служебной строки — пустой).</summary>
    public System.Guid InfobaseId => _info?.InfobaseId ?? System.Guid.Empty;

    /// <summary>Имя информационной базы (для служебной строки — «Показать ВСЕ»).</summary>
    public string Name => IsShowAll
        ? LocalizationManager.T("ServerMonitor.Infobase.ShowAll")
        : _info!.Name;

    /// <summary>Описание информационной базы («—», если пусто).</summary>
    public string Descr => string.IsNullOrWhiteSpace(_info?.Descr)
        ? "—"
        : _info.Descr;

    /// <summary>Человекочитаемый тип СУБД («Файловая» для FILE, иначе имя СУБД).</summary>
    public string DbmsText => _info is null ? string.Empty : LocalizeDbms(_info.Dbms);

    /// <summary>Сервер СУБД (или путь каталога файловой базы).</summary>
    public string DbServer => _info?.DbServer ?? string.Empty;

    /// <summary>Имя базы данных на сервере СУБД.</summary>
    public string DbName => _info?.DbName ?? string.Empty;

    /// <summary>
    /// Исходная запись «infobase summary list» (issue #197): нужна проверке дубликата
    /// привязки к базе ИБ перед созданием базы в кластере — строка отображает лишь часть
    /// полей, а <see cref="Services.ClusterInfobaseDuplicateDetector"/> работает с полным
    /// <see cref="RacInfobaseSummary"/>. Для служебной строки «Показать ВСЕ» — null
    /// (к ней не обращаются: она не входит в коллекцию баз).
    /// </summary>
    public RacInfobaseSummary? Summary => _info;

    /// <summary>Пользователь СУБД.</summary>
    public string DbUser => string.IsNullOrWhiteSpace(_info?.DbUser)
        ? "—"
        : _info.DbUser;

    /// <summary>Локаль информационной базы.</summary>
    public string Locale => string.IsNullOrWhiteSpace(_info?.Locale)
        ? "—"
        : _info.Locale;

    /// <summary>Уровень безопасности ИБ (0/1/2).</summary>
    public int SecurityLevel => _info?.SecurityLevel ?? 0;

    /// <summary>«Да»/«Нет» для колонки «Лицензирована».</summary>
    public string LicensedText => _info?.Licensed == true
        ? LocalizationManager.T("Common.Yes")
        : LocalizationManager.T("Common.No");

    /// <summary>Сырое значение типа СУБД rac (для передачи/сортировки по типу).</summary>
    public string Dbms => _info?.Dbms ?? string.Empty;

    private static string LocalizeDbms(string dbms) => dbms.Trim().ToLowerInvariant() switch
    {
        "file" => LocalizationManager.T("ServerMonitor.Infobase.Dbms.File"),
        "mssqlserver" => LocalizationManager.T("ServerMonitor.Infobase.Dbms.Mssql"),
        "postgresql" => LocalizationManager.T("ServerMonitor.Infobase.Dbms.Postgre"),
        "ibmdb2" => LocalizationManager.T("ServerMonitor.Infobase.Dbms.Db2"),
        "oracledatabase" => LocalizationManager.T("ServerMonitor.Infobase.Dbms.Oracle"),
        "sqlite" => LocalizationManager.T("ServerMonitor.Infobase.Dbms.Sqlite"),
        "serverodbc" => LocalizationManager.T("ServerMonitor.Infobase.Dbms.Odbc"),
        _ => string.IsNullOrWhiteSpace(dbms) ? "—" : dbms
    };
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Workspace1C.Models;

/// <summary>
/// Категория находки аудита паролей и входов (пункт 1 бесплатной редакции).
/// </summary>
public enum AccessAuditCategory
{
    /// <summary>Включена аутентификация 1С, но пароль не задан.</summary>
    Passwordless,

    /// <summary>Пользователь имеет административные роли.</summary>
    Administrator,

    /// <summary>Пользователь отображается в списке выбора при входе.</summary>
    VisibleInList,

    /// <summary>Вход отключён (нет ни аутентификации 1С, ни аутентификации ОС).</summary>
    DisabledLogin,

    /// <summary>Пользователь давно не входил (по журналу регистрации).</summary>
    StaleLogin
}

/// <summary>Уровень важности находки аудита.</summary>
public enum AccessAuditSeverity
{
    /// <summary>Информационная находка.</summary>
    Info,

    /// <summary>Требует внимания.</summary>
    Warning,

    /// <summary>Высокий риск.</summary>
    High
}

/// <summary>
/// Одна находка аудита паролей и входов. Чистая модель без зависимостей от UI;
/// пароль (само значение) никогда не сохраняется — только признак
/// <see cref="PasswordIsSet"/>.
/// </summary>
public sealed class AccessAuditFinding
{
    public string InfobaseId { get; set; } = string.Empty;

    public string InfobaseName { get; set; } = string.Empty;

    public string UserName { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public AccessAuditCategory Category { get; set; }

    public AccessAuditSeverity Severity { get; set; }

    /// <summary>Пароль установлен (значение пароля недоступно и не запрашивается).</summary>
    public bool PasswordIsSet { get; set; }

    /// <summary>Пользователь показывается в списке выбора при входе.</summary>
    public bool ShowInList { get; set; }

    /// <summary>Пользователь имеет административные роли.</summary>
    public bool IsAdministrator { get; set; }

    /// <summary>Вход отключён.</summary>
    public bool LoginDisabled { get; set; }

    /// <summary>Роли пользователя (как названы в конфигураторе).</summary>
    public List<string> Roles { get; set; } = new();

    /// <summary>Последняя активность в журнале регистрации (локальное время) или null.</summary>
    public DateTime? LastSeenLocal { get; set; }

    /// <summary>Дней с последней активности (null — данных нет).</summary>
    public int? DaysSinceLastSeen { get; set; }
}

/// <summary>Результат аудита по одной информационной базе.</summary>
public sealed class AccessAuditBaseResult
{
    public string InfobaseId { get; set; } = string.Empty;

    public string InfobaseName { get; set; } = string.Empty;

    /// <summary>Пользователи прочитаны (иначе — см. <see cref="Error"/>).</summary>
    public bool Success { get; set; }

    /// <summary>Текст ошибки чтения (null — успешно).</summary>
    public string? Error { get; set; }

    /// <summary>Прочитано пользователей.</summary>
    public int UserCount { get; set; }

    /// <summary>
    /// Данные журнала регистрации для проверки «давно не входившие» получены.
    /// <c>false</c> — проверка не выполнялась (она выключена в настройках) или не
    /// выполнена: журнал недоступен (клиент-серверная база, нет доступа к файлу
    /// журнала, ошибка чтения). Отчёт обязан показывать, что проверка пропущена,
    /// иначе «нет находок» читается как «все входили недавно».
    /// </summary>
    public bool StaleLoginDataAvailable { get; set; }

    /// <summary>Находки по базе.</summary>
    public List<AccessAuditFinding> Findings { get; set; } = new();
}

/// <summary>Сводный отчёт аудита паролей и входов.</summary>
public sealed class AccessAuditReport
{
    public List<AccessAuditBaseResult> Bases { get; set; } = new();

    public IEnumerable<AccessAuditFinding> AllFindings => Bases.SelectMany(b => b.Findings);

    public int FindingCount => Bases.Sum(b => b.Findings.Count);
}

/// <summary>
/// Настройки аудита паролей и входов. Сохраняются в <c>access_audit.json</c>
/// в каталоге данных профиля (см. <see cref="Services.InfobaseAccessAuditStore"/>).
/// </summary>
public sealed class InfobaseAccessAuditOptions
{
    /// <summary>Проверять «без пароля» (аутентификация 1С включена, пароль не задан).</summary>
    public bool CheckPasswordless { get; set; } = true;

    /// <summary>Проверять администраторов.</summary>
    public bool CheckAdministrators { get; set; } = true;

    /// <summary>Проверять «доступен из списка выбора».</summary>
    public bool CheckVisibleInList { get; set; } = true;

    /// <summary>Проверять отключённых пользователей.</summary>
    public bool CheckDisabled { get; set; } = true;

    /// <summary>Проверять «давно не входивших» по журналу регистрации.</summary>
    public bool CheckStaleLogin { get; set; } = true;

    /// <summary>Порог «давно»: число дней без входа (по умолчанию 90).</summary>
    public int StaleDays { get; set; } = 90;

    /// <summary>Имена ролей, считающихся административными.</summary>
    public List<string> AdminRoles { get; set; } = new() { "ПолныеПрава", "АдминистраторСистемы", "Администратор" };

    /// <summary>Значения по умолчанию (в том числе для отсутствующего файла настроек).</summary>
    public static InfobaseAccessAuditOptions CreateDefault() => new();

    /// <summary>Административные роли по умолчанию, одной строкой (для поля формы).</summary>
    public const string DefaultAdminRolesText = "ПолныеПрава, АдминистраторСистемы, Администратор";

    /// <summary>Порог «давно» по умолчанию.</summary>
    public const int DefaultStaleDays = 90;
}

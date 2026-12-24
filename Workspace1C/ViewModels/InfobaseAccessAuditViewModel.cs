using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>
/// ViewModel окна «Аудит паролей и входов» (пункт 1 бесплатной редакции): выбор баз,
/// запуск читающего аудита (пользователи без пароля, администраторы, доступные из
/// списка выбора, отключённые, давно не входившие), фильтры, сводка и экспорт CSV.
/// Операции чтения выполняются через COM (Windows); на Linux функция недоступна.
/// Пароли не выводятся и не сохраняются.
/// </summary>
public sealed class InfobaseAccessAuditViewModel : ViewModelBase
{
    private readonly List<ExtensionTargetRow> _allTargets;
    private readonly List<AccessAuditRow> _allFindings = new();
    private readonly List<(string Name, string Error)> _failedBases = new();
    private readonly List<string> _staleSkippedBases = new();
    private readonly Func<IEnumerable<Infobase>, InfobaseAccessAuditOptions, IProgress<AccessAuditProgress>?, CancellationToken, Task<AccessAuditReport>> _runner;
    private readonly bool? _isSupportedOverride;
    private readonly StringBuilder _log = new();
    private CancellationTokenSource? _cts;

    private InfobaseAccessAuditOptions _lastOptions = InfobaseAccessAuditOptions.CreateDefault();
    private string _searchText = string.Empty;
    private bool _isBusy;

    private int _severityFilterIndex;
    private int _categoryFilterIndex;
    private int _baseFilterIndex;

    private bool _checkPasswordless = true;
    private bool _checkAdministrators = true;
    private bool _checkVisibleInList = true;
    private bool _checkDisabled = true;
    private bool _checkStaleLogin = true;
    private string _staleDaysText = InfobaseAccessAuditOptions.DefaultStaleDays.ToString();
    private string _adminRolesText = InfobaseAccessAuditOptions.DefaultAdminRolesText;

    private string _summaryText = string.Empty;
    private string _staleSkippedText = string.Empty;

    public InfobaseAccessAuditViewModel(IEnumerable<Infobase> infobases, Infobase? selected = null)
        : this(infobases, selected, null, null)
    {
    }

    /// <summary>
    /// Конструктор для тестов: <paramref name="runner"/> подменяет обращение к
    /// <see cref="InfobaseAccessAuditService.RunAsync"/> (COM), <paramref name="isSupported"/>
    /// — проверку платформы. В боевом коде оба параметра <c>null</c>.
    /// </summary>
    internal InfobaseAccessAuditViewModel(
        IEnumerable<Infobase> infobases,
        Infobase? selected,
        Func<IEnumerable<Infobase>, InfobaseAccessAuditOptions, IProgress<AccessAuditProgress>?, CancellationToken, Task<AccessAuditReport>>? runner,
        bool? isSupported)
    {
        _runner = runner ?? InfobaseAccessAuditService.RunAsync;
        _isSupportedOverride = isSupported;
        var rows = (infobases ?? Array.Empty<Infobase>())
            .Where(ib => ib is not null && ib.Connection is not null
                         && ib.Connection.Type is ConnectionType.File or ConnectionType.ClientServer)
            .OrderBy(ib => ib.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(ib => new ExtensionTargetRow(ib))
            .ToList();
        _allTargets = rows;
        foreach (var row in rows)
        {
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ExtensionTargetRow.IsChecked))
                    OnPropertyChanged(nameof(CheckedSummary));
            };
            // Список баз в окне строится по Targets: без этого списка чеклист пуст,
            // «Отметить все» не работает, а запуск всегда отвечает «отметьте базу».
            Targets.Add(row);
        }

        if (selected is not null)
        {
            var row = _allTargets.FirstOrDefault(r => ReferenceEquals(r.Infobase, selected))
                      ?? _allTargets.FirstOrDefault(r => r.Infobase.Id == selected.Id);
            if (row is not null)
                row.IsChecked = true;
        }

        LoadOptions();
        BuildFilterOptions();
        ApplyFilter();
    }

    /// <summary>Аудит через COM доступен только в Windows.</summary>
    public bool IsSupported => _isSupportedOverride ?? OperatingSystem.IsWindows();

    public string PlatformHint => IsSupported
        ? LocalizationManager.T("AccessAudit.Hint")
        : LocalizationManager.T("ComScript.WindowsOnly");

    public ObservableCollection<ExtensionTargetRow> Targets { get; } = new();

    public ObservableCollection<AccessAuditRow> Findings { get; } = new();

    public ObservableCollection<string> SeverityFilterOptions { get; } = new();

    public ObservableCollection<string> CategoryFilterOptions { get; } = new();

    public ObservableCollection<string> BaseFilterOptions { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
                ApplyFilter();
        }
    }

    public int SeverityFilterIndex
    {
        get => _severityFilterIndex;
        set
        {
            if (SetProperty(ref _severityFilterIndex, value))
                ApplyFilter();
        }
    }

    public int CategoryFilterIndex
    {
        get => _categoryFilterIndex;
        set
        {
            if (SetProperty(ref _categoryFilterIndex, value))
                ApplyFilter();
        }
    }

    public int BaseFilterIndex
    {
        get => _baseFilterIndex;
        set
        {
            if (SetProperty(ref _baseFilterIndex, value))
                ApplyFilter();
        }
    }

    public bool CheckPasswordless { get => _checkPasswordless; set => SetProperty(ref _checkPasswordless, value); }

    public bool CheckAdministrators { get => _checkAdministrators; set => SetProperty(ref _checkAdministrators, value); }

    public bool CheckVisibleInList { get => _checkVisibleInList; set => SetProperty(ref _checkVisibleInList, value); }

    public bool CheckDisabled { get => _checkDisabled; set => SetProperty(ref _checkDisabled, value); }

    public bool CheckStaleLogin { get => _checkStaleLogin; set => SetProperty(ref _checkStaleLogin, value); }

    public string StaleDaysText { get => _staleDaysText; set => SetProperty(ref _staleDaysText, value ?? string.Empty); }

    public string AdminRolesText { get => _adminRolesText; set => SetProperty(ref _adminRolesText, value ?? string.Empty); }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanRun));
            }
        }
    }

    public bool IsIdle => !_isBusy;

    public bool CanRun => IsSupported && !_isBusy;

    public bool HasFindings => _allFindings.Count > 0;

    /// <summary>
    /// Есть что выгружать в отчёт: находки, либо базы с ошибкой чтения, либо базы,
    /// где проверка «давно не входившие» не выполнялась (журнал недоступен).
    /// </summary>
    public bool HasReportData => _allFindings.Count > 0 || _failedBases.Count > 0 || _staleSkippedBases.Count > 0;

    /// <summary>Есть базы, где проверка «давно не входившие» пропущена (журнал недоступен).</summary>
    public bool HasStaleSkipped => _staleSkippedBases.Count > 0;

    public string LogText => _log.ToString();

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value ?? string.Empty);
    }

    /// <summary>
    /// Честная оговорка к сводке: сколько баз не проверено на «давно не входившие»
    /// из-за недоступности журнала регистрации. Пусто — таких баз нет.
    /// </summary>
    public string StaleSkippedText
    {
        get => _staleSkippedText;
        private set => SetProperty(ref _staleSkippedText, value ?? string.Empty);
    }

    public string CheckedSummary => string.Format(LocalizationManager.T("AccessAudit.CheckedSummary"),
        _allTargets.Count(r => r.IsChecked), _allTargets.Count);

    public IReadOnlyList<ExtensionTargetRow> CheckedTargets => _allTargets.Where(r => r.IsChecked).ToList();

    public void SetAllChecked(bool value)
    {
        foreach (var row in Targets)
            row.IsChecked = value;
    }

    public void Cancel()
    {
        try { _cts?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public void AppendLog(string message)
    {
        _log.Append(DateTime.Now.ToString("HH:mm:ss")).Append("  ").AppendLine(message);
        OnPropertyChanged(nameof(LogText));
    }

    /// <summary>Настройки из формы (для запуска и сохранения).</summary>
    public InfobaseAccessAuditOptions BuildOptions() => new()
    {
        CheckPasswordless = CheckPasswordless,
        CheckAdministrators = CheckAdministrators,
        CheckVisibleInList = CheckVisibleInList,
        CheckDisabled = CheckDisabled,
        CheckStaleLogin = CheckStaleLogin,
        StaleDays = ParseStaleDays(),
        AdminRoles = InfobaseUsersService.ParseRoles(AdminRolesText)
    };

    private int ParseStaleDays()
    {
        if (int.TryParse((StaleDaysText ?? string.Empty).Trim(), out var value) && value > 0)
            return value;
        return InfobaseAccessAuditOptions.DefaultStaleDays;
    }

    private void LoadOptions()
    {
        var options = InfobaseAccessAuditStore.Load();
        CheckPasswordless = options.CheckPasswordless;
        CheckAdministrators = options.CheckAdministrators;
        CheckVisibleInList = options.CheckVisibleInList;
        CheckDisabled = options.CheckDisabled;
        CheckStaleLogin = options.CheckStaleLogin;
        StaleDaysText = (options.StaleDays > 0 ? options.StaleDays : InfobaseAccessAuditOptions.DefaultStaleDays).ToString();
        AdminRolesText = options.AdminRoles is { Count: > 0 }
            ? string.Join(", ", options.AdminRoles)
            : InfobaseAccessAuditOptions.DefaultAdminRolesText;
    }

    private CancellationToken BeginOperation()
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        return _cts.Token;
    }

    /// <summary>Выполняет аудит по отмеченным базам.</summary>
    public async Task RunAsync()
    {
        if (IsBusy || !IsSupported)
            return;
        var targets = CheckedTargets;
        if (targets.Count == 0)
        {
            AppendLog(LocalizationManager.T("AccessAudit.NoChecked"));
            return;
        }

        var token = BeginOperation();
        try
        {
            var options = BuildOptions();
            _lastOptions = options;
            InfobaseAccessAuditStore.Save(options);

            _allFindings.Clear();
            _failedBases.Clear();
            _staleSkippedBases.Clear();
            Findings.Clear();
            SummaryText = string.Empty;
            StaleSkippedText = string.Empty;
            NotifyReportChanged();

            AppendLog(LocalizationManager.T("AccessAudit.LogStart"));

            var progress = new Progress<AccessAuditProgress>(p =>
            {
                var key = p.Step == "journal" ? "AccessAudit.LogBaseJournal" : "AccessAudit.LogBase";
                AppendLog(string.Format(LocalizationManager.T(key), p.BaseIndex, p.BaseCount, p.BaseName));
            });

            AccessAuditReport report;
            try
            {
                report = await _runner(
                    targets.Select(r => r.Infobase), options, progress, token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                AppendLog(LocalizationManager.T("AccessAudit.LogCancelled"));
                return;
            }

            foreach (var baseResult in report.Bases)
            {
                if (!baseResult.Success)
                {
                    var error = baseResult.Error ?? string.Empty;
                    _failedBases.Add((baseResult.InfobaseName, error));
                    AppendLog(string.Format(LocalizationManager.T("AccessAudit.LogBaseError"),
                        baseResult.InfobaseName, error));
                }
                else if (options.CheckStaleLogin && !baseResult.StaleLoginDataAvailable)
                {
                    // Журнал регистрации недоступен — «давно не входившие» не проверялись.
                    // Без этой оговорки пустой список читался бы как «все входили недавно».
                    _staleSkippedBases.Add(baseResult.InfobaseName);
                    AppendLog(string.Format(LocalizationManager.T("AccessAudit.LogStaleSkipped"),
                        baseResult.InfobaseName));
                }

                foreach (var finding in baseResult.Findings)
                    _allFindings.Add(new AccessAuditRow(finding));
            }

            BuildBaseFilterOptions(report);
            ApplyFilter();
            UpdateSummary(report);
            StaleSkippedText = _staleSkippedBases.Count > 0
                ? string.Format(LocalizationManager.T("AccessAudit.StaleSkippedNote"), _staleSkippedBases.Count)
                : string.Empty;
            AppendLog(string.Format(LocalizationManager.T("AccessAudit.LogDone"), _allFindings.Count));
            NotifyReportChanged();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void NotifyReportChanged()
    {
        OnPropertyChanged(nameof(HasFindings));
        OnPropertyChanged(nameof(HasReportData));
        OnPropertyChanged(nameof(HasStaleSkipped));
    }

    private void UpdateSummary(AccessAuditReport report)
    {
        var high = _allFindings.Count(r => r.Severity == AccessAuditSeverity.High);
        var warning = _allFindings.Count(r => r.Severity == AccessAuditSeverity.Warning);
        var info = _allFindings.Count(r => r.Severity == AccessAuditSeverity.Info);
        var okBases = report.Bases.Count(b => b.Success);
        SummaryText = string.Format(LocalizationManager.T("AccessAudit.Summary"),
            _allFindings.Count, high, warning, info, okBases, report.Bases.Count);
    }

    private void BuildFilterOptions()
    {
        SeverityFilterOptions.Clear();
        SeverityFilterOptions.Add(LocalizationManager.T("AccessAudit.FilterAll"));
        SeverityFilterOptions.Add(LocalizationManager.T("AccessAudit.Sev.High"));
        SeverityFilterOptions.Add(LocalizationManager.T("AccessAudit.Sev.Warning"));
        SeverityFilterOptions.Add(LocalizationManager.T("AccessAudit.Sev.Info"));

        CategoryFilterOptions.Clear();
        CategoryFilterOptions.Add(LocalizationManager.T("AccessAudit.FilterAll"));
        foreach (var category in Enum.GetValues<AccessAuditCategory>())
            CategoryFilterOptions.Add(LocalizationManager.T(AccessAuditRow.CategoryKey(category)));

        BaseFilterOptions.Clear();
        BaseFilterOptions.Add(LocalizationManager.T("AccessAudit.FilterAll"));
    }

    private void BuildBaseFilterOptions(AccessAuditReport report)
    {
        var current = BaseFilterIndex;
        BaseFilterOptions.Clear();
        BaseFilterOptions.Add(LocalizationManager.T("AccessAudit.FilterAll"));
        foreach (var baseResult in report.Bases.OrderBy(b => b.InfobaseName, StringComparer.CurrentCultureIgnoreCase))
            BaseFilterOptions.Add(baseResult.InfobaseName);
        _baseFilterIndex = current >= 0 && current < BaseFilterOptions.Count ? current : 0;
        OnPropertyChanged(nameof(BaseFilterIndex));
    }

    private void ApplyFilter()
    {
        var needle = _searchText.Trim();

        AccessAuditSeverity? severity = SeverityFilterIndex switch
        {
            1 => AccessAuditSeverity.High,
            2 => AccessAuditSeverity.Warning,
            3 => AccessAuditSeverity.Info,
            _ => null
        };

        AccessAuditCategory? category = null;
        if (CategoryFilterIndex >= 1)
        {
            var categories = Enum.GetValues<AccessAuditCategory>();
            if (CategoryFilterIndex - 1 < categories.Length)
                category = categories[CategoryFilterIndex - 1];
        }

        string? baseName = BaseFilterIndex >= 1 && BaseFilterIndex < BaseFilterOptions.Count
            ? BaseFilterOptions[BaseFilterIndex]
            : null;

        Findings.Clear();
        foreach (var row in _allFindings)
        {
            if (severity.HasValue && row.Severity != severity.Value)
                continue;
            if (category.HasValue && row.Category != category.Value)
                continue;
            if (baseName is not null && !string.Equals(row.InfobaseName, baseName, StringComparison.CurrentCultureIgnoreCase))
                continue;
            if (needle.Length > 0
                && row.UserName.IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) < 0
                && row.FullName.IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) < 0)
                continue;
            Findings.Add(row);
        }
    }

    /// <summary>Пишет отчёт CSV в указанный файл (UTF-8 с BOM, разделитель «;»).</summary>
    public void ExportCsv(string path)
    {
        var rows = new List<IReadOnlyList<string?>>
        {
            new[]
            {
                LocalizationManager.T("AccessAudit.ColBase"),
                LocalizationManager.T("AccessAudit.ColUser"),
                LocalizationManager.T("AccessAudit.ColFullName"),
                LocalizationManager.T("AccessAudit.ColCategory"),
                LocalizationManager.T("AccessAudit.ColSeverity"),
                LocalizationManager.T("AccessAudit.ColDetail")
            }
        };
        foreach (var row in _allFindings)
        {
            rows.Add(new[]
            {
                row.InfobaseName,
                row.UserName,
                row.FullName,
                row.CategoryText,
                row.SeverityText,
                row.DetailText
            });
        }

        // Честность отчёта: базы, которые не удалось прочитать, и базы, где проверка
        // «давно не входившие» не выполнялась (журнал недоступен), попадают в CSV
        // отдельными строками категории «Проверка не выполнена» — иначе отсутствие
        // находок читалось бы как «всё в порядке».
        var notChecked = LocalizationManager.T("AccessAudit.Cat.NotChecked");
        var info = LocalizationManager.T("AccessAudit.Sev.Info");
        foreach (var (name, error) in _failedBases)
        {
            rows.Add(new[]
            {
                name,
                string.Empty,
                string.Empty,
                notChecked,
                info,
                string.Format(LocalizationManager.T("AccessAudit.Detail.BaseReadError"), error)
            });
        }
        foreach (var name in _staleSkippedBases)
        {
            rows.Add(new[]
            {
                name,
                string.Empty,
                string.Empty,
                notChecked,
                info,
                LocalizationManager.T("AccessAudit.Detail.StaleSkipped")
            });
        }

        CsvExporter.WriteFile(path, rows);
    }
}

/// <summary>Строка таблицы находок аудита паролей и входов.</summary>
public sealed class AccessAuditRow
{
    public AccessAuditRow(AccessAuditFinding finding)
    {
        Finding = finding ?? throw new ArgumentNullException(nameof(finding));
    }

    public AccessAuditFinding Finding { get; }

    public string InfobaseName => Finding.InfobaseName;

    public string UserName => Finding.UserName;

    public string FullName => Finding.FullName;

    public AccessAuditCategory Category => Finding.Category;

    public AccessAuditSeverity Severity => Finding.Severity;

    public string CategoryText => LocalizationManager.T(CategoryKey(Finding.Category));

    public string SeverityText => LocalizationManager.T(SeverityKey(Finding.Severity));

    public string DetailText => BuildDetail(Finding);

    public static string CategoryKey(AccessAuditCategory category) => category switch
    {
        AccessAuditCategory.Passwordless => "AccessAudit.Cat.Passwordless",
        AccessAuditCategory.Administrator => "AccessAudit.Cat.Administrator",
        AccessAuditCategory.VisibleInList => "AccessAudit.Cat.VisibleInList",
        AccessAuditCategory.DisabledLogin => "AccessAudit.Cat.DisabledLogin",
        _ => "AccessAudit.Cat.StaleLogin"
    };

    public static string SeverityKey(AccessAuditSeverity severity) => severity switch
    {
        AccessAuditSeverity.High => "AccessAudit.Sev.High",
        AccessAuditSeverity.Warning => "AccessAudit.Sev.Warning",
        _ => "AccessAudit.Sev.Info"
    };

    private static string BuildDetail(AccessAuditFinding finding)
    {
        switch (finding.Category)
        {
            case AccessAuditCategory.Passwordless:
                return LocalizationManager.T("AccessAudit.Detail.Passwordless");
            case AccessAuditCategory.Administrator:
                var roles = finding.Roles is { Count: > 0 }
                    ? string.Join(", ", finding.Roles)
                    : "—";
                return string.Format(LocalizationManager.T("AccessAudit.Detail.Administrator"), roles);
            case AccessAuditCategory.VisibleInList:
                return LocalizationManager.T("AccessAudit.Detail.VisibleInList");
            case AccessAuditCategory.DisabledLogin:
                return LocalizationManager.T("AccessAudit.Detail.DisabledLogin");
            default:
                if (finding.LastSeenLocal is null)
                    return LocalizationManager.T("AccessAudit.Detail.StaleNever");
                return string.Format(LocalizationManager.T("AccessAudit.Detail.StaleLast"),
                    finding.LastSeenLocal.Value.ToString("g"), finding.DaysSinceLastSeen ?? 0);
        }
    }
}

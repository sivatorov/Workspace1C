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
/// ViewModel окна «Права пользователя» (пункт 4 бесплатной редакции): выбор баз,
/// чтение пользователей и их ролей через COM-коннектор, сравнение ролей двух
/// пользователей и экспорт CSV. Функция только читающая (пароли не читаются).
/// На Linux COM-коннектора нет — функция недоступна с подсказкой.
/// </summary>
public sealed class UserRightsViewModel : ViewModelBase
{
    private readonly List<ExtensionTargetRow> _allTargets;
    private readonly List<UserRightsRow> _allRows = new();
    private readonly List<UserRightsRow> _choiceRows = new();
    private readonly List<(string Name, string Error)> _failedBases = new();
    private readonly Func<IEnumerable<Infobase>, IProgress<UserRightsProgress>?, CancellationToken, Task<UserRightsReport>> _runner;
    private readonly bool? _isSupportedOverride;
    private readonly StringBuilder _log = new();
    private CancellationTokenSource? _cts;

    private string _searchText = string.Empty;
    private bool _isBusy;
    private int _userAIndex = -1;
    private int _userBIndex = -1;
    private UserRightsComparison? _comparison;
    private string _summaryText = string.Empty;

    public UserRightsViewModel(IEnumerable<Infobase> infobases, Infobase? selected = null)
        : this(infobases, selected, null, null)
    {
    }

    /// <summary>
    /// Конструктор для тестов: <paramref name="runner"/> подменяет обращение к
    /// <see cref="UserRightsService.RunAsync"/> (COM), <paramref name="isSupported"/>
    /// — проверку платформы. В боевом коде оба параметра <c>null</c>.
    /// </summary>
    internal UserRightsViewModel(
        IEnumerable<Infobase> infobases,
        Infobase? selected,
        Func<IEnumerable<Infobase>, IProgress<UserRightsProgress>?, CancellationToken, Task<UserRightsReport>>? runner,
        bool? isSupported)
    {
        _runner = runner ?? UserRightsService.RunAsync;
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
            Targets.Add(row);
        }

        if (selected is not null)
        {
            var row = _allTargets.FirstOrDefault(r => ReferenceEquals(r.Infobase, selected))
                      ?? _allTargets.FirstOrDefault(r => r.Infobase.Id == selected.Id);
            if (row is not null)
                row.IsChecked = true;
        }
    }

    /// <summary>Чтение прав через COM доступно только в Windows.</summary>
    public bool IsSupported => _isSupportedOverride ?? OperatingSystem.IsWindows();

    public string PlatformHint => IsSupported
        ? LocalizationManager.T("UserRights.Hint")
        : LocalizationManager.T("ComScript.WindowsOnly");

    public ObservableCollection<ExtensionTargetRow> Targets { get; } = new();

    /// <summary>Отфильтрованный список пользователей с ролями.</summary>
    public ObservableCollection<UserRightsRow> Rows { get; } = new();

    /// <summary>Варианты выбора пользователей для сравнения (подписи).</summary>
    public ObservableCollection<string> UserChoices { get; } = new();

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
                ApplyFilter();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
                OnPropertyChanged(nameof(CanRun));
                OnPropertyChanged(nameof(CanExport));
            }
        }
    }

    public bool IsIdle => !_isBusy;

    public bool CanRun => IsSupported && !_isBusy;

    public bool CanExport => !_isBusy && HasData;

    /// <summary>Есть что показывать/выгружать: пользователи или базы с ошибкой чтения.</summary>
    public bool HasData => _allRows.Count > 0 || _failedBases.Count > 0;

    public string LogText => _log.ToString();

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value ?? string.Empty);
    }

    public string CheckedSummary => string.Format(LocalizationManager.T("UserRights.CheckedSummary"),
        _allTargets.Count(r => r.IsChecked), _allTargets.Count);

    public IReadOnlyList<ExtensionTargetRow> CheckedTargets => _allTargets.Where(r => r.IsChecked).ToList();

    /// <summary>Индекс первого пользователя в сравнении.</summary>
    public int UserAIndex
    {
        get => _userAIndex;
        set
        {
            if (SetProperty(ref _userAIndex, value))
                RecomputeComparison();
        }
    }

    /// <summary>Индекс второго пользователя в сравнении.</summary>
    public int UserBIndex
    {
        get => _userBIndex;
        set
        {
            if (SetProperty(ref _userBIndex, value))
                RecomputeComparison();
        }
    }

    public UserRightsComparison? Comparison
    {
        get => _comparison;
        private set
        {
            if (SetProperty(ref _comparison, value))
            {
                OnPropertyChanged(nameof(HasComparison));
                OnPropertyChanged(nameof(ComparisonSummary));
                OnPropertyChanged(nameof(CommonText));
                OnPropertyChanged(nameof(LeftOnlyText));
                OnPropertyChanged(nameof(RightOnlyText));
                OnPropertyChanged(nameof(CommonGroupsText));
                OnPropertyChanged(nameof(LeftOnlyGroupsText));
                OnPropertyChanged(nameof(RightOnlyGroupsText));
            }
        }
    }

    public bool HasComparison => _comparison is not null;

    public string ComparisonSummary
    {
        get
        {
            if (_comparison is null)
                return string.Empty;
            return _comparison.Identical
                ? LocalizationManager.T("UserRights.Identical")
                : string.Format(LocalizationManager.T("UserRights.DiffCount"),
                    _comparison.LeftOnly.Count + _comparison.LeftOnlyGroups.Count,
                    _comparison.RightOnly.Count + _comparison.RightOnlyGroups.Count);
        }
    }

    public string CommonText => FormatRoles("UserRights.CommonLabel", _comparison?.Common);

    public string LeftOnlyText => FormatRoles("UserRights.LeftOnlyLabel",
        _comparison?.LeftOnly, _comparison?.LeftName);

    public string RightOnlyText => FormatRoles("UserRights.RightOnlyLabel",
        _comparison?.RightOnly, _comparison?.RightName);

    public string CommonGroupsText => FormatRoles("UserRights.CommonGroupsLabel", _comparison?.CommonGroups);

    public string LeftOnlyGroupsText => FormatRoles("UserRights.LeftOnlyGroupsLabel",
        _comparison?.LeftOnlyGroups, _comparison?.LeftName);

    public string RightOnlyGroupsText => FormatRoles("UserRights.RightOnlyGroupsLabel",
        _comparison?.RightOnlyGroups, _comparison?.RightName);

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

    private CancellationToken BeginOperation()
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        return _cts.Token;
    }

    /// <summary>Читает права пользователей по отмеченным базам.</summary>
    public async Task RunAsync()
    {
        if (IsBusy || !IsSupported)
            return;
        var targets = CheckedTargets;
        if (targets.Count == 0)
        {
            AppendLog(LocalizationManager.T("UserRights.NoChecked"));
            return;
        }

        var token = BeginOperation();
        try
        {
            _allRows.Clear();
            _choiceRows.Clear();
            _failedBases.Clear();
            Rows.Clear();
            UserChoices.Clear();
            Comparison = null;
            SummaryText = string.Empty;
            _userAIndex = -1;
            _userBIndex = -1;
            OnPropertyChanged(nameof(UserAIndex));
            OnPropertyChanged(nameof(UserBIndex));
            NotifyReportChanged();

            AppendLog(LocalizationManager.T("UserRights.LogStart"));

            var progress = new Progress<UserRightsProgress>(p =>
            {
                if (p.UserIndex > 0)
                    AppendLog(string.Format(LocalizationManager.T("UserRights.LogUser"),
                        p.UserName, p.BaseName, p.UserIndex, p.UserCount));
                else
                    AppendLog(string.Format(LocalizationManager.T("UserRights.LogBase"),
                        p.BaseIndex, p.BaseCount, p.BaseName));
            });

            UserRightsReport report;
            try
            {
                report = await _runner(targets.Select(r => r.Infobase), progress, token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                AppendLog(LocalizationManager.T("UserRights.LogCancelled"));
                return;
            }

            foreach (var baseResult in report.Bases)
            {
                if (!baseResult.Success)
                {
                    var error = baseResult.Error ?? string.Empty;
                    _failedBases.Add((baseResult.InfobaseName, error));
                    AppendLog(string.Format(LocalizationManager.T("UserRights.LogBaseError"),
                        baseResult.InfobaseName, error));
                    continue;
                }

                foreach (var user in baseResult.Users)
                    _allRows.Add(new UserRightsRow(baseResult.InfobaseName, user, baseResult.AccessGroupsAvailable));
            }

            // Подпись варианта сравнения: при нескольких базах добавляем имя базы,
            // чтобы одноимённых пользователей из разных баз можно было различить.
            var multiBase = _allRows.Select(r => r.InfobaseName)
                .Distinct(StringComparer.CurrentCultureIgnoreCase).Count() > 1;
            foreach (var row in _allRows)
            {
                row.DisplayChoice = multiBase ? $"{row.UserName} — {row.InfobaseName}" : row.UserName;
                _choiceRows.Add(row);
                UserChoices.Add(row.DisplayChoice);
            }

            ApplyFilter();
            UpdateSummary(report);
            SelectDefaultComparison();
            AppendLog(string.Format(LocalizationManager.T("UserRights.LogDone"), _allRows.Count));
            NotifyReportChanged();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void SelectDefaultComparison()
    {
        var a = _choiceRows.Count >= 1 ? 0 : -1;
        var b = _choiceRows.Count >= 2 ? 1 : a;
        _userAIndex = a;
        _userBIndex = b;
        OnPropertyChanged(nameof(UserAIndex));
        OnPropertyChanged(nameof(UserBIndex));
        RecomputeComparison();
    }

    private void RecomputeComparison()
    {
        if (_choiceRows.Count == 0 || _userAIndex < 0 || _userAIndex >= _choiceRows.Count)
        {
            Comparison = null;
            return;
        }

        var left = _choiceRows[_userAIndex];
        var right = _userBIndex >= 0 && _userBIndex < _choiceRows.Count ? _choiceRows[_userBIndex] : null;
        if (right is null)
        {
            Comparison = null;
            return;
        }

        Comparison = UserRightsComparer.Compare(
            left.DisplayChoice, left.Roles, left.AccessGroups,
            right.DisplayChoice, right.Roles, right.AccessGroups);
    }

    private void NotifyReportChanged()
    {
        OnPropertyChanged(nameof(HasData));
        OnPropertyChanged(nameof(CanExport));
    }

    private void UpdateSummary(UserRightsReport report)
    {
        var okBases = report.Bases.Count(b => b.Success);
        SummaryText = string.Format(LocalizationManager.T("UserRights.Summary"),
            _allRows.Count, okBases, report.Bases.Count);
    }

    private void ApplyFilter()
    {
        var needle = _searchText.Trim();
        Rows.Clear();
        foreach (var row in _allRows)
        {
            if (needle.Length > 0
                && row.UserName.IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) < 0
                && row.FullName.IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) < 0
                && row.RolesText.IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) < 0
                && row.AccessGroupsText.IndexOf(needle, StringComparison.CurrentCultureIgnoreCase) < 0)
                continue;
            Rows.Add(row);
        }
    }

    private static string FormatRoles(string labelKey, IReadOnlyList<string>? roles, string? name = null)
    {
        var label = name is null
            ? LocalizationManager.T(labelKey)
            : string.Format(LocalizationManager.T(labelKey), name);
        var list = roles is { Count: > 0 }
            ? string.Join(", ", roles)
            : LocalizationManager.T("UserRights.None");
        return label + ": " + list;
    }

    /// <summary>Пишет отчёт CSV в указанный файл (UTF-8 с BOM, разделитель «;»).</summary>
    public void ExportCsv(string path)
    {
        var rows = new List<IReadOnlyList<string?>>
        {
            new[]
            {
                LocalizationManager.T("UserRights.ColBase"),
                LocalizationManager.T("UserRights.ColUser"),
                LocalizationManager.T("UserRights.ColFullName"),
                LocalizationManager.T("UserRights.ColRoles"),
                LocalizationManager.T("UserRights.ColAccessGroups")
            }
        };

        foreach (var row in _allRows)
        {
            rows.Add(new[]
            {
                row.InfobaseName,
                row.UserName,
                row.FullName,
                string.Join(", ", row.Roles),
                row.AccessGroupsAvailable ? string.Join(", ", row.AccessGroups) : LocalizationManager.T("UserRights.NoBspGroups")
            });
        }

        // Честность отчёта: базы, которые не удалось прочитать, попадают отдельными
        // строками — иначе пустой список читался бы как «ролей ни у кого нет».
        foreach (var (name, error) in _failedBases)
        {
            rows.Add(new[]
            {
                name,
                string.Empty,
                string.Empty,
                string.Format(LocalizationManager.T("UserRights.Detail.BaseReadError"), error),
                string.Empty
            });
        }

        if (_comparison is { } cmp)
        {
            rows.Add(new[]
            {
                LocalizationManager.T("UserRights.CompareSection"),
                cmp.LeftName,
                cmp.RightName,
                string.Empty,
                string.Empty
            });
            rows.Add(new[]
            {
                LocalizationManager.T("UserRights.ColCommon"),
                string.Join(", ", cmp.Common),
                string.Empty,
                string.Empty,
                string.Empty
            });
            rows.Add(new[]
            {
                LocalizationManager.T("UserRights.ColLeftOnly"),
                string.Join(", ", cmp.LeftOnly),
                string.Empty,
                string.Empty,
                string.Empty
            });
            rows.Add(new[]
            {
                LocalizationManager.T("UserRights.ColRightOnly"),
                string.Join(", ", cmp.RightOnly),
                string.Empty,
                string.Empty,
                string.Empty
            });
            if (cmp.HasGroups)
            {
                rows.Add(new[]
                {
                    LocalizationManager.T("UserRights.ColCommonGroups"),
                    string.Join(", ", cmp.CommonGroups),
                    string.Empty,
                    string.Empty,
                    string.Empty
                });
                rows.Add(new[]
                {
                    LocalizationManager.T("UserRights.ColLeftOnlyGroups"),
                    string.Join(", ", cmp.LeftOnlyGroups),
                    string.Empty,
                    string.Empty,
                    string.Empty
                });
                rows.Add(new[]
                {
                    LocalizationManager.T("UserRights.ColRightOnlyGroups"),
                    string.Join(", ", cmp.RightOnlyGroups),
                    string.Empty,
                    string.Empty,
                    string.Empty
                });
            }
        }

        CsvExporter.WriteFile(path, rows);
    }
}

/// <summary>Строка таблицы «Права пользователя»: база, пользователь, полное имя, роли и группы доступа.</summary>
public sealed class UserRightsRow
{
    public UserRightsRow(string infobaseName, UserRightsUser user, bool accessGroupsAvailable = false)
    {
        InfobaseName = infobaseName ?? string.Empty;
        UserName = user?.Name ?? string.Empty;
        FullName = user?.FullName ?? string.Empty;
        Roles = user?.Roles ?? new List<string>();
        AccessGroups = user?.AccessGroups ?? new List<string>();
        AccessGroupsAvailable = accessGroupsAvailable || AccessGroups.Count > 0;
    }

    public string InfobaseName { get; }

    public string UserName { get; }

    public string FullName { get; }

    public List<string> Roles { get; }

    public List<string> AccessGroups { get; }

    /// <summary>Подсистема групп доступа БСП была обнаружена и прочитана.</summary>
    public bool AccessGroupsAvailable { get; }

    /// <summary>Роли одной строкой (для таблицы и CSV).</summary>
    public string RolesText => Roles is { Count: > 0 } ? string.Join(", ", Roles) : LocalizationManager.T("UserRights.None");

    /// <summary>Группы доступа одной строкой (для таблицы и CSV).</summary>
    public string AccessGroupsText => AccessGroups is { Count: > 0 }
        ? string.Join(", ", AccessGroups)
        : AccessGroupsAvailable
            ? LocalizationManager.T("UserRights.None")
            : LocalizationManager.T("UserRights.NoBspGroups");

    /// <summary>Количество ролей.</summary>
    public int RolesCount => Roles.Count;

    /// <summary>Подпись варианта в выборе для сравнения (заполняется во ViewModel).</summary>
    public string DisplayChoice { get; set; } = string.Empty;
}

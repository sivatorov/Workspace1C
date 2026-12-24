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
/// ViewModel окна «Экспресс-проверка базы и сервера» (пункт 2 бесплатной редакции):
/// один запуск по выбранной базе — версии платформы, службы и порты, свободное место,
/// давность резервной копии, публикации; статус «норма / внимание / проблема», что
/// измерено и что делать; HTML-отчёт. Пороги хранятся в <c>server_check.json</c>.
/// Функция только читающая.
/// </summary>
public sealed class ServerCheckViewModel : ViewModelBase
{
    private readonly List<ExtensionTargetRow> _allTargets;
    private readonly StringBuilder _log = new();
    private CancellationTokenSource? _cts;

    private ExtensionTargetRow? _selectedTarget;
    private bool _isBusy;
    private bool _hasResult;

    private string _minFreeGbText = "10";
    private string _maxBackupDaysText = "7";
    private string _serviceFiltersText = ServerCheckOptions.DefaultServiceFiltersText;

    private string _overallText = string.Empty;
    private int _overallLevel;

    public ServerCheckViewModel(IEnumerable<Infobase> infobases, Infobase? selected = null)
    {
        _allTargets = (infobases ?? Array.Empty<Infobase>())
            .Where(ib => ib is not null && ib.Connection is not null)
            .OrderBy(ib => ib.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(ib => new ExtensionTargetRow(ib))
            .ToList();

        if (selected is not null)
        {
            _selectedTarget = _allTargets.FirstOrDefault(r => ReferenceEquals(r.Infobase, selected))
                              ?? _allTargets.FirstOrDefault(r => r.Infobase.Id == selected.Id);
        }
        _selectedTarget ??= _allTargets.FirstOrDefault();

        foreach (var row in _allTargets)
            Targets.Add(row);

        LoadOptions();
    }

    public ObservableCollection<ExtensionTargetRow> Targets { get; } = new();

    public ObservableCollection<ServerCheckRow> Rows { get; } = new();

    public string Hint => LocalizationManager.T("ServerCheck.Hint");

    public ExtensionTargetRow? SelectedTarget
    {
        get => _selectedTarget;
        set => SetProperty(ref _selectedTarget, value);
    }

    public string MinFreeGbText { get => _minFreeGbText; set => SetProperty(ref _minFreeGbText, value ?? string.Empty); }

    public string MaxBackupDaysText { get => _maxBackupDaysText; set => SetProperty(ref _maxBackupDaysText, value ?? string.Empty); }

    public string ServiceFiltersText { get => _serviceFiltersText; set => SetProperty(ref _serviceFiltersText, value ?? string.Empty); }

    public string OverallText { get => _overallText; private set => SetProperty(ref _overallText, value ?? string.Empty); }

    public int OverallLevel { get => _overallLevel; private set => SetProperty(ref _overallLevel, value); }

    public bool HasResult
    {
        get => _hasResult;
        private set
        {
            if (SetProperty(ref _hasResult, value))
                OnPropertyChanged(nameof(CanExport));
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
            }
        }
    }

    public bool IsIdle => !_isBusy;

    public bool CanRun => !_isBusy && _selectedTarget is not null;

    public bool CanExport => !_isBusy && _hasResult;

    public string LogText => _log.ToString();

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

    /// <summary>Пороги из формы.</summary>
    public ServerCheckOptions BuildOptions() => new()
    {
        MinFreeSpaceGb = ParsePositive(MinFreeGbText, 10),
        MaxBackupAgeDays = ParsePositive(MaxBackupDaysText, 7),
        ServiceNameFilters = InfobaseUsersService.ParseRoles(ServiceFiltersText)
    };

    private static int ParsePositive(string? text, int fallback) =>
        int.TryParse((text ?? string.Empty).Trim(), out var value) && value > 0 ? value : fallback;

    private void LoadOptions()
    {
        var options = ServerCheckStore.Load();
        MinFreeGbText = (options.MinFreeSpaceGb > 0 ? options.MinFreeSpaceGb : 10).ToString();
        MaxBackupDaysText = (options.MaxBackupAgeDays > 0 ? options.MaxBackupAgeDays : 7).ToString();
        ServiceFiltersText = options.ServiceNameFilters is { Count: > 0 }
            ? string.Join(", ", options.ServiceNameFilters)
            : ServerCheckOptions.DefaultServiceFiltersText;
    }

    private CancellationToken BeginOperation()
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        return _cts.Token;
    }

    /// <summary>Выполняет экспресс-проверку выбранной базы.</summary>
    public async Task RunAsync()
    {
        if (IsBusy || _selectedTarget is null)
            return;
        var target = _selectedTarget;
        var token = BeginOperation();
        try
        {
            var options = BuildOptions();
            ServerCheckStore.Save(options);

            Rows.Clear();
            HasResult = false;
            OverallText = string.Empty;
            OverallLevel = 0;
            AppendLog(string.Format(LocalizationManager.T("ServerCheck.LogStart"), target.Name));

            var report = await ServerCheckService.RunAsync(target.Infobase, options, token).ConfigureAwait(true);
            foreach (var item in report.Items)
                Rows.Add(new ServerCheckRow(item));

            OverallLevel = (int)report.Overall;
            OverallText = string.Format(LocalizationManager.T("ServerCheck.Overall"),
                LocalizationManager.T(ServerCheckRow.StatusKey(report.Overall)));
            HasResult = true;
            AppendLog(string.Format(LocalizationManager.T("ServerCheck.LogDone"), Rows.Count));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Собирает HTML-отчёт по текущему результату.</summary>
    public string BuildHtmlReport()
    {
        var name = _selectedTarget?.Name ?? string.Empty;
        var title = string.Format(LocalizationManager.T("ServerCheck.ReportTitle"), name);
        var subtitle = string.Format(LocalizationManager.T("ServerCheck.ReportGenerated"),
            DateTime.Now.ToString("g"));
        var rows = Rows.Select(r => new ServerCheckHtmlRow
        {
            Title = r.Title,
            StatusText = r.StatusText,
            Measured = r.Measured,
            Advice = r.Advice,
            Level = r.Level
        }).ToList();

        return ServerCheckHtmlReport.Build(
            title, subtitle, OverallText, OverallLevel,
            LocalizationManager.T("ServerCheck.ColItem"),
            LocalizationManager.T("ServerCheck.ColStatus"),
            LocalizationManager.T("ServerCheck.ColMeasured"),
            LocalizationManager.T("ServerCheck.ColAdvice"),
            rows);
    }

    /// <summary>Пишет HTML-отчёт в файл.</summary>
    public void ExportHtml(string path) => ServerCheckHtmlReport.WriteFile(path, BuildHtmlReport());
}

/// <summary>Строка таблицы экспресс-проверки.</summary>
public sealed class ServerCheckRow
{
    public ServerCheckRow(ServerCheckItem item)
    {
        Item = item ?? throw new ArgumentNullException(nameof(item));
    }

    public ServerCheckItem Item { get; }

    public ServerCheckId Id => Item.Id;

    public ServerCheckStatus Status => Item.Status;

    public int Level => (int)Item.Status;

    public string Measured => Item.Measured;

    public string Title => LocalizationManager.T("ServerCheck.Item." + Item.Id);

    public string StatusText => LocalizationManager.T(StatusKey(Item.Status));

    public string Advice => LocalizationManager.T("ServerCheck.Advice." + Item.Id);

    public static string StatusKey(ServerCheckStatus status) => status switch
    {
        ServerCheckStatus.Problem => "ServerCheck.Status.Problem",
        ServerCheckStatus.Attention => "ServerCheck.Status.Attention",
        _ => "ServerCheck.Status.Normal"
    };
}

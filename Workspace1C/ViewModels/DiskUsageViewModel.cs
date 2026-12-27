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
/// ViewModel окна «Что заняло диск» (пункт 3 бесплатной редакции): выбор базы,
/// замер размеров (кэш 1С, журнал регистрации, каталог копий, временные файлы,
/// сама база), сравнение с прошлым снимком «было → стало», итог и экспорт CSV.
/// Функция ТОЛЬКО ЧТИТ: ничего не удаляет — только показывает, что заняло место,
/// и даёт открыть папку. Снимки хранятся в <c>disk_usage.json</c>.
/// </summary>
public sealed class DiskUsageViewModel : ViewModelBase
{
    private readonly List<ExtensionTargetRow> _allTargets;
    private readonly List<DiskUsageDiffRow> _allRows = new();
    private readonly Func<Infobase, IProgress<DiskUsageProgress>?, CancellationToken, Task<DiskUsageSnapshot>> _runner;
    private readonly StringBuilder _log = new();
    private CancellationTokenSource? _cts;

    private ExtensionTargetRow? _selectedTarget;
    private DiskUsageRow? _selectedRow;
    private bool _scanAllBases;
    private bool _isBusy;
    private bool _hasResult;

    private string _summaryText = string.Empty;
    private string _previousText = string.Empty;

    /// <summary>Колбэк для кнопки «Очистка кэша…» (открывает окно очистки кэша для выбранной базы).</summary>
    public Action<Infobase?>? OpenCacheCleanRequested { get; set; }

    public DiskUsageViewModel(IEnumerable<Infobase> infobases, Infobase? selected = null)
        : this(infobases, selected, null)
    {
    }

    /// <summary>
    /// Конструктор для тестов: <paramref name="runner"/> подменяет сбор снимка
    /// (реальные обходы каталогов в тестах не нужны). В боевом коде — null.
    /// </summary>
    internal DiskUsageViewModel(
        IEnumerable<Infobase> infobases,
        Infobase? selected,
        Func<Infobase, IProgress<DiskUsageProgress>?, CancellationToken, Task<DiskUsageSnapshot>>? runner)
    {
        _runner = runner ?? ((ib, progress, ct) => DiskUsageCollector.CollectAsync(ib, progress, ct));
        _allTargets = (infobases ?? Array.Empty<Infobase>())
            .Where(ib => ib is not null && ib.Connection is not null)
            .OrderBy(ib => ib.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(ib => new ExtensionTargetRow(ib))
            .ToList();
        foreach (var row in _allTargets)
            Targets.Add(row);

        if (selected is not null)
        {
            _selectedTarget = _allTargets.FirstOrDefault(r => ReferenceEquals(r.Infobase, selected))
                              ?? _allTargets.FirstOrDefault(r => r.Infobase.Id == selected.Id);
        }
        _selectedTarget ??= _allTargets.FirstOrDefault();
    }

    public ObservableCollection<ExtensionTargetRow> Targets { get; } = new();

    public ObservableCollection<DiskUsageRow> Rows { get; } = new();

    public string Hint => LocalizationManager.T("DiskUsage.Hint");

    public ExtensionTargetRow? SelectedTarget
    {
        get => _selectedTarget;
        set
        {
            if (SetProperty(ref _selectedTarget, value))
            {
                OnPropertyChanged(nameof(CanRun));
                OnPropertyChanged(nameof(CanOpenCacheClean));
            }
        }
    }

    /// <summary>Режим сканирования: true — «Вся система / все базы», false — только выбранная база.</summary>
    public bool ScanAllBases
    {
        get => _scanAllBases;
        set
        {
            if (SetProperty(ref _scanAllBases, value))
            {
                OnPropertyChanged(nameof(CanRun));
                OnPropertyChanged(nameof(IsSingleBaseSelectionEnabled));
            }
        }
    }

    public bool IsSingleBaseSelectionEnabled => !_scanAllBases && !_isBusy;

    public bool CanOpenCacheClean => !_isBusy && OpenCacheCleanRequested is not null;

    public void RequestOpenCacheClean()
        => OpenCacheCleanRequested?.Invoke(_scanAllBases ? null : _selectedTarget?.Infobase);

    public DiskUsageRow? SelectedRow
    {
        get => _selectedRow;
        set
        {
            if (SetProperty(ref _selectedRow, value))
                OnPropertyChanged(nameof(CanOpenFolder));
        }
    }

    public bool CanOpenFolder => !string.IsNullOrWhiteSpace(_selectedRow?.Path);

    /// <summary>Открывает каталог выбранной строки в файловом менеджере (только просмотр, ничего не удаляет).</summary>
    public bool TryOpenSelectedFolder(out string? error)
    {
        error = null;
        var path = _selectedRow?.Path;
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var dir = System.IO.Directory.Exists(path)
            ? path
            : (System.IO.File.Exists(path) ? System.IO.Path.GetDirectoryName(path) : null);
        if (string.IsNullOrWhiteSpace(dir) || !System.IO.Directory.Exists(dir))
        {
            error = string.Format(LocalizationManager.T("DiskUsage.FolderNotFound"), path);
            return false;
        }

        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = OperatingSystem.IsWindows() ? "explorer.exe" : "xdg-open",
                Arguments = OperatingSystem.IsWindows() ? $"\"{dir}\"" : $"\"{dir}\"",
                UseShellExecute = OperatingSystem.IsWindows()
            };
            System.Diagnostics.Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public string SummaryText { get => _summaryText; private set => SetProperty(ref _summaryText, value ?? string.Empty); }

    public string PreviousText { get => _previousText; private set => SetProperty(ref _previousText, value ?? string.Empty); }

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
                OnPropertyChanged(nameof(CanOpenCacheClean));
                OnPropertyChanged(nameof(IsSingleBaseSelectionEnabled));
            }
        }
    }

    public bool IsIdle => !_isBusy;

    public bool CanRun => !_isBusy && (_scanAllBases || _selectedTarget is not null);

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

    private CancellationToken BeginOperation()
    {
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        return _cts.Token;
    }

    /// <summary>Выполняет замер по выбранной базе или по всей системе (если включён режим <see cref="ScanAllBases"/>).</summary>
    public async Task RunAsync()
    {
        if (IsBusy || (!_scanAllBases && _selectedTarget is null))
            return;
        var scanAll = _scanAllBases;
        var target = _selectedTarget;
        var token = BeginOperation();
        try
        {
            Rows.Clear();
            _allRows.Clear();
            HasResult = false;
            SummaryText = string.Empty;
            PreviousText = string.Empty;
            var targetLabel = scanAll ? LocalizationManager.T("DiskUsage.AllBasesLabel") : target!.Name;
            AppendLog(string.Format(LocalizationManager.T("DiskUsage.LogStart"), targetLabel));

            var progress = new Progress<DiskUsageProgress>(p =>
                AppendLog(string.Format(LocalizationManager.T("DiskUsage.LogProgress"),
                    LocalizationManager.T("DiskUsage.Item." + ItemLabelSuffix(p.CurrentKey)), p.Done, p.Total)));

            DiskUsageSnapshot snapshot;
            try
            {
                snapshot = scanAll
                    ? await DiskUsageCollector.CollectAllAsync(_allTargets.Select(t => t.Infobase).ToList(), progress, token).ConfigureAwait(true)
                    : await _runner(target!.Infobase, progress, token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                AppendLog(LocalizationManager.T("DiskUsage.LogCancelled"));
                return;
            }

            // Прошлый снимок — до сохранения текущего (иначе «прошлым» станет сам текущий).
            var store = new DiskUsageStore();
            var previous = store.GetPrevious(snapshot.InfobaseId, snapshot);
            store.Add(snapshot);

            var diff = DiskUsageDiff.Build(previous, snapshot);
            foreach (var row in diff)
                _allRows.Add(row);
            foreach (var row in _allRows)
                Rows.Add(new DiskUsageRow(row));

            var (totalBytes, unknownCount) = DiskUsageDiff.Summarize(snapshot);
            SummaryText = string.Format(LocalizationManager.T("DiskUsage.Summary"),
                totalBytes.HasValue ? DiskFreeSpaceHelper.FormatBytes(totalBytes.Value) : "—",
                unknownCount);
            PreviousText = previous is null
                ? LocalizationManager.T("DiskUsage.NoPrevious")
                : string.Format(LocalizationManager.T("DiskUsage.PreviousSnapshot"),
                    previous.TakenAtUtc.ToLocalTime().ToString("g"));

            if (snapshot.DriveFreeBytes.HasValue && !string.IsNullOrWhiteSpace(snapshot.DriveName))
            {
                AppendLog(string.Format(LocalizationManager.T("DiskUsage.DriveFree"),
                    snapshot.DriveName, DiskFreeSpaceHelper.FormatBytes(snapshot.DriveFreeBytes.Value)));
            }

            HasResult = true;
            AppendLog(string.Format(LocalizationManager.T("DiskUsage.LogDone"), _allRows.Count));
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Открывает папку строки в проводнике/файловом менеджере (не удаление).</summary>
    public void OpenFolder(DiskUsageRow row)
    {
        if (row is null || string.IsNullOrWhiteSpace(row.Path) || !System.IO.Directory.Exists(row.Path))
        {
            AppendLog(LocalizationManager.T("DiskUsage.FolderMissing"));
            return;
        }
        CacheFolderOpener.TryOpenDirectory(row.Path);
    }

    /// <summary>Пишет отчёт CSV в указанный файл (UTF-8 с BOM, разделитель «;»).</summary>
    public void ExportCsv(string path)
    {
        var rows = new List<IReadOnlyList<string?>>
        {
            new[]
            {
                LocalizationManager.T("DiskUsage.ColSection"),
                LocalizationManager.T("DiskUsage.ColItem"),
                LocalizationManager.T("DiskUsage.ColPath"),
                LocalizationManager.T("DiskUsage.ColSize"),
                LocalizationManager.T("DiskUsage.ColPrevious"),
                LocalizationManager.T("DiskUsage.ColDelta"),
                LocalizationManager.T("DiskUsage.ColChange")
            }
        };
        foreach (var row in _allRows)
        {
            rows.Add(new[]
            {
                LocalizationManager.T(SectionLabelKey(row.Section)),
                LocalizationManager.T(row.Label),
                row.Path,
                FormatSize(row.CurrentBytes),
                FormatSize(row.PreviousBytes),
                FormatDelta(row.DeltaBytes),
                LocalizationManager.T(ChangeKey(row.Change))
            });
        }

        CsvExporter.WriteFile(path, rows);
    }

    internal static string SectionLabelKey(DiskUsageSection section) => section switch
    {
        DiskUsageSection.Cache => "DiskUsage.Section.Cache",
        DiskUsageSection.Journals => "DiskUsage.Section.Journals",
        DiskUsageSection.Copies => "DiskUsage.Section.Copies",
        DiskUsageSection.Temp => "DiskUsage.Section.Temp",
        _ => "DiskUsage.Section.Database"
    };

    internal static string ChangeKey(DiskUsageChange change) => change switch
    {
        DiskUsageChange.Grown => "DiskUsage.Change.Grown",
        DiskUsageChange.Shrunk => "DiskUsage.Change.Shrunk",
        DiskUsageChange.Same => "DiskUsage.Change.Same",
        DiskUsageChange.Added => "DiskUsage.Change.Added",
        DiskUsageChange.Removed => "DiskUsage.Change.Removed",
        _ => "DiskUsage.Change.Unknown"
    };

    /// <summary>Суффикс ключа строки для ключей локализации прогресса.</summary>
    private static string ItemLabelSuffix(string currentKey) => currentKey switch
    {
        DiskUsageCollector.CacheIbKey => "CacheIb",
        DiskUsageCollector.CacheRootsKey => "CacheRoots",
        DiskUsageCollector.JournalKey => "Journal",
        DiskUsageCollector.CopiesKey => "Copies",
        DiskUsageCollector.TempAppKey => "TempApp",
        DiskUsageCollector.TempTotalKey => "TempTotal",
        _ => "Database"
    };

    internal static string FormatSize(long? bytes) =>
        bytes.HasValue ? DiskFreeSpaceHelper.FormatBytes(bytes.Value) : "—";

    private static string FormatDelta(long? delta)
    {
        if (!delta.HasValue)
            return "—";
        var formatted = DiskFreeSpaceHelper.FormatBytes(Math.Abs(delta.Value));
        if (delta.Value > 0)
            return "+" + formatted;
        if (delta.Value < 0)
            return "−" + formatted;
        return formatted;
    }
}

/// <summary>Строка таблицы «Что заняло диск» (локализованные тексты для окна).</summary>
public sealed class DiskUsageRow
{
    public DiskUsageRow(DiskUsageDiffRow row)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
    }

    public DiskUsageDiffRow Row { get; }

    public string SectionText => LocalizationManager.T(DiskUsageViewModel.SectionLabelKey(Row.Section));

    public string Title => LocalizationManager.T(Row.Label);

    public string Path => Row.Path;

    public string SizeText => DiskUsageViewModel.FormatSize(Row.CurrentBytes);

    public string PreviousText => DiskUsageViewModel.FormatSize(Row.PreviousBytes);

    public string DeltaText => FormatDelta(Row.DeltaBytes);

    public string ChangeText => LocalizationManager.T(DiskUsageViewModel.ChangeKey(Row.Change));

    private static string FormatDelta(long? delta)
    {
        if (!delta.HasValue)
            return "—";
        var formatted = DiskFreeSpaceHelper.FormatBytes(Math.Abs(delta.Value));
        if (delta.Value > 0)
            return "+" + formatted;
        if (delta.Value < 0)
            return "−" + formatted;
        return formatted;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Workspace1C.Localization;
using Workspace1C.Models;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>
/// Экспорт/импорт командного профиля оформления (группы, теги, иконки баз — без паролей)
/// и компактный статус-индикатор (мини-дашборд) главного окна.
/// Общий код для Windows (WPF) и Linux (Avalonia).
/// </summary>
public partial class MainViewModel
{
    private ICommand? _exportTeamProfileCommand;
    private ICommand? _importTeamProfileCommand;
    private ICommand? _refreshDashboardStatusCommand;
    private string _dashboardSummaryText = string.Empty;
    private bool _dashboardHasWarnings;
    private bool _showDashboardStrip = true;
    private bool _showBaseIcons = true;
    private bool _stickyGroupHeaders;
    private bool _showFavoriteSlotColumn;
    private double _favoriteSlotColumnWidth = 28;
    private List<ConfigurationIconRule> _configurationIconRules = new();

    /// <summary>Пользовательские правила сопоставления конфигурации → значок и цвет (issue #231).</summary>
    public IReadOnlyList<ConfigurationIconRule> ConfigurationIconRules => _configurationIconRules;

    /// <summary>Список уникальных названий конфигураций из текущих баз для автоподсказки в Настройках.</summary>
    public IReadOnlyList<string> GetKnownConfigurationNames()
    {
        return Infobases
            .Select(b => b.ConfigurationName?.Trim())
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public void ApplyConfigurationIconRules(IEnumerable<ConfigurationIconRule>? rules)
    {
        _configurationIconRules = (rules ?? Array.Empty<ConfigurationIconRule>())
            .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Pattern))
            .Select(r => new ConfigurationIconRule
            {
                Pattern = r.Pattern.Trim(),
                Icon = r.Icon?.Trim() ?? string.Empty,
                Color = r.Color?.Trim() ?? string.Empty
            })
            .ToList();
        CardIconResolver.SetCustomRules(_configurationIconRules);
        OnPropertyChanged(nameof(ConfigurationIconRules));
        OnConfigurationIconRulesChanged();
    }

    partial void OnConfigurationIconRulesChanged();

    /// <summary>Показывать цветные значки баз в списке (issue #227).</summary>
    public bool ShowBaseIcons
    {
        get => _showBaseIcons;
        set
        {
            if (_showBaseIcons == value)
                return;
            _showBaseIcons = value;
            OnPropertyChanged();
        }
    }

    public void ApplyShowBaseIcons(bool show)
    {
        ShowBaseIcons = show;
        OnShowBaseIconsChanged(show);
    }

    partial void OnShowBaseIconsChanged(bool show);

    /// <summary>Фиксировать заголовки групп при прокрутке списка баз (issue #243).</summary>
    public bool StickyGroupHeaders
    {
        get => _stickyGroupHeaders;
        set
        {
            if (_stickyGroupHeaders == value)
                return;
            _stickyGroupHeaders = value;
            OnPropertyChanged();
        }
    }

    public void ApplyStickyGroupHeaders(bool enabled)
    {
        StickyGroupHeaders = enabled;
        OnStickyGroupHeadersChanged(enabled);
    }

    partial void OnStickyGroupHeadersChanged(bool enabled);

    /// <summary>Показывать отдельную колонку номера закладки (1–9) в списке баз (issue #228).</summary>
    public bool ShowFavoriteSlotColumn
    {
        get => _showFavoriteSlotColumn;
        set
        {
            if (_showFavoriteSlotColumn == value)
                return;
            _showFavoriteSlotColumn = value;
            OnPropertyChanged();
        }
    }

    public void ApplyShowFavoriteSlotColumn(bool show)
    {
        ShowFavoriteSlotColumn = show;
        OnShowFavoriteSlotColumnChanged(show);
    }

    partial void OnShowFavoriteSlotColumnChanged(bool show);

    /// <summary>Ширина колонки «Закладка» (issue #228/#249; по умолчанию 28 px).</summary>
    public double FavoriteSlotColumnWidth
    {
        get => _favoriteSlotColumnWidth > 0 ? _favoriteSlotColumnWidth : 28;
        set
        {
            var clamped = Math.Max(24, value);
            if (Math.Abs(_favoriteSlotColumnWidth - clamped) < 0.1)
                return;
            _favoriteSlotColumnWidth = clamped;
            OnPropertyChanged();
            OnFavoriteSlotColumnWidthChanged(clamped);
        }
    }

    partial void OnFavoriteSlotColumnWidthChanged(double width);

    /// <summary>Возвращает базу, закреплённую за слотом закладки 1–9 (issue #228), или null.</summary>
    public Infobase? FindInfobaseByBookmarkSlot(int number)
    {
        if (number < 1 || number > 9)
            return null;
        return Infobases.FirstOrDefault(b => b.FavoriteHotkeyNumber == number);
    }

    public ICommand ExportTeamProfileCommand =>
        _exportTeamProfileCommand ??= new RelayCommand(_ => ExecuteExportTeamProfile());

    public ICommand ImportTeamProfileCommand =>
        _importTeamProfileCommand ??= new RelayCommand(_ => ExecuteImportTeamProfile());

    public ICommand RefreshDashboardStatusCommand =>
        _refreshDashboardStatusCommand ??= new RelayCommand(_ => RefreshDashboardStatus());

    public bool ShowDashboardStrip
    {
        get => _showDashboardStrip;
        set
        {
            if (_showDashboardStrip == value)
                return;
            _showDashboardStrip = value;
            OnPropertyChanged();
            SaveDashboardStripSetting(value);
        }
    }

    public string DashboardSummaryText
    {
        get
        {
            if (string.IsNullOrEmpty(_dashboardSummaryText))
                RefreshDashboardStatus();
            return _dashboardSummaryText;
        }
        private set
        {
            if (string.Equals(_dashboardSummaryText, value, StringComparison.Ordinal))
                return;
            _dashboardSummaryText = value;
            OnPropertyChanged();
        }
    }

    public bool DashboardHasWarnings
    {
        get => _dashboardHasWarnings;
        private set
        {
            if (_dashboardHasWarnings == value)
                return;
            _dashboardHasWarnings = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Обновляет компактную сводку состояния окружения (базы, запущенные, бэкапы, диск).</summary>
    public void RefreshDashboardStatus()
    {
        try
        {
            var scenarios = AppServices.TryGetService<IBackupScenarioStore>()?.LoadAll();
            var snap = DashboardStatusService.Evaluate(Infobases, scenarios);
            DashboardHasWarnings = snap.HasWarnings;
            DashboardSummaryText = DashboardStatusService.FormatCompactSummary(snap);
        }
        catch
        {
            // Ошибка обновления мини-дашборда не должна мешать работе окна.
        }
    }

    private void ExecuteExportTeamProfile()
    {
        var dialogs = AppServices.TryGetService<IDialogService>();
        if (dialogs is null)
            return;

        var fileName = $"workspace1c-team-profile-{DateTime.Now:yyyyMMdd}.json";
        var path = dialogs.SaveFileDialog(
            LocalizationManager.T("TeamProfile.ExportTitle"),
            fileName,
            LocalizationManager.T("TeamProfile.JsonFilter"));
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            TeamProfileSyncService.ExportToFile(path, Infobases, Groups);
            dialogs.ShowInfo(
                string.Format(LocalizationManager.T("TeamProfile.ExportSuccess"), path),
                LocalizationManager.T("TeamProfile.ExportTitle"));
        }
        catch (Exception ex)
        {
            dialogs.ShowWarning(
                string.Format(LocalizationManager.T("TeamProfile.Error"), ex.Message),
                LocalizationManager.T("TeamProfile.ExportTitle"));
        }
    }

    private void ExecuteImportTeamProfile()
    {
        var dialogs = AppServices.TryGetService<IDialogService>();
        if (dialogs is null)
            return;

        var path = dialogs.OpenFileDialog(
            LocalizationManager.T("TeamProfile.ImportTitle"),
            LocalizationManager.T("TeamProfile.JsonFilter"));
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            var result = TeamProfileSyncService.ImportFromFile(path, Infobases, Groups);
            OnTeamProfileImported();
            dialogs.ShowInfo(
                string.Format(LocalizationManager.T("TeamProfile.ImportSuccess"),
                    result.UpdatedBases, result.UpdatedGroups, result.UnmatchedBases),
                LocalizationManager.T("TeamProfile.ImportTitle"));
        }
        catch (Exception ex)
        {
            dialogs.ShowWarning(
                string.Format(LocalizationManager.T("TeamProfile.Error"), ex.Message),
                LocalizationManager.T("TeamProfile.ImportTitle"));
        }
    }

    private void SaveDashboardStripSetting(bool show)
    {
        try
        {
            OnDashboardStripChanged(show);
        }
        catch
        {
            // ignore
        }
    }

    partial void OnDashboardStripChanged(bool show);
    partial void OnTeamProfileImported();
}

using System;
using System.Windows.Input;
using Workspace1C.Services;

namespace Workspace1C.ViewModels;

/// <summary>
/// Состояние интерактивной страницы «Инструменты и ПРО» (Концепт 8) — вкладка рядом с
/// «Все / Избранное / Недавние / Запущенные». Общий код для Windows (WPF) и Linux (Avalonia).
/// </summary>
public partial class MainViewModel
{
    private bool _isToolsHubOpen;
    private string _toolsHubSearchText = string.Empty;
    private string _toolsHubEditionFilter = ToolsHubCatalog.FilterAll;
    private ICommand? _showToolsHubCommand;

    /// <summary>Открыта ли вкладка «Инструменты и ПРО».</summary>
    public bool IsListModeTools
    {
        get => _isToolsHubOpen;
        set
        {
            if (_isToolsHubOpen == value)
                return;
            _isToolsHubOpen = value;
            NotifyToolsHubStateChanged();
        }
    }

    /// <summary>Виден ли список баз (любая из 4 вкладок баз, когда «Инструменты и ПРО» закрыты).</summary>
    public bool IsBasesListVisible => !_isToolsHubOpen;

    /// <summary>Видна ли таблица баз (режим Таблица И не открыта страница инструментов).</summary>
    public bool IsTableViewVisible => !_isToolsHubOpen && IsTableView;

    /// <summary>Видна ли сетка карточек баз (режим Карточки И не открыта страница инструментов).</summary>
    public bool IsCardsViewVisible => !_isToolsHubOpen && IsCardsView;

    /// <summary>Поисковый запрос на странице «Инструменты и ПРО».</summary>
    public string ToolsHubSearchText
    {
        get => _toolsHubSearchText;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_toolsHubSearchText, next, StringComparison.Ordinal))
                return;
            _toolsHubSearchText = next;
            OnPropertyChanged();
        }
    }

    /// <summary>Фильтр редакции на странице «Инструменты и ПРО»: all / free / pro.</summary>
    public string ToolsHubEditionFilter
    {
        get => _toolsHubEditionFilter;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? ToolsHubCatalog.FilterAll : value.Trim().ToLowerInvariant();
            if (string.Equals(_toolsHubEditionFilter, next, StringComparison.Ordinal))
                return;
            _toolsHubEditionFilter = next;
            OnPropertyChanged();
        }
    }

    public ICommand ShowToolsHubCommand =>
        _showToolsHubCommand ??= new RelayCommand(_ => IsListModeTools = true);

    /// <summary>Закрывает страницу инструментов при выборе любой вкладки списка баз.</summary>
    protected void CloseToolsHub()
    {
        if (!_isToolsHubOpen)
            return;
        _isToolsHubOpen = false;
        NotifyToolsHubStateChanged();
    }

    protected void NotifyViewModeVisibilityChanged()
    {
        OnPropertyChanged(nameof(IsTableViewVisible));
        OnPropertyChanged(nameof(IsCardsViewVisible));
    }

    private void NotifyToolsHubStateChanged()
    {
        OnPropertyChanged(nameof(IsListModeTools));
        OnPropertyChanged(nameof(IsBasesListVisible));
        OnPropertyChanged(nameof(IsTableViewVisible));
        OnPropertyChanged(nameof(IsCardsViewVisible));
        OnPropertyChanged(nameof(IsListModeAll));
        OnPropertyChanged(nameof(IsListModeFavorites));
        OnPropertyChanged(nameof(IsListModeRecent));
        OnPropertyChanged(nameof(IsListModeRunning));
    }

    /// <summary>Запускает инструмент по клику на карточку страницы «Инструменты и ПРО».</summary>
    public void ExecuteToolHubItem(ToolHubItem item)
    {
        if (item is null)
            return;

        if (!string.IsNullOrEmpty(item.ExternalMenuId))
        {
            UtilitiesMenuCatalog.ExecuteExternalGated(item.ExternalMenuId);
            return;
        }

        ICommand? cmd = item.Id switch
        {
            "server-check" => ServerCheckCommand,
            "tech-log" => TechLogCommand,
            "disk-usage" => DiskUsageCommand,
            "process-inspector" => ProcessInspectorCommand,
            "backup-scenarios" => ShowBackupScenariosCommand,
            "dbms-backup" => DbmsBackupCommand,
            "access-audit" => InfobaseAccessAuditCommand,
            "user-rights" => UserRightsCommand,
            "event-log" => EventLogCommand,
            "server-alerts" => ServerAlertsCommand,
            "extensions" => ExtensionsCommand,
            _ => null
        };

        if (cmd is not null && cmd.CanExecute(null))
            cmd.Execute(null);
    }
}

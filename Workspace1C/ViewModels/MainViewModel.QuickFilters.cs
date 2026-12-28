using System;
using System.Windows.Input;
using Workspace1C.Localization;
using Workspace1C.Models;

namespace Workspace1C.ViewModels;

/// <summary>
/// Быстрые фильтры списка баз по типу подключения (Все / Файловые / Серверные / Веб).
/// Общий код для Windows (WPF) и Linux (Avalonia).
/// </summary>
public partial class MainViewModel
{
    public const string ConnFilterAll = "All";
    public const string ConnFilterFile = "File";
    public const string ConnFilterServer = "Server";
    public const string ConnFilterWeb = "Web";

    private string _connectionTypeFilter = ConnFilterAll;
    private ICommand? _setConnectionTypeFilterCommand;
    private ICommand? _resetAllFiltersCommand;
    private string _cardDensity = "Normal";
    private ICommand? _setCardDensityCommand;
    private bool _compactGroupFlow = true;

    /// <summary>
    /// Текущий быстрый фильтр по типу подключения:
    /// <c>All</c>, <c>File</c>, <c>Server</c> или <c>Web</c>.
    /// </summary>
    public string ConnectionTypeFilter
    {
        get => _connectionTypeFilter;
        set
        {
            var normalized = NormalizeConnectionTypeFilter(value);
            if (string.Equals(_connectionTypeFilter, normalized, StringComparison.Ordinal))
                return;
            _connectionTypeFilter = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsConnFilterAll));
            OnPropertyChanged(nameof(IsConnFilterFile));
            OnPropertyChanged(nameof(IsConnFilterServer));
            OnPropertyChanged(nameof(IsConnFilterWeb));
            OnPropertyChanged(nameof(HasActiveConnectionTypeFilter));
            OnPropertyChanged(nameof(ConnectionTypeFilterLabel));
            NotifyActiveFiltersChanged();
            OnConnectionTypeFilterChanged();
        }
    }

    public bool HasAnyActiveFilter
    {
        get
        {
            var count = 0;
            if (HasActiveConnectionTypeFilter) count++;
            if (!string.IsNullOrWhiteSpace(SearchText)) count++;
            if (!IsListModeAll) count++;
            // Показываем полосу «Сбросить всё» только при комбинации 2+ фильтров,
            // чтобы не дублировать одиночный чип в поиске или одиночную вкладку.
            return count >= 2;
        }
    }

    public string ActiveFiltersSummary
    {
        get
        {
            var parts = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrWhiteSpace(SearchText))
                parts.Add(LocalizationManager.T("Main.ActiveFilters.SearchPrefix") + SearchText.Trim());
            if (HasActiveConnectionTypeFilter)
                parts.Add(LocalizationManager.T("Main.ActiveFilters.TypePrefix") + ConnectionTypeFilterLabel);
            if (!IsListModeAll)
            {
                var modeLabel = IsListModeFavorites
                    ? LocalizationManager.T("Main.Favorites")
                    : IsListModeRecent
                        ? LocalizationManager.T("Main.Recent")
                        : LocalizationManager.T("Main.Running");
                parts.Add(LocalizationManager.T("Main.ActiveFilters.ModePrefix") + modeLabel);
            }
            return string.Join("   •   ", parts);
        }
    }

    public void NotifyActiveFiltersChanged()
    {
        OnPropertyChanged(nameof(HasAnyActiveFilter));
        OnPropertyChanged(nameof(ActiveFiltersSummary));
    }

    public ICommand ResetAllFiltersCommand =>
        _resetAllFiltersCommand ??= new RelayCommand(_ =>
        {
            SearchText = string.Empty;
            ConnectionTypeFilter = ConnFilterAll;
            IsListModeAll = true;
            NotifyActiveFiltersChanged();
        });

    /// <summary>Плотность карточек в режиме «Карточки»: Compact, Normal, Large.</summary>
    public string CardDensity
    {
        get => _cardDensity;
        set
        {
            var norm = value?.Trim() switch
            {
                "Compact" => "Compact",
                "Large" => "Large",
                _ => "Normal"
            };
            if (string.Equals(_cardDensity, norm, StringComparison.Ordinal))
                return;
            _cardDensity = norm;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardItemWidth));
            OnPropertyChanged(nameof(IsCardDensityCompact));
            OnPropertyChanged(nameof(IsCardDensityNormal));
            OnPropertyChanged(nameof(IsCardDensityLarge));
        }
    }

    public double CardItemWidth => _cardDensity switch
    {
        "Compact" => 228,
        "Large" => 328,
        _ => 274
    };

    public bool IsCardDensityCompact
    {
        get => _cardDensity == "Compact";
        set { if (value) CardDensity = "Compact"; }
    }

    public bool IsCardDensityNormal
    {
        get => _cardDensity == "Normal";
        set { if (value) CardDensity = "Normal"; }
    }

    public bool IsCardDensityLarge
    {
        get => _cardDensity == "Large";
        set { if (value) CardDensity = "Large"; }
    }

    public ICommand SetCardDensityCommand =>
        _setCardDensityCommand ??= new RelayCommand(p => CardDensity = p?.ToString() ?? "Normal");

    /// <summary>Компактная горизонтальная укладка групп одного уровня рядом в режиме «Карточки».</summary>
    public bool CompactGroupFlow
    {
        get => _compactGroupFlow;
        set
        {
            if (_compactGroupFlow == value)
                return;
            _compactGroupFlow = value;
            OnPropertyChanged();
        }
    }

    public bool HasActiveConnectionTypeFilter => !IsConnFilterAll;

    public string ConnectionTypeFilterLabel => _connectionTypeFilter switch
    {
        ConnFilterFile => LocalizationManager.T("Main.FilterFile"),
        ConnFilterServer => LocalizationManager.T("Main.FilterServer"),
        ConnFilterWeb => LocalizationManager.T("Main.FilterWeb"),
        _ => LocalizationManager.T("Main.FilterAllTypes")
    };

    public bool IsConnFilterAll
    {
        get => string.Equals(_connectionTypeFilter, ConnFilterAll, StringComparison.Ordinal);
        set { if (value) ConnectionTypeFilter = ConnFilterAll; }
    }

    public bool IsConnFilterFile
    {
        get => string.Equals(_connectionTypeFilter, ConnFilterFile, StringComparison.Ordinal);
        set { if (value) ConnectionTypeFilter = ConnFilterFile; }
    }

    public bool IsConnFilterServer
    {
        get => string.Equals(_connectionTypeFilter, ConnFilterServer, StringComparison.Ordinal);
        set { if (value) ConnectionTypeFilter = ConnFilterServer; }
    }

    public bool IsConnFilterWeb
    {
        get => string.Equals(_connectionTypeFilter, ConnFilterWeb, StringComparison.Ordinal);
        set { if (value) ConnectionTypeFilter = ConnFilterWeb; }
    }

    public ICommand SetConnectionTypeFilterCommand =>
        _setConnectionTypeFilterCommand ??= new RelayCommand(p =>
            ConnectionTypeFilter = p?.ToString() ?? ConnFilterAll);

    /// <summary>Проверяет, проходит ли база активный быстрый фильтр по типу подключения.</summary>
    public bool MatchesConnectionTypeFilter(Infobase? ib)
        => MatchesConnectionTypeFilter(ib, _connectionTypeFilter);

    /// <summary>Чистый предикат фильтрации по типу подключения (удобен для юнит-тестов).</summary>
    public static bool MatchesConnectionTypeFilter(Infobase? ib, string? filter)
    {
        if (ib is null)
            return false;
        var norm = NormalizeConnectionTypeFilter(filter);
        if (norm == ConnFilterAll)
            return true;

        var type = ib.Connection?.Type;
        return norm switch
        {
            ConnFilterFile => type == ConnectionType.File,
            ConnFilterServer => type == ConnectionType.ClientServer,
            ConnFilterWeb => type == ConnectionType.WebServer,
            _ => true
        };
    }

    public static string NormalizeConnectionTypeFilter(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return ConnFilterAll;
        return value.Trim().ToLowerInvariant() switch
        {
            "file" => ConnFilterFile,
            "server" => ConnFilterServer,
            "web" => ConnFilterWeb,
            _ => ConnFilterAll
        };
    }

    partial void OnConnectionTypeFilterChanged();
}

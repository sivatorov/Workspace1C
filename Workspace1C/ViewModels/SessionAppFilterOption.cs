namespace Workspace1C.ViewModels;

/// <summary>
/// Issue #217 (217.1): опция мультивыбора приложений вкладки «Сеансы» окна «Серверы 1С».
/// Значение колонки «Приложение» (<c>AppId</c>) и признак «показывать»: флажок панели
/// фильтра над таблицей биндится к <see cref="IsSelected"/> (TwoWay). По умолчанию
/// приложение выбрано (фильтр не сужает таблицу). Чистый .NET — без платформенных
/// зависимостей, используется обеими оболочками (WPF/Avalonia).
/// </summary>
public sealed class SessionAppFilterOption : ViewModelBase
{
    private bool _isSelected;

    public SessionAppFilterOption(string appId, bool isSelected = true)
    {
        AppId = appId ?? string.Empty;
        _isSelected = isSelected;
    }

    /// <summary>Значение колонки «Приложение» (app-id сеанса, например «1CV8»).</summary>
    public string AppId { get; }

    /// <summary>Показывать ли сеансы этого приложения (по умолчанию — да).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

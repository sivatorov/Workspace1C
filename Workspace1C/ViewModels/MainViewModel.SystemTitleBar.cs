#if WINDOWS
using Workspace1C.Themes;

namespace Workspace1C.ViewModels;

/// <summary>
/// Настройка «Системный заголовок окна» на Windows (issue #183). До 1.0.1.133
/// галочка существовала только для Linux/Avalonia, а WPF-версия всегда рисовала
/// собственную безрамковую шапку. Теперь значение сохраняется и применяется при
/// запуске: включено — стандартная системная рамка Windows, выключено — собственная
/// тематизируемая шапка с кнопками «свернуть/развернуть/закрыть».
/// </summary>
public partial class MainViewModel
{
    private bool _useSystemTitleBar;
    private bool _systemTitleBarConfigured;

    /// <summary>
    /// Действующее значение настройки: на Windows, пока пользователь явно не трогал
    /// галочку, возвращается системная рамка (значение по умолчанию для существующих
    /// профилей), иначе — сохранённый выбор. Используется окном настроек и главным
    /// окном при выборе оформления.
    /// </summary>
    public bool UseSystemTitleBar
    {
        get => SystemTitleBarPolicy.ResolveEffective(
            _useSystemTitleBar, _systemTitleBarConfigured, isWindows: true);
        set
        {
            var current = UseSystemTitleBar;
            _useSystemTitleBar = value;
            _systemTitleBarConfigured = true;
            if (current != value)
                OnPropertyChanged(nameof(UseSystemTitleBar));
            // Отложенное сохранение: значение попадёт в settings.json вместе с
            // остальными настройками (и гарантированно — при закрытии окна).
            ScheduleSaveSettings();
        }
    }

    /// <summary>
    /// Признак «пользователь явно задавал настройку» — для сохранения в профиль.
    /// </summary>
    internal bool SystemTitleBarConfigured => _systemTitleBarConfigured;
}
#endif

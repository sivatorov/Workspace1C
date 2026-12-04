using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #198 «Автозапуск приложения после загрузки ОС», опция «Сворачивать после запуска»:
/// чистая политика <see cref="StartupMinimizePolicy"/> решает, что делать с главным окном
/// при старте. Политика не зависит от WPF/Avalonia, поэтому покрыта юнит-тестами без запуска окон.
/// </summary>
public sealed class Issue198MinimizeOnStartupTests
{
    [Fact]
    public void Decide_Disabled_DoesNothing()
    {
        // Настройка выключена — обычный показ окна, независимо от трея и блокировки.
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: false, trayAvailable: true, appLocked: false));
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: false, trayAvailable: false, appLocked: false));
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: false, trayAvailable: true, appLocked: true));
    }

    [Fact]
    public void Decide_Enabled_TrayAvailable_MinimizesToTray()
    {
        // Трей доступен — окно уходит в системный трей.
        Assert.Equal(StartupMinimizeAction.MinimizeToTray, StartupMinimizePolicy.Decide(
            minimizeOnStartup: true, trayAvailable: true, appLocked: false));
    }

    [Fact]
    public void Decide_Enabled_TrayUnavailable_MinimizesToTaskbar()
    {
        // Трей недоступен (или окно из него не вернуть) — сворачиваем в панель задач,
        // чтобы пользователь не остался с работающим, но невидимым процессом.
        Assert.Equal(StartupMinimizeAction.Minimize, StartupMinimizePolicy.Decide(
            minimizeOnStartup: true, trayAvailable: false, appLocked: false));
    }

    [Fact]
    public void Decide_AppLocked_DoesNothing_EvenWhenEnabled()
    {
        // Блокировка приложения (issue #294) важнее свёртывания: сначала пользователь
        // должен увидеть запрос пароля.
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: true, trayAvailable: true, appLocked: true));
        Assert.Equal(StartupMinimizeAction.None, StartupMinimizePolicy.Decide(
            minimizeOnStartup: true, trayAvailable: false, appLocked: true));
    }
}

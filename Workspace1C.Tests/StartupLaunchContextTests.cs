using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #216 «Запуск и перезапуск»: разбор ключа сворачивания в трей при старте
/// (<see cref="StartupLaunchContext"/>). Чистая логика — покрыта без запуска UI.
/// </summary>
public sealed class StartupLaunchContextTests
{
    [Theory]
    [InlineData("--startup-minimized")]
    [InlineData("--minimized")]
    [InlineData("--tray")]
    [InlineData("--STARTUP-MINIMIZED")]
    [InlineData("--Startup-Minimized")]
    public void RequestsMinimize_CanonicalAndAliases_ReturnTrue(string flag)
    {
        Assert.True(StartupLaunchContext.RequestsMinimize(new[] { flag }));
    }

    [Fact]
    public void RequestsMinimize_IgnoresOtherArguments()
    {
        // Обычный запуск без ключа — окно не прячем.
        Assert.False(StartupLaunchContext.RequestsMinimize(new[] { "--run", "МояБаза", "--json" }));
        Assert.False(StartupLaunchContext.RequestsMinimize(new[] { "профиль", "что-то" }));
    }

    [Fact]
    public void RequestsMinimize_NullOrEmpty_ReturnFalse()
    {
        Assert.False(StartupLaunchContext.RequestsMinimize(null));
        Assert.False(StartupLaunchContext.RequestsMinimize(new string[0]));
        Assert.False(StartupLaunchContext.RequestsMinimize(new[] { "", "   " }));
    }

    [Fact]
    public void RequestsMinimize_FlagAmongOthers_ReturnTrue()
    {
        // Ключ можно ставить в любом месте командной строки ярлыка.
        Assert.True(StartupLaunchContext.RequestsMinimize(
            new[] { "--profile", "default", "--startup-minimized" }));
    }

    [Fact]
    public void Initialize_SetsContext_AndRelaunchArgument()
    {
        StartupLaunchContext.Reset();
        Assert.False(StartupLaunchContext.RequestsStartupMinimize);
        Assert.Null(StartupLaunchContext.RelaunchArgument);

        StartupLaunchContext.Initialize(new[] { "--startup-minimized" });
        Assert.True(StartupLaunchContext.RequestsStartupMinimize);
        Assert.Equal(StartupLaunchContext.MinimizeFlag, StartupLaunchContext.RelaunchArgument);

        StartupLaunchContext.Reset();
        Assert.False(StartupLaunchContext.RequestsStartupMinimize);
    }
}

using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #216: построитель командной строки записи автозапуска
/// (<see cref="AutoStartCommandLine"/>). Ключ сворачивания добавляется только по флагу.
/// </summary>
public sealed class AutoStartCommandLineTests
{
    [Fact]
    public void Windows_WithoutMinimize_NoFlag()
    {
        var value = AutoStartCommandLine.BuildWindows(@"C:\Apps\Workspace1C.exe", startMinimized: false);
        Assert.Equal("\"C:\\Apps\\Workspace1C.exe\"", value);
        Assert.DoesNotContain(StartupLaunchContext.MinimizeFlag, value);
    }

    [Fact]
    public void Windows_WithMinimize_AddsFlag()
    {
        var value = AutoStartCommandLine.BuildWindows(@"C:\Apps\Workspace1C.exe", startMinimized: true);
        Assert.Equal($"\"C:\\Apps\\Workspace1C.exe\" {StartupLaunchContext.MinimizeFlag}", value);
    }

    [Fact]
    public void Desktop_WithoutMinimize_NoFlag()
    {
        var value = AutoStartCommandLine.BuildDesktop("/opt/workspace1c/Workspace1C", startMinimized: false);
        Assert.Equal("\"/opt/workspace1c/Workspace1C\"", value);
        Assert.DoesNotContain(StartupLaunchContext.MinimizeFlag, value);
    }

    [Fact]
    public void Desktop_WithMinimize_AddsFlag()
    {
        var value = AutoStartCommandLine.BuildDesktop("/opt/workspace1c/Workspace1C", startMinimized: true);
        Assert.Equal($"\"/opt/workspace1c/Workspace1C\" {StartupLaunchContext.MinimizeFlag}", value);
    }

    [Fact]
    public void PathsWithSpaces_AreQuoted()
    {
        var windows = AutoStartCommandLine.BuildWindows(@"C:\Program Files\Workspace 1C\Workspace1C.exe", true);
        Assert.StartsWith("\"C:\\Program Files\\Workspace 1C\\Workspace1C.exe\"", windows, System.StringComparison.Ordinal);

        var desktop = AutoStartCommandLine.BuildDesktop("/home/user/My Apps/Workspace1C", false);
        Assert.Equal("\"/home/user/My Apps/Workspace1C\"", desktop);
    }
}

using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #179 (продолжение): при включённой системной рамке в тёмной теме заголовок
/// окна оставался белым — DWM не получал <c>DWMWA_USE_IMMERSIVE_DARK_MODE</c>.
/// Проверяется политика тёмного заголовка, применение атрибута к главному и дочерним
/// окнам, перестановка при смене темы, а также единый выбор режима рамки у диалогов
/// (<see cref="SystemTitleBarPolicy"/>) и отсутствие смещения кнопок из-за остаточного
/// системного каркаса (<c>WindowStyle=None</c> в безрамковом режиме).
/// </summary>
public sealed class Issue179DarkCaptionTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Workspace1C.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var path = Path.Combine(new[] { FindRepoRoot() }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), $"Файл проекта не найден: {path}");
        return File.ReadAllText(path);
    }

    // ===================== Политика =====================

    [Fact]
    public void Policy_DarkCaptionOnlyForDarkThemeWithSystemFrame()
    {
        Assert.True(WindowCaptionTheme.ShouldUseDarkCaption(darkTheme: true, systemFrameEnabled: true));
        Assert.False(WindowCaptionTheme.ShouldUseDarkCaption(darkTheme: true, systemFrameEnabled: false));
        Assert.False(WindowCaptionTheme.ShouldUseDarkCaption(darkTheme: false, systemFrameEnabled: true));
        Assert.False(WindowCaptionTheme.ShouldUseDarkCaption(darkTheme: false, systemFrameEnabled: false));
    }

    [Fact]
    public void Policy_AttributeValue_IsOneOrZero()
    {
        Assert.Equal(1, WindowCaptionTheme.ResolveAttributeValue(darkTheme: true, systemFrameEnabled: true));
        Assert.Equal(0, WindowCaptionTheme.ResolveAttributeValue(darkTheme: false, systemFrameEnabled: true));
        Assert.Equal(0, WindowCaptionTheme.ResolveAttributeValue(darkTheme: true, systemFrameEnabled: false));
    }

    // ===================== WPF / DWM =====================

    [Fact]
    public void WpfHelper_AppliesImmersiveDarkMode_WithLegacyFallback()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("DwmUseImmersiveDarkMode = 20", code, StringComparison.Ordinal);
        Assert.Contains("DwmUseImmersiveDarkModeLegacy = 19", code, StringComparison.Ordinal);
        Assert.Contains("ApplySystemCaptionTheme", code, StringComparison.Ordinal);
        Assert.Contains("WindowCaptionTheme.ResolveAttributeValue", code, StringComparison.Ordinal);
        Assert.Contains("ThemeManager.DarkThemeName", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_ReappliesCaptionThemeToAllWindowsOnThemeChange()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("ThemeManager.ThemeChanged", code, StringComparison.Ordinal);
        Assert.Contains("ApplySystemCaptionThemeToAllWindows", code, StringComparison.Ordinal);
        Assert.Contains("Application.Current.Windows", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_AppliesCaptionThemeToMainAndChildWindows()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Главное окно (ветка MainWindow) и дочерние окна с системной рамкой.
        Assert.Contains("if (UseSystemTitleBar)\n                    ApplySystemCaptionTheme(window);",
            code.Replace("\r\n", "\n"), StringComparison.Ordinal);
        Assert.Contains("ApplySystemCaptionTheme(window);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMainWindow_AppliesCaptionThemeAndUsesNoneWindowStyle()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        Assert.Contains("WindowChromeHelper.ApplySystemCaptionTheme(this)", code, StringComparison.Ordinal);
        // Безрамковый режим: WindowStyle=None обязателен, иначе кнопки смещаются.
        Assert.Contains("WindowStyle = WindowStyle.None", code, StringComparison.Ordinal);
        Assert.Contains("WindowStyle=\"None\"", xaml, StringComparison.Ordinal);
        // Системная рамка возвращает стандартный каркас.
        Assert.Contains("WindowStyle = WindowStyle.SingleBorderWindow", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfDialogChrome_SetsNoneWindowStyle()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("window.WindowStyle = WindowStyle.None", code, StringComparison.Ordinal);
    }

    // ===================== Avalonia: единый режим рамки =====================

    [Fact]
    public void AvaloniaDialogs_UseSystemTitleBarPolicy()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        Assert.Contains("SystemTitleBarPolicy.ResolveEffective", code, StringComparison.Ordinal);
        Assert.Contains("settings.SystemTitleBarConfigured", code, StringComparison.Ordinal);
        // Прямое чтение настройки больше не используется для выбора режима.
        Assert.DoesNotContain(".LoadSettings().UseSystemTitleBar", code, StringComparison.Ordinal);
    }
}

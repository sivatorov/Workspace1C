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

    [Fact]
    public void Policy_DarkThemeWithSystemFrame_ResolvesDarkThemeColors()
    {
        var scheme = new Workspace1C.Models.ColorScheme();

        var caption = WindowCaptionTheme.ResolveCaptionColor(
            darkTheme: true, systemFrameEnabled: true, scheme);
        var text = WindowCaptionTheme.ResolveTextColor(
            darkTheme: true, systemFrameEnabled: true, scheme);
        var border = WindowCaptionTheme.ResolveBorderColor(
            darkTheme: true, systemFrameEnabled: true, scheme);

        Assert.True(caption.HasValue);
        Assert.True(caption.IsDark);
        Assert.Equal("#0F172A", caption.ToHex());
        // Текст на тёмном заголовке — светлый, рамка — из тёмной палитры.
        Assert.False(text.IsDark);
        Assert.Equal("#F1F5F9", text.ToHex());
        Assert.Equal("#334155", border.ToHex());
    }

    [Fact]
    public void Policy_LightThemeWithSystemFrame_ResolvesLightThemeColors()
    {
        var scheme = new Workspace1C.Models.ColorScheme();

        var caption = WindowCaptionTheme.ResolveCaptionColor(
            darkTheme: false, systemFrameEnabled: true, scheme);
        var text = WindowCaptionTheme.ResolveTextColor(
            darkTheme: false, systemFrameEnabled: true, scheme);
        var border = WindowCaptionTheme.ResolveBorderColor(
            darkTheme: false, systemFrameEnabled: true, scheme);

        Assert.True(caption.HasValue);
        Assert.False(caption.IsDark);
        Assert.Equal("#F1F5F9", caption.ToHex());
        Assert.True(text.IsDark);
        Assert.Equal("#E2E8F0", border.ToHex());
    }

    [Fact]
    public void Policy_WithoutSystemFrame_DoesNotApplyCaptionAttributes()
    {
        var scheme = new Workspace1C.Models.ColorScheme();

        Assert.False(WindowCaptionTheme.ShouldApplyCaptionAttributes(systemFrameEnabled: false));
        Assert.True(WindowCaptionTheme.ShouldApplyCaptionAttributes(systemFrameEnabled: true));
        // Собственная шапка: системного заголовка нет — атрибуты не переопределяются.
        Assert.Equal(WindowCaptionColor.NoOverride,
            WindowCaptionTheme.ResolveCaptionColor(true, systemFrameEnabled: false, scheme));
        Assert.Equal(WindowCaptionColor.NoOverride,
            WindowCaptionTheme.ResolveTextColor(true, systemFrameEnabled: false, scheme));
        Assert.Equal(WindowCaptionColor.NoOverride,
            WindowCaptionTheme.ResolveBorderColor(false, systemFrameEnabled: false, scheme));
    }

    [Fact]
    public void Policy_ColorRef_UsesDwmByteOrder()
    {
        // DWM ждёт COLORREF 0x00BBGGRR, а не RGB.
        var color = WindowCaptionColor.FromRgb(0x11, 0x22, 0x33);
        Assert.Equal(0x00332211u, color.ToColorRef());
        Assert.Equal(WindowCaptionColor.ColorNone, WindowCaptionColor.NoOverride.ToColorRef());

        Assert.True(WindowCaptionColor.TryParse("#112233", out var parsed));
        Assert.Equal(color, parsed);
        Assert.True(WindowCaptionColor.TryParse("#FF112233", out var withAlpha));
        Assert.Equal(color, withAlpha);
        Assert.False(WindowCaptionColor.TryParse("not-a-color", out _));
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
    public void WpfHelper_AppliesCaptionColorsAndReappliesOnDwmMessages()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Issue #179: цвета заголовка/текста/рамки Windows 11 22000+.
        Assert.Contains("DwmCaptionColor = 35", code, StringComparison.Ordinal);
        Assert.Contains("DwmTextColor = 36", code, StringComparison.Ordinal);
        Assert.Contains("DwmBorderColor = 34", code, StringComparison.Ordinal);
        Assert.Contains("WindowCaptionTheme.ResolveCaptionColor", code, StringComparison.Ordinal);
        Assert.Contains("WindowCaptionTheme.ResolveTextColor", code, StringComparison.Ordinal);
        Assert.Contains("WindowCaptionTheme.ResolveBorderColor", code, StringComparison.Ordinal);
        Assert.Contains("DwmSetWindowAttribute", code, StringComparison.Ordinal);

        // Переустановка caption-атрибутов после смены системной темы/композиции.
        Assert.Contains("WmThemeChanged", code, StringComparison.Ordinal);
        Assert.Contains("WmDwmCompositionChanged", code, StringComparison.Ordinal);
        Assert.Contains("EnsureCaptionThemeMessageHook", code, StringComparison.Ordinal);
        var hookBody = ExtractMethod(code, "private static void EnsureCaptionThemeMessageHook");
        Assert.Contains("WmThemeChanged", hookBody, StringComparison.Ordinal);
        Assert.Contains("WmDwmCompositionChanged", hookBody, StringComparison.Ordinal);
        Assert.Contains("ApplySystemCaptionTheme(window)", hookBody, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMainWindow_AppliesCaptionThemeImmediatelyAndOnStateChanges()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml.cs");

        // Сразу после появления HWND — до первой отрисовки caption.
        var sourceInitialized = ExtractMethod(code, "private void OnWindowSourceInitialized");
        Assert.Contains("ApplySystemCaptionTheme(this)", sourceInitialized, StringComparison.Ordinal);

        // После смены состояния и при активации — защита от «плющит/белеет».
        var stateChanged = ExtractMethod(code, "private void OnWindowStateChanged");
        Assert.Contains("ApplySystemCaptionTheme(this)", stateChanged, StringComparison.Ordinal);
        Assert.Contains("ApplySystemCaptionTheme(this)", code, StringComparison.Ordinal);

        // В ApplySystemTitleBarMode — только при уже созданном HWND.
        var mode = ExtractMethod(code, "private void ApplySystemTitleBarMode");
        Assert.Contains("WindowInteropHelper(this).Handle != IntPtr.Zero", mode, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfHelper_RepeatedCaptionApplicationIsSafe()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Повторное применение не роняет окно: исключения DWM перехватываются,
        // ошибки логируются один раз (Interlocked), хук ставится идемпотентно.
        Assert.Contains("Interlocked.Exchange", code, StringComparison.Ordinal);
        Assert.Contains("CaptionHooks.TryGetValue", code, StringComparison.Ordinal);
        Assert.Contains("DwmSetWindowAttribute", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfDialogChrome_SetsNoneWindowStyle()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("window.WindowStyle = WindowStyle.None", code, StringComparison.Ordinal);
    }

    private static string ExtractMethod(string code, string signature)
    {
        int start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Не найден метод: {signature}");
        int brace = code.IndexOf('{', start);
        Assert.True(brace >= 0, $"Не найдено тело метода: {signature}");
        int depth = 0;
        for (int i = brace; i < code.Length; i++)
        {
            if (code[i] == '{')
                depth++;
            else if (code[i] == '}')
            {
                depth--;
                if (depth == 0)
                    return code[start..(i + 1)];
            }
        }
        return code[start..];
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

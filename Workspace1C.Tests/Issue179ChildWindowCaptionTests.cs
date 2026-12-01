using System;
using System.IO;
using System.Linq;
using Workspace1C;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #179 (вторая часть, 1.0.1.140): у основного окна тёмный системный заголовок
/// подтверждён, но у дочерних окон при открытии на время появлялся белый заголовок.
/// Причина — caption-атрибуты DWM применялись на <c>Loaded</c>/<c>OnOpened</c>, то есть
/// уже после первого показа окна.
/// <para>
/// Исправление: раннее применение на <c>SourceInitialized</c> (HWND есть, окно ещё не
/// видимо) через attached-поведение <c>WindowChromeHelper.CaptionThemeEnabled</c>,
/// неявный стиль <c>Window</c> в <c>App.xaml</c> и вызов из <c>WpfUi.SetupWindow</c>;
/// в Avalonia — гейтинг прозрачности первого кадра и применение в <c>OnOpened</c>.
/// Переустановка на <c>Activated</c>/<c>StateChanged</c>/<c>WM_NCACTIVATE</c> без
/// <c>RedrawWindow</c>/<c>DwmFlush</c> (регресс #185).
/// </para>
/// UI-дерево не поднимается — проверяются политика и source-гварды, как в
/// <c>Issue179DarkCaptionTests</c>/<c>Issue179WindowTitleBarTests</c>.
/// </summary>
public sealed class Issue179ChildWindowCaptionTests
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

    // ===================== Политика раннего применения =====================

    [Fact]
    public void Policy_DarkCaptionIsReadyBeforeWindowIsShown()
    {
        // Атрибуты применяются только окнам с системной рамкой; в тёмной теме
        // решение детерминировано и не зависит от момента вызова (SourceInitialized
        // или Loaded) — поэтому раннее применение безопасно.
        Assert.True(WindowCaptionTheme.ShouldApplyCaptionAttributes(systemFrameEnabled: true));
        Assert.Equal(1, WindowCaptionTheme.ResolveAttributeValue(darkTheme: true, systemFrameEnabled: true));

        var scheme = new Workspace1C.Models.ColorScheme();
        var caption = WindowCaptionTheme.ResolveCaptionColor(true, true, scheme);
        Assert.True(caption.HasValue);
        Assert.True(caption.IsDark);
    }

    [Fact]
    public void Policy_CustomTitleBar_DoesNotNeedEarlyCaption()
    {
        // Собственная безрамковая шапка: системного заголовка нет, раннее применение
        // не требуется и атрибуты не переопределяются.
        Assert.False(WindowCaptionTheme.ShouldApplyCaptionAttributes(systemFrameEnabled: false));
        Assert.Equal(WindowCaptionColor.NoOverride,
            WindowCaptionTheme.ResolveCaptionColor(true, systemFrameEnabled: false));
    }

    // ===================== WPF: раннее применение =====================

    [Fact]
    public void Wpf_AttachedBehavior_AppliesCaptionThemeOnSourceInitialized()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("CaptionThemeEnabledProperty", code, StringComparison.Ordinal);
        Assert.Contains("SetCaptionThemeEnabled", code, StringComparison.Ordinal);
        Assert.Contains("OnCaptionThemeEnabledChanged", code, StringComparison.Ordinal);
        Assert.Contains("EnsureCaptionThemeApplied", code, StringComparison.Ordinal);

        var ensure = ExtractMethod(code, "public static void EnsureCaptionThemeApplied(Window window)");
        // SourceInitialized — HWND уже создан, окно ещё не видимо: до первого показа.
        Assert.Contains("window.SourceInitialized += (_, _) => ApplySystemCaptionTheme(window)",
            ensure, StringComparison.Ordinal);
        // Если HWND уже есть (кодовое окно после Show) — применяем немедленно.
        Assert.Contains("new WindowInteropHelper(window).Handle != IntPtr.Zero", ensure,
            StringComparison.Ordinal);
        Assert.Contains("ApplySystemCaptionTheme(window)", ensure, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_GlobalWindowStyle_EnablesCaptionThemeForAllXamlWindows()
    {
        var app = ReadProjectFile("Workspace1C", "App.xaml");

        // Неявный стиль Window покрывает все XAML-диалоги без правки каждого файла.
        Assert.Contains("<Style TargetType=\"{x:Type Window}\">", app, StringComparison.Ordinal);
        Assert.Contains("local:WindowChromeHelper.CaptionThemeEnabled", app, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_CodeBuiltWindows_EnableCaptionThemeThroughSetupWindow()
    {
        var wpfUi = ReadProjectFile("Workspace1C", "Views", "WpfUi.cs");

        // Окна, собираемые кодом, подключаются тем же идемпотентным помощником.
        Assert.Contains("WindowChromeHelper.EnsureCaptionThemeApplied(window)",
            wpfUi, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_Loaded_IsOnlyFallbackForUnstyledCodeWindows()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        var loaded = ExtractMethod(code, "private static void OnWindowLoaded(object sender, RoutedEventArgs e)");
        Assert.Contains("EnsureCaptionThemeApplied(window)", loaded, StringComparison.Ordinal);
        // Раннее применение уже сделано на SourceInitialized — Loaded лишь страховка.
        Assert.Contains("window.SourceInitialized", code, StringComparison.Ordinal);
    }

    // ===================== WPF: переустановка на активации =====================

    [Fact]
    public void Wpf_ReappliesCaptionOnActivationAndStateChange()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var ensure = ExtractMethod(code, "public static void EnsureCaptionThemeApplied(Window window)");

        Assert.Contains("window.Activated += (_, _) => ApplySystemCaptionTheme(window)",
            ensure, StringComparison.Ordinal);
        Assert.Contains("window.StateChanged += (_, _) => ApplySystemCaptionTheme(window)",
            ensure, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_MessageHook_ReappliesOnNcActivateThemeAndCompositionChange()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("WmNcActivate = 0x0086", code, StringComparison.Ordinal);
        var hook = ExtractMethod(code, "private static void EnsureCaptionThemeMessageHook(Window window, IntPtr hwnd)");
        Assert.Contains("WmThemeChanged", hook, StringComparison.Ordinal);
        Assert.Contains("WmDwmCompositionChanged", hook, StringComparison.Ordinal);
        Assert.Contains("WmNcActivate", hook, StringComparison.Ordinal);
        Assert.Contains("ApplySystemCaptionTheme(window)", hook, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_SubscriptionIsIdempotent()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var ensure = ExtractMethod(code, "public static void EnsureCaptionThemeApplied(Window window)");

        // Флаги состояния не дают подписаться/поставить хук дважды.
        Assert.Contains("SourceInitializedHooked", ensure, StringComparison.Ordinal);
        Assert.Contains("WindowEventsHooked", ensure, StringComparison.Ordinal);
        Assert.Contains("MessageHookInstalled", code, StringComparison.Ordinal);
        Assert.Contains("CaptionHooks.TryGetValue", code, StringComparison.Ordinal);
        Assert.Contains("CaptionHooks.GetValue", code, StringComparison.Ordinal);
    }

    // ===================== Регресс #185: без пересоздания композиции =====================

    [Fact]
    public void CaptionReapply_DoesNotRedrawOrFlushComposition()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        var ensure = ExtractMethod(code, "public static void EnsureCaptionThemeApplied(Window window)");
        var apply = ExtractMethod(code, "public static void ApplySystemCaptionTheme(Window window)");
        var hook = ExtractMethod(code, "private static void EnsureCaptionThemeMessageHook(Window window, IntPtr hwnd)");

        foreach (var body in new[] { ensure, apply, hook })
        {
            // Проверяются именно вызовы, а не упоминания в комментариях.
            Assert.DoesNotContain("RedrawWindow(", body, StringComparison.Ordinal);
            Assert.DoesNotContain("DwmFlush(", body, StringComparison.Ordinal);
            Assert.DoesNotContain("RefreshWindowComposition(", body, StringComparison.Ordinal);
        }
    }

    // ===================== Avalonia: паритет =====================

    [Fact]
    public void Avalonia_Dialogs_PrepareEarlyApplyAndRevealOnOpened()
    {
        var modal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        // Ранняя подготовка — в конструкторе (до показа окна).
        Assert.Contains("AvaloniaWindowCaptionTheme.PrepareEarlyApply(this, useSystemTitleBar)",
            modal, StringComparison.Ordinal);
        Assert.Contains("AvaloniaWindowCaptionTheme.EnsureApplied(this)", modal, StringComparison.Ordinal);

        // Применение и снятие гейтинга — в OnOpened, до первой отрисовки.
        var onOpened = ExtractMethod(modal, "protected override void OnOpened(EventArgs e)");
        Assert.Contains("AvaloniaWindowCaptionTheme.ApplyAndReveal(this)", onOpened,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_CaptionTheme_GatesFirstFrameAndReapplies()
    {
        var code = ReadProjectFile("Workspace1C", "Services", "AvaloniaWindowCaptionTheme.cs");

        Assert.Contains("public static void PrepareEarlyApply", code, StringComparison.Ordinal);
        Assert.Contains("public static void ApplyAndReveal", code, StringComparison.Ordinal);
        Assert.Contains("public static void EnsureApplied", code, StringComparison.Ordinal);

        // Гейтинг первого кадра: окно прозрачно до применения DWM-атрибутов.
        var prepare = ExtractMethod(code, "public static void PrepareEarlyApply(Window window, bool systemFrameEnabled)");
        Assert.Contains("OperatingSystem.IsWindows()", prepare, StringComparison.Ordinal);
        Assert.Contains("window.Opacity = 0", prepare, StringComparison.Ordinal);

        var reveal = ExtractMethod(code, "public static void ApplyAndReveal(Window window)");
        Assert.Contains("Apply(window)", reveal, StringComparison.Ordinal);
        Assert.Contains("DispatcherPriority.Render", reveal, StringComparison.Ordinal);
        Assert.Contains("window.Opacity", reveal, StringComparison.Ordinal);

        // Переустановка на активации и смене состояния (в Avalonia нет StateChanged).
        var ensure = ExtractMethod(code, "public static void EnsureApplied(Window window)");
        Assert.Contains("window.Activated", ensure, StringComparison.Ordinal);
        Assert.Contains("WindowStateProperty", ensure, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_MainWindow_EnablesCaptionThemeReapply()
    {
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");

        Assert.Contains("AvaloniaWindowCaptionTheme.EnsureApplied(this)", main, StringComparison.Ordinal);
        // Смена темы перекрашивает заголовок главного окна (уже было в 1.0.1.139).
        Assert.Contains("AvaloniaWindowCaptionTheme.Apply(this)", main, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_CaptionTheme_StaysNoOpOffWindows()
    {
        var code = ReadProjectFile("Workspace1C", "Services", "AvaloniaWindowCaptionTheme.cs");

        // На Linux DWM-атрибуты не применяются: no-op в Apply и в гейтинге.
        var apply = ExtractMethod(code, "public static void Apply(Window window)");
        Assert.Contains("if (!OperatingSystem.IsWindows())", apply, StringComparison.Ordinal);
        var prepare = ExtractMethod(code, "public static void PrepareEarlyApply(Window window, bool systemFrameEnabled)");
        Assert.Contains("if (!OperatingSystem.IsWindows() || !systemFrameEnabled)", prepare,
            StringComparison.Ordinal);
    }
}

using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #179, вторая итерация (1.0.1.141): после 1.0.1.140 белая вспышка системного
/// заголовка дочерних окон осталась (комментарий ArtyoZ от 01.12.2026: «Нет, не
/// исправлено. Та же проблема, те же окна»).
/// <para>
/// Найденная причина: неявный стиль <c>TargetType="{x:Type Window}"</c> из
/// <c>App.xaml</c> в WPF применяется только к экземплярам ровно типа
/// <c>System.Windows.Window</c> — неявный стиль ищется по точному типу
/// (<c>FrameworkElement.FindImplicitStyleResource(this, this.GetType())</c>), без
/// обхода базовых типов. Все XAML-диалоги — производные классы, поэтому
/// attached-поведение <c>CaptionThemeEnabled</c> к ним не подключалось, и
/// caption-тема применялась только на <c>Loaded</c> (класс-обработчик) — уже после
/// первого кадра: заголовок на время оставался белым, затем темнел.
/// </para>
/// <para>
/// Исправление: стили с <c>CaptionThemeEnabled=true</c> регистрируются программно
/// для каждого конкретного типа окна (<c>RegisterCaptionThemeStyles</c>), поэтому
/// раннее применение на <c>SourceInitialized</c> (до <c>ShowWindow</c>) работает для
/// всех дочерних окон; в хуке сообщений добавлены <c>WM_NCCALCSIZE</c>/<c>WM_NCPAINT</c>
/// для самого первого кадра, фон окна выставляется из темы до показа. В Avalonia
/// окна вне <c>ModalWindowBase</c> подключаются общим <c>Attach</c> (фон из темы до
/// показа, применение на <c>Opened</c> — самое раннее доступное событие с handle).
/// </para>
/// UI-дерево не поднимается: проверяются политика, source-гварды и отсутствие
/// «поздних» единственных точек применения, как в <c>Issue179ChildWindowCaptionTests</c>.
/// </summary>
public sealed class Issue179ChildWindowCaptionEarlyTests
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

    // ===================== WPF: поведение подключается для всех типов окон =====================

    [Fact]
    public void Wpf_CaptionThemeStyles_AreRegisteredForEveryConcreteWindowType()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Неявный стиль Window из App.xaml покрывает только экземпляры ровно Window:
        // производные окна получают стиль программно, для своего конкретного типа.
        var register = ExtractMethod(code, "private static void RegisterCaptionThemeStyles()");
        Assert.Contains("typeof(Window).IsAssignableFrom(type)", register, StringComparison.Ordinal);
        Assert.Contains("EnsureCaptionThemeStyle(resources, type)", register, StringComparison.Ordinal);
        Assert.Contains("EnsureCaptionThemeStyle(resources, typeof(Window))", register,
            StringComparison.Ordinal);

        var ensureStyle = ExtractMethod(code,
            "private static void EnsureCaptionThemeStyle(ResourceDictionary resources, Type windowType)");
        Assert.Contains("new Style(windowType)", ensureStyle, StringComparison.Ordinal);
        Assert.Contains("CaptionThemeEnabledProperty", ensureStyle, StringComparison.Ordinal);
        Assert.Contains("resources.Contains(windowType)", ensureStyle, StringComparison.Ordinal);

        // Регистрация вызывается из общего места запуска, до показа первого окна.
        var global = ExtractMethod(code, "public static void RegisterGlobalWindowStyling()");
        Assert.Contains("RegisterCaptionThemeStyles();", global, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_Registration_IsIdempotentAndDoesNotOverwriteExistingStyles()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var ensureStyle = ExtractMethod(code,
            "private static void EnsureCaptionThemeStyle(ResourceDictionary resources, Type windowType)");

        // Существующий стиль (Window из App.xaml) не перетирается — иначе потерялись
        // бы другие сеттеры; повторная регистрация ничего не дублирует.
        Assert.Contains("if (resources.Contains(windowType))", ensureStyle, StringComparison.Ordinal);
        Assert.Contains("return;", ensureStyle, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_AppXamlStyle_IsDocumentedAsExactTypeOnly()
    {
        var app = ReadProjectFile("Workspace1C", "App.xaml");

        Assert.Contains("<Style TargetType=\"{x:Type Window}\">", app, StringComparison.Ordinal);
        Assert.Contains("local:WindowChromeHelper.CaptionThemeEnabled", app, StringComparison.Ordinal);
        // В App.xaml зафиксировано, что стиль покрывает только ровно Window, а
        // производные окна регистрируются программно — иначе поведение не подключится.
        Assert.Contains("RegisterCaptionThemeStyles", app, StringComparison.Ordinal);
        Assert.Contains("без обхода базовых типов", app, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_EarliestApplication_IsSourceInitializedBeforeShow_NotOnlyLoaded()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var ensure = ExtractMethod(code, "public static void EnsureCaptionThemeApplied(Window window)");

        // SourceInitialized WPF вызывает из CreateSourceWindow до ShowWindow: окно
        // ещё не видимо — DWM получает атрибуты до первого кадра.
        Assert.Contains("window.SourceInitialized += (_, _) => ApplySystemCaptionTheme(window)",
            ensure, StringComparison.Ordinal);

        // Loaded — только страховка (окна, созданные кодом в обход общего пути).
        var loaded = ExtractMethod(code, "private static void OnWindowLoaded(object sender, RoutedEventArgs e)");
        Assert.Contains("EnsureCaptionThemeApplied(window)", loaded, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_MessageHook_ReappliesOnFirstNcCalcSizeAndNcPaint()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        Assert.Contains("WmNcCalcSize = 0x0083", code, StringComparison.Ordinal);
        Assert.Contains("WmNcPaint = 0x0085", code, StringComparison.Ordinal);

        var hook = ExtractMethod(code,
            "private static void EnsureCaptionThemeMessageHook(Window window, IntPtr hwnd)");
        Assert.Contains("msg == WmNcCalcSize || msg == WmNcPaint", hook, StringComparison.Ordinal);
        // Синхронно в WndProc — только пока окно не видимо (первый кадр).
        Assert.Contains("if (!IsWindowVisible(hwnd))", hook, StringComparison.Ordinal);
        Assert.Contains("ApplySystemCaptionTheme(window);", hook, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_ThemeBackground_IsAppliedBeforeShowWithoutOverridingLocalValue()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        var ensure = ExtractMethod(code, "public static void EnsureCaptionThemeApplied(Window window)");
        Assert.Contains("EnsureThemeBackground(window);", ensure, StringComparison.Ordinal);

        var background = ExtractMethod(code, "private static void EnsureThemeBackground(Window window)");
        Assert.Contains("ReadLocalValue(Window.BackgroundProperty)", background, StringComparison.Ordinal);
        Assert.Contains("DependencyProperty.UnsetValue", background, StringComparison.Ordinal);
        // Issue #193: фон дочерних окон — непрозрачная ChildWindowSurfaceBrush;
        // ContentBackgroundBrush остаётся только фолбэком до применения темы.
        Assert.Contains("ChildWindowSurfacePolicy.BrushKey", background, StringComparison.Ordinal);
        Assert.Contains("SetResourceReference(Control.BackgroundProperty, key)",
            background, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_CodeBuiltWindows_StillUseSetupWindowEarlyPath()
    {
        var wpfUi = ReadProjectFile("Workspace1C", "Views", "WpfUi.cs");
        Assert.Contains("WindowChromeHelper.EnsureCaptionThemeApplied(window)",
            wpfUi, StringComparison.Ordinal);
    }

    // ===================== Регресс #185: без побочных перерисовок =====================

    [Fact]
    public void CaptionEarlyApply_DoesNotRedrawOrFlushComposition()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var ensure = ExtractMethod(code, "public static void EnsureCaptionThemeApplied(Window window)");
        var apply = ExtractMethod(code, "public static void ApplySystemCaptionTheme(Window window)");
        var hook = ExtractMethod(code,
            "private static void EnsureCaptionThemeMessageHook(Window window, IntPtr hwnd)");

        foreach (var body in new[] { ensure, apply, hook })
        {
            Assert.DoesNotContain("RedrawWindow(", body, StringComparison.Ordinal);
            Assert.DoesNotContain("DwmFlush(", body, StringComparison.Ordinal);
            Assert.DoesNotContain("RefreshWindowComposition(", body, StringComparison.Ordinal);
        }
    }

    // ===================== Avalonia: паритет раннего применения =====================

    [Fact]
    public void Avalonia_Attach_BindsThemeBackgroundAndAppliesOnOpened()
    {
        var code = ReadProjectFile("Workspace1C", "Services", "AvaloniaWindowCaptionTheme.cs");

        Assert.Contains("public static void Attach(Window window, bool systemFrameEnabled)",
            code, StringComparison.Ordinal);

        var ensure = ExtractMethod(code, "public static void EnsureApplied(Window window)");
        // Фон из темы до показа (окна без локального Background иначе белые).
        Assert.Contains("EnsureThemeBackground(window);", ensure, StringComparison.Ordinal);
        // Самый ранний доступный момент с платформенным handle в Avalonia 11.3 — Opened
        // (отдельного HandleCreated нет); применяем и снимаем гейтинг сразу.
        Assert.Contains("window.Opened += (_, _) => ApplyAndReveal(window);",
            ensure, StringComparison.Ordinal);
        Assert.Contains("OpenedHooked", ensure, StringComparison.Ordinal);

        var background = ExtractMethod(code, "private static void EnsureThemeBackground(Window window)");
        Assert.Contains("window.IsSet(TemplatedControl.BackgroundProperty)", background,
            StringComparison.Ordinal);
        Assert.Contains("ThemeBrushes.Bind(window, TemplatedControl.BackgroundProperty, " +
                        "\"ContentBackgroundColorBrush\")", background, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_DialogsAndCodeBuiltWindows_UseAttach()
    {
        var modal = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");
        // База диалогов подключает раннее применение (паритет с WPF).
        Assert.Contains("AvaloniaWindowCaptionTheme.PrepareEarlyApply(this, useSystemTitleBar)",
            modal, StringComparison.Ordinal);
        Assert.Contains("AvaloniaWindowCaptionTheme.EnsureApplied(this)", modal, StringComparison.Ordinal);

        // Общий путь показа окон, собранных кодом напрямую.
        var service = ReadProjectFile("Workspace1C", "Services", "AvaloniaDialogService.cs");
        Assert.Contains("AvaloniaWindowCaptionTheme.Attach(", service, StringComparison.Ordinal);

        // Окна вне ModalWindowBase (сообщение, прогресс, ручное обновление).
        Assert.Contains("AvaloniaWindowCaptionTheme.Attach(this, systemFrameEnabled: true)",
            ReadProjectFile("Workspace1C", "Services", "MaterialMessageWindow.Avalonia.cs"),
            StringComparison.Ordinal);
        Assert.Contains("AvaloniaWindowCaptionTheme.Attach(this, systemFrameEnabled: true)",
            ReadProjectFile("Workspace1C", "Services", "UpdateProgressWindow.Avalonia.cs"),
            StringComparison.Ordinal);
        Assert.Contains("AvaloniaWindowCaptionTheme.Attach(this, systemFrameEnabled: true)",
            ReadProjectFile("Workspace1C", "Services", "ManualUpdateWindow.Avalonia.cs"),
            StringComparison.Ordinal);

        // Окно-просмотрщик картинки «О программе» (собрано кодом в настройках).
        Assert.Contains("AvaloniaWindowCaptionTheme.Attach(win, systemFrameEnabled: true)",
            ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_CaptionTheme_StaysNoOpOffWindows()
    {
        var code = ReadProjectFile("Workspace1C", "Services", "AvaloniaWindowCaptionTheme.cs");

        var apply = ExtractMethod(code, "public static void Apply(Window window)");
        Assert.Contains("if (!OperatingSystem.IsWindows())", apply, StringComparison.Ordinal);

        var prepare = ExtractMethod(code,
            "public static void PrepareEarlyApply(Window window, bool systemFrameEnabled)");
        Assert.Contains("if (!OperatingSystem.IsWindows() || !systemFrameEnabled)", prepare,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Policy_SecondIterationDoesNotChangeCaptionDecision()
    {
        // Поведение политики не менялось: тёмный заголовок — только для системной
        // рамки в тёмной теме; иначе атрибуты не трогаются (в т.ч. собственная шапка).
        Assert.True(WindowCaptionTheme.ShouldApplyCaptionAttributes(systemFrameEnabled: true));
        Assert.False(WindowCaptionTheme.ShouldApplyCaptionAttributes(systemFrameEnabled: false));
        Assert.Equal(1, WindowCaptionTheme.ResolveAttributeValue(darkTheme: true, systemFrameEnabled: true));
        Assert.Equal(0, WindowCaptionTheme.ResolveAttributeValue(darkTheme: false, systemFrameEnabled: true));
    }
}

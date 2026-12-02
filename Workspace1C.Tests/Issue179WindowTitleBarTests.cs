using System;
using System.IO;
using System.Linq;
using Workspace1C.Themes;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #179: «Разные рамки заголовка у окон и смещены системные кнопки».
/// В 1.0.1.132 полоса главного окна и диалогов была сведена к 34 DIP, из-за чего
/// кнопки «свернуть/развернуть/закрыть» главного окна обрезались по вертикали,
/// а дочерние окна стали «тоньше» прежнего комфортного уровня.
/// <para>
/// Исправление 1.0.1.134: единый источник метрик <see cref="WindowChromeMetrics"/>
/// задаёт ОДНУ высоту полосы для главного и дочерних окон
/// (<see cref="WindowChromeMetrics.MainTitleBarHeight"/> =
/// <see cref="WindowChromeMetrics.ChildTitleBarHeight"/> = 44 DIP, компакт 38),
/// поэтому шапки визуально одинаковы и системные кнопки смещены одинаково.
/// Кнопка (<see cref="WindowChromeMetrics.WindowButtonHeight"/> = 34 DIP) ниже
/// полосы, поэтому центрируется и не обрезается на DPI 100/125/150 %. Правый
/// зазор группы кнопок одинаков у всех окон. Компактный режим (issue #296)
/// сжимает полосу и кнопки согласованно, оставляя полосу выше кнопки.
/// </para>
/// Тесты — source-scan/метрические, в стиле <c>Issue159EditorSizeTests</c> и
/// <c>Issue146WindowHeightTests</c>: UI-дерево в тестах не поднимается.
/// </summary>
public sealed class Issue179WindowTitleBarTests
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

    // ===================== Метрики =====================

    [Fact]
    public void Metrics_ButtonFitsInsideMainAndChildTitleBars()
    {
        // Кнопка ниже полосы (и главной, и дочерней) — есть вертикальный запас,
        // поэтому на дробных DPI (125/150 %) она не обрезается.
        Assert.True(WindowChromeMetrics.WindowButtonHeight > 0);
        Assert.True(WindowChromeMetrics.WindowButtonHeight <= WindowChromeMetrics.ChildTitleBarHeight);
        Assert.True(WindowChromeMetrics.WindowButtonHeight <= WindowChromeMetrics.MainTitleBarHeight);
    }

    [Fact]
    public void Metrics_MainAndChildBarsAreEqual()
    {
        // 1.0.1.134: главное и дочерние окна используют одну высоту шапки —
        // пользователи видели остаточную разницу высот и смещения кнопок.
        Assert.Equal(WindowChromeMetrics.MainTitleBarHeight, WindowChromeMetrics.ChildTitleBarHeight);
        Assert.Equal(WindowChromeMetrics.CompactMainTitleBarHeight,
            WindowChromeMetrics.CompactChildTitleBarHeight);
        // Высота остаётся комфортной и выше кнопки (кнопки не обрезаются).
        Assert.InRange(WindowChromeMetrics.ChildTitleBarHeight, 40, 48);
        Assert.True(WindowChromeMetrics.WindowButtonHeight < WindowChromeMetrics.ChildTitleBarHeight);
    }

    [Fact]
    public void Metrics_MainAndChildUseSameButtonGeometry()
    {
        // Одинаковая высота полосы + одинаковые размеры кнопок + одинаковый правый
        // зазор = одинаковое смещение системных кнопок во всех окнах (issue #179).
        Assert.Equal(WindowChromeMetrics.MainTitleBarHeight, WindowChromeMetrics.ChildTitleBarHeight);
        Assert.Equal(WindowChromeMetrics.CompactMainTitleBarHeight,
            WindowChromeMetrics.CompactChildTitleBarHeight);
        // Правый отступ выведен из видимого глифа (issue #194, п.3), а не из
        // бокового отступа полосы: (Width − GlyphSize) / 2.
        Assert.Equal(
            (WindowChromeMetrics.WindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize) / 2,
            WindowChromeMetrics.WindowButtonRightInset);
        Assert.Equal(
            (WindowChromeMetrics.CompactWindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize) / 2,
            WindowChromeMetrics.CompactWindowButtonRightInset);
        Assert.True(WindowChromeMetrics.WindowButtonCircleDiameter <= WindowChromeMetrics.WindowButtonHeight);
        Assert.True(WindowChromeMetrics.WindowButtonCircleDiameter <= WindowChromeMetrics.WindowButtonWidth);
    }

    [Fact]
    public void Metrics_RightInsetIsSharedAndPositive()
    {
        // Одинаковый правый отступ кнопок у главного окна и диалогов.
        Assert.True(WindowChromeMetrics.WindowButtonRightInset > 0);
        Assert.True(WindowChromeMetrics.TitleBarLeftInset > 0);
        // Компактный правый отступ — та же формула от компактной ширины (issue #194, п.3).
        Assert.Equal(
            (WindowChromeMetrics.CompactWindowButtonWidth - WindowChromeMetrics.WindowButtonGlyphSize) / 2,
            WindowChromeMetrics.CompactWindowButtonRightInset);
    }

    [Fact]
    public void Metrics_CompactModeShrinksBarAndButtonsTogether()
    {
        // Issue #296: компактный режим уменьшает полосу и кнопки согласованно,
        // но полоса остаётся выше кнопки — обрезки нет.
        Assert.True(WindowChromeMetrics.CompactWindowButtonHeight <
            WindowChromeMetrics.CompactChildTitleBarHeight);
        Assert.True(WindowChromeMetrics.CompactWindowButtonHeight <
            WindowChromeMetrics.CompactMainTitleBarHeight);
        Assert.True(WindowChromeMetrics.CompactMainTitleBarHeight <
            WindowChromeMetrics.MainTitleBarHeight);
        Assert.True(WindowChromeMetrics.CompactChildTitleBarHeight <
            WindowChromeMetrics.ChildTitleBarHeight);
        Assert.True(WindowChromeMetrics.CompactTitleBarSideInset <
            WindowChromeMetrics.TitleBarLeftInset);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void Metrics_ButtonsFitAtCommonDpiScales(double scale)
    {
        // Инвариант сохраняется при масштабировании DIP → физические пиксели:
        // кнопка не выходит за полосу ни в главном окне, ни в диалогах,
        // ни в компактном режиме.
        Assert.True(WindowChromeMetrics.WindowButtonHeight * scale <=
            WindowChromeMetrics.ChildTitleBarHeight * scale);
        Assert.True(WindowChromeMetrics.WindowButtonHeight * scale <=
            WindowChromeMetrics.MainTitleBarHeight * scale);
        Assert.True(WindowChromeMetrics.CompactWindowButtonHeight * scale <=
            WindowChromeMetrics.CompactChildTitleBarHeight * scale);
        Assert.True(WindowChromeMetrics.CompactWindowButtonHeight * scale <=
            WindowChromeMetrics.CompactMainTitleBarHeight * scale);
    }

    // ===================== WPF =====================

    [Fact]
    public void WpfDialogChrome_UsesSharedTitleBarMetrics()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Высота полосы диалога — через общий построитель метрик, без локального 34.
        Assert.Contains("bar.Height = ResolveTitleBarHeight(compact);", code, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.ChildTitleBarHeight", code, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactChildTitleBarHeight", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Height = 34", code, StringComparison.Ordinal);
        // Правый отступ группы кнопок и левый отступ заголовка — из метрик.
        Assert.Contains("WindowChromeMetrics.WindowButtonRightInset", code, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.TitleBarLeftInset", code, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMainWindowTitleBar_UsesMainMetrics()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        // Полоса главного окна — отдельная, более высокая метрика (issue #179, 1.0.1.133).
        Assert.Contains("{x:Static themes:WindowChromeMetrics.MainTitleBarHeight}", xaml, StringComparison.Ordinal);
        Assert.Contains("{x:Static themes:WindowChromeMetrics.CompactMainTitleBarHeight}", xaml, StringComparison.Ordinal);
        Assert.Contains("{x:Static themes:WindowChromeMetrics.CompactWindowButtonHeight}", xaml, StringComparison.Ordinal);
        // Главное окно больше не использует высоту дочерней полосы.
        Assert.DoesNotContain("{x:Static themes:WindowChromeMetrics.ChildTitleBarHeight}", xaml, StringComparison.Ordinal);
        // Прежние отступы 12,6 делали шапку главного окна «плавающей».
        Assert.DoesNotContain("Value=\"12,6\"", xaml, StringComparison.Ordinal);
        // 1.0.1.132: Padding полосы убран — он входил в Height и обрезал кнопки.
        Assert.DoesNotContain("Value=\"12,0,0,0\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Value=\"8,0,0,0\"", xaml, StringComparison.Ordinal);
        Assert.Contains("{x:Static themes:WindowChromeMetrics.TitleBarLeftInset}", xaml, StringComparison.Ordinal);
        Assert.Contains("{x:Static themes:WindowChromeMetrics.CompactTitleBarSideInset}", xaml, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.WindowButtonRightInset", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfMainAndDialogBars_UseSharedHeightMetrics()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        // Один источник метрик: главное окно и диалоги берут высоту полосы из
        // Main*/Child*, которые в 1.0.1.134 равны (issue #179).
        Assert.Contains("public static double ResolveMainTitleBarHeight(bool compact)", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.MainTitleBarHeight", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactMainTitleBarHeight", helper, StringComparison.Ordinal);
        Assert.Contains("public static double ResolveTitleBarHeight(bool compact)", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.ChildTitleBarHeight", helper, StringComparison.Ordinal);
        Assert.Contains("{x:Static themes:WindowChromeMetrics.MainTitleBarHeight}", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfWindowControlButtonHeight_ComesFromMetrics()
    {
        var appXaml = ReadProjectFile("Workspace1C", "App.xaml");

        // Стиль кнопок окна (используется и главным окном, и диалогами) берёт
        // высоту из общей метрики — WPF и Avalonia не могут разойтись.
        Assert.Contains("{x:Static themes:WindowChromeMetrics.WindowButtonHeight}",
            appXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfAllChildWindows_UseGlobalChrome()
    {
        // Дочерние окна не строят свою полосу: оформление навешивается глобально.
        var appCode = ReadProjectFile("Workspace1C", "App.xaml.cs");
        Assert.Contains("WindowChromeHelper.RegisterGlobalWindowStyling()", appCode, StringComparison.Ordinal);

        // Собственная полоса заголовка есть только у главного окна.
        var titleBarOwners = Directory
            .GetFiles(Path.Combine(FindRepoRoot(), "Workspace1C", "Views"), "*.xaml")
            .Where(path => File.ReadAllText(path).Contains("x:Name=\"TitleBarBorder\"", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToArray();

        Assert.Equal(new[] { "MainWindow.xaml" }, titleBarOwners);
    }

    // ===================== Avalonia =====================

    [Fact]
    public void AvaloniaMetrics_DeriveFromSharedMetrics()
    {
        var uiMetrics = ReadProjectFile("Workspace1C", "Controls", "UiMetrics.Avalonia.cs");
        Assert.Contains("Themes.WindowChromeMetrics.MainTitleBarHeight", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("Themes.WindowChromeMetrics.ChildTitleBarHeight", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("Themes.WindowChromeMetrics.CompactMainTitleBarHeight", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("Themes.WindowChromeMetrics.CompactChildTitleBarHeight", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("Themes.WindowChromeMetrics.WindowButtonRightInset", uiMetrics, StringComparison.Ordinal);
        // Вертикальных отступов у полосы нет — высоту задаёт метрика, а не Padding.
        Assert.Contains("TitleBarPadV => 0", uiMetrics, StringComparison.Ordinal);

        var buttonMetrics = ReadProjectFile(
            "Workspace1C", "Themes", "WindowButtonThemeMetrics.Avalonia.cs");
        Assert.Contains("WindowChromeMetrics.WindowButtonHeight", buttonMetrics, StringComparison.Ordinal);
        Assert.DoesNotContain("ButtonHeight = 34", buttonMetrics, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaMainTitleBar_UsesMainMetrics()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");

        // Главное окно Avalonia — отдельная, более высокая метрика.
        Assert.Contains("Height = UiMetrics.MainTitleBarHeight", code, StringComparison.Ordinal);
        Assert.DoesNotContain("Height = UiMetrics.ChildTitleBarHeight", code, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaDialogChrome_UsesChildMetrics()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        // Полоса диалога — из метрики дочерних окон, кнопки — ниже полосы
        // и с правым отступом, как в главном окне.
        Assert.Contains("Height = UiMetrics.ChildTitleBarHeight", code, StringComparison.Ordinal);
        Assert.Contains("UiMetrics.WindowButtonRightInset", code, StringComparison.Ordinal);
        // Высота кнопки — общая метрика (в компактном режиме — компактная константа).
        Assert.Contains("Height = UiMetrics.WindowButtonHeight", code, StringComparison.Ordinal);
        // Левый отступ берётся из UiMetrics (компактный режим пропорционален), а сама
        // метрика ссылается на общий WindowChromeMetrics.TitleBarLeftInset.
        Assert.Contains("UiMetrics.TitleBarLeftInset", code, StringComparison.Ordinal);
        // Локальная высота кнопки диалога (30) больше не задаётся.
        Assert.DoesNotContain("Height = UiMetrics.Scaled(30);", code, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaAllChildWindows_UseSharedChrome()
    {
        var views = Path.Combine(FindRepoRoot(), "Workspace1C", "Views");
        var files = Directory.GetFiles(views, "*.cs", SearchOption.AllDirectories);

        // Полосу диалогов строит только база ModalWindowBase — все дочерние окна
        // (настройки, «Назначить тег», «Переместить в группу» и т. д.) наследуют её.
        var titleStripBuilders = files
            .Where(path => File.ReadAllText(path).Contains("private Control BuildTitleStrip()", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToArray();
        Assert.Equal(new[] { "ModalWindowBase.cs" }, titleStripBuilders);

        // Собственную шапку главного окна строит только MainWindow.Avalonia.cs.
        var titleBarBuilders = files
            .Where(path => File.ReadAllText(path).Contains("private Control BuildTitleBar()", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToArray();
        Assert.Equal(new[] { "MainWindow.Avalonia.cs" }, titleBarBuilders);

        // Ключевые дочерние окна наследуют общий chrome.
        var settings = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");
        Assert.Contains("SettingsWindow : ModalWindowBase", settings, StringComparison.Ordinal);
    }

    // ===================== Причина дефекта 1.0.1.129 =====================

    [Fact]
    public void Metrics_TitleBarFontSizeIsSharedAndPositive()
    {
        // Стиль шрифта шапки общий для главного и дочерних окон (issue #179).
        Assert.True(WindowChromeMetrics.TitleBarFontSize > 0);
    }

    [Fact]
    public void WpfMainTitleBar_DoesNotConsumeHeightWithBottomBorder()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        // Причина дефекта: BorderThickness="0,0,0,1" входил в Height и оставлял
        // контенту меньше DIP — кнопки обрезались, шапка выглядела ниже дочерних.
        // Проверяем именно тег TitleBarBorder, а не другие границы окна.
        var start = xaml.IndexOf("x:Name=\"TitleBarBorder\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "TitleBarBorder не найден");
        var tagEnd = xaml.IndexOf('>', start);
        Assert.True(tagEnd > start, "Не найден конец тега TitleBarBorder");
        var tag = xaml[start..tagEnd];
        Assert.DoesNotContain("BorderThickness", tag, StringComparison.Ordinal);
        Assert.DoesNotContain("BorderBrush", tag, StringComparison.Ordinal);

        // Разделитель полосы — оверлей в той же строке, не влияющий на layout.
        Assert.Contains("Grid.Row=\"0\" Height=\"1\"", xaml, StringComparison.Ordinal);
        Assert.Contains("VerticalAlignment=\"Bottom\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfTitleFont_SharedBetweenMainAndDialogs()
    {
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");

        // Главное окно: размер — из общей метрики, насыщенность — полужирная.
        Assert.Contains("{x:Static themes:WindowChromeMetrics.TitleBarFontSize}",
            main, StringComparison.Ordinal);
        Assert.Contains("FontWeight=\"SemiBold\"", main, StringComparison.Ordinal);
        // Диалоги: тот же размер и полужирный шрифт.
        Assert.Contains("FontSize = WindowChromeMetrics.TitleBarFontSize",
            helper, StringComparison.Ordinal);
        Assert.Contains("FontWeight = FontWeights.SemiBold", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaMainTitleBar_DoesNotConsumeHeightWithBottomBorder()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");

        // Причина дефекта: BorderThickness = new Thickness(0, 0, 0, 1) «съедал» 1 DIP.
        // Проверяем именно блок _titleBarBorder, а не другие границы окна.
        var start = code.IndexOf("_titleBarBorder = new Border", StringComparison.Ordinal);
        Assert.True(start >= 0, "_titleBarBorder не найден");
        var end = code.IndexOf("ThemeBrushes.Bind(_titleBarBorder", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец блока _titleBarBorder");
        var block = code[start..end];
        Assert.DoesNotContain("Thickness(0, 0, 0, 1)", block, StringComparison.Ordinal);
        Assert.Contains("BorderThickness = new Thickness(0)", block, StringComparison.Ordinal);

        // Разделитель — отдельный оверлей, а не толщина границы полосы.
        Assert.Contains("titleSeparator", code, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaTitleFont_SharedBetweenMainAndDialogs()
    {
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var dialog = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        Assert.Contains("FontSize = UiMetrics.TitleBarFontSize", main, StringComparison.Ordinal);
        Assert.Contains("FontSize = UiMetrics.TitleBarFontSize", dialog, StringComparison.Ordinal);
        Assert.Contains("FontWeight = FontWeight.SemiBold", main, StringComparison.Ordinal);
        Assert.Contains("FontWeight = FontWeight.SemiBold", dialog, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaMainAndDialog_UseSameInsets()
    {
        var uiMetrics = ReadProjectFile("Workspace1C", "Controls", "UiMetrics.Avalonia.cs");
        var dialog = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        // Компактный режим не «прыгает» на 9.6 DIP: боковые отступы берутся из
        // компактной метрики, одинаковой у главного окна и диалогов.
        Assert.Contains("CompactTitleBarSideInset", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("UiMetrics.TitleBarLeftInset", dialog, StringComparison.Ordinal);
        Assert.Contains("UiMetrics.WindowButtonRightInset", dialog, StringComparison.Ordinal);
    }

    [Fact]
    public void CompactMode_KeepsButtonsWithinTitleBar()
    {
        // Компактный режим: кнопки не выше полосы — обрезки нет.
        Assert.True(WindowChromeMetrics.CompactWindowButtonHeight <=
            WindowChromeMetrics.CompactChildTitleBarHeight);
        Assert.True(WindowChromeMetrics.CompactWindowButtonHeight <=
            WindowChromeMetrics.CompactMainTitleBarHeight);
        // И полоса ниже обычной, а кнопки обычные — выше компактных (пропорциональность).
        Assert.True(WindowChromeMetrics.CompactWindowButtonHeight <
            WindowChromeMetrics.WindowButtonHeight);
    }

    // ===================== Геометрия кнопок (1.0.1.130) =====================

    [Fact]
    public void Metrics_ButtonWidthIsSharedAndCoversCircle()
    {
        // Причина «обрезано / разные размеры»: ширина кнопки бралась из темы
        // (46/40/34), а высота — из метрики полосы. Теперь ширина и высота —
        // из одного источника, подложка (круг) вписана в кнопку.
        Assert.True(WindowChromeMetrics.WindowButtonWidth > 0);
        Assert.True(WindowChromeMetrics.WindowButtonCircleDiameter <= WindowChromeMetrics.WindowButtonWidth);
        Assert.True(WindowChromeMetrics.WindowButtonCircleDiameter <= WindowChromeMetrics.WindowButtonHeight);
        Assert.Equal(WindowChromeMetrics.WindowButtonCircleDiameter / 2,
            WindowChromeMetrics.WindowButtonCircleRadius);

        // Компактный режим сохраняет инвариант: круг вписан в компактную кнопку.
        Assert.True(WindowChromeMetrics.CompactWindowButtonWidth > 0);
        Assert.True(WindowChromeMetrics.CompactWindowButtonCircleDiameter <= WindowChromeMetrics.CompactWindowButtonWidth);
        Assert.True(WindowChromeMetrics.CompactWindowButtonCircleDiameter <= WindowChromeMetrics.CompactWindowButtonHeight);
    }

    [Fact]
    public void WpfWindowControlButtonWidth_ComesFromMetrics()
    {
        var appXaml = ReadProjectFile("Workspace1C", "App.xaml");

        // Ширина — из общей метрики, а не из темы (иначе WPF и Avalonia расходятся).
        Assert.Contains("{x:Static themes:WindowChromeMetrics.WindowButtonWidth}",
            appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("{DynamicResource WindowButtonSize}", appXaml, StringComparison.Ordinal);
        // Подложка кнопки — из общей метрики диаметра.
        Assert.Contains("{x:Static themes:WindowChromeMetrics.WindowButtonCircleDiameter}",
            appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"circleRoot\" Width=\"30\" Height=\"30\"",
            appXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaWindowButtons_ShareWidthAndCircle()
    {
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Controls.cs");
        var dialog = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        foreach (var code in new[] { main, dialog })
        {
            Assert.Contains("UiMetrics.WindowButtonWidth", code, StringComparison.Ordinal);
            Assert.Contains("UiMetrics.WindowButtonCircleDiameter", code, StringComparison.Ordinal);
            // Локальных диаметров подложки больше нет — главное окно и диалоги
            // не могут разойтись по геометрии кнопок.
            Assert.DoesNotContain("private const double CircleDiameter", code, StringComparison.Ordinal);
        }
    }

    // ============ 1.0.1.136: горизонтальный промежуток между кнопками ============

    [Fact]
    public void Metrics_MainAndChildShareHorizontalButtonSpacing()
    {
        // Уточнение 7OH (1.0.1.136): «на главной между кнопками явно больше, чем надо».
        // Промежуток задаётся одной метрикой для главного окна и диалогов, а не
        // локальными значениями; в обычном и компактном режиме кнопки стоят вплотную.
        Assert.Equal(0, WindowChromeMetrics.WindowButtonSpacing);
        Assert.Equal(WindowChromeMetrics.WindowButtonSpacing,
            WindowChromeMetrics.CompactWindowButtonSpacing);

        // Видимый зазор вокруг подложки одинаков у главного и дочерних окон и
        // не превышает разумный предел (кнопки не выглядят «разнесёнными»).
        Assert.Equal(
            (WindowChromeMetrics.WindowButtonWidth - WindowChromeMetrics.WindowButtonCircleDiameter) / 2,
            WindowChromeMetrics.WindowButtonSideGap);
        Assert.InRange(WindowChromeMetrics.WindowButtonSideGap, 0, 6);
        Assert.InRange(WindowChromeMetrics.CompactWindowButtonSideGap, 0, 6);

        // Новые значения метрик: ширина уменьшена с 46/40 до 40/34 DIP, при этом
        // подложка по-прежнему целиком вписана в кнопку (обрезки нет).
        Assert.Equal(40, WindowChromeMetrics.WindowButtonWidth);
        Assert.Equal(34, WindowChromeMetrics.CompactWindowButtonWidth);
        Assert.True(WindowChromeMetrics.WindowButtonCircleDiameter <= WindowChromeMetrics.WindowButtonWidth);
        Assert.True(WindowChromeMetrics.CompactWindowButtonCircleDiameter <= WindowChromeMetrics.CompactWindowButtonWidth);
    }

    [Fact]
    public void WpfChrome_AppliesSharedButtonSpacing()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        // Единый метод промежутка и его использование диалогами (WPF StackPanel
        // не имеет Spacing — зазор задаётся Margin'ом из метрики).
        Assert.Contains("public static double ResolveWindowButtonSpacing(bool compact)", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.WindowButtonSpacing", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactWindowButtonSpacing", helper, StringComparison.Ordinal);
        Assert.Contains("public static void ApplyWindowButtonSpacing(Panel panel, bool compact)", helper, StringComparison.Ordinal);
        Assert.Contains("ApplyWindowButtonSpacing(panel, compact)", helper, StringComparison.Ordinal);

        // Главное окно использует ту же метрику, локальных отступов у кнопок нет.
        Assert.Contains("WindowChromeMetrics.WindowButtonSpacing", main, StringComparison.Ordinal);
        Assert.Contains("TitleBarButtonsPanel", main, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaChrome_UsesSharedButtonSpacing()
    {
        var uiMetrics = ReadProjectFile("Workspace1C", "Controls", "UiMetrics.Avalonia.cs");
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.cs");
        var dialog = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        // Метрика промежутка и видимого зазора — в едином источнике UiMetrics.
        Assert.Contains("public static double WindowButtonSpacing", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.WindowButtonSpacing", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactWindowButtonSpacing", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("public static double WindowButtonSideGap", uiMetrics, StringComparison.Ordinal);

        // И главное окно, и диалог берут Spacing из метрики.
        Assert.Contains("Spacing = UiMetrics.WindowButtonSpacing", main, StringComparison.Ordinal);

        var start = dialog.IndexOf("var buttons = new StackPanel", StringComparison.Ordinal);
        Assert.True(start >= 0, "Панель кнопок диалога не найдена");
        var end = dialog.IndexOf("};", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец блока панели кнопок диалога");
        var block = dialog[start..end];
        Assert.Contains("Spacing = UiMetrics.WindowButtonSpacing", block, StringComparison.Ordinal);
        // Локальный хардкод Spacing = 2 делал промежуток диалога шире главного.
        Assert.DoesNotContain("Spacing = 2", block, StringComparison.Ordinal);
    }

    // ============ 1.0.1.132/1.0.1.133: причины расхождения шапок ============

    [Fact]
    public void WpfMainTitleBar_HasNoLocalPaddingOrBorderThickness()
    {
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        var start = xaml.IndexOf("x:Name=\"TitleBarBorder\"", StringComparison.Ordinal);
        Assert.True(start >= 0, "TitleBarBorder не найден");
        var end = xaml.IndexOf("</Border>", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец блока TitleBarBorder");
        var block = xaml[start..end];

        // Полоса не задаёт Padding/BorderThickness/MinHeight: всё это входило в Height
        // и уменьшало доступную высоту кнопок, из-за чего кнопки «обрезались».
        Assert.DoesNotContain("Property=\"Padding\"", block, StringComparison.Ordinal);
        Assert.DoesNotContain("BorderThickness", block, StringComparison.Ordinal);
        Assert.DoesNotContain("MinHeight", block, StringComparison.Ordinal);
        // Левый отступ — Margin ведущей панели из общих метрик, высота — из метрики
        // главного окна (не дочерней).
        Assert.Contains("WindowChromeMetrics.TitleBarLeftInset", block, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.MainTitleBarHeight", block, StringComparison.Ordinal);
        Assert.DoesNotContain("WindowChromeMetrics.ChildTitleBarHeight", block, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfTitleBarMetrics_ShareOneBuilderForMainAndDialogs()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var xaml = ReadProjectFile("Workspace1C", "Views", "MainWindow.xaml");

        // Общий метод метрик шапки (высота/отступы/шрифт) и его использование диалогами.
        Assert.Contains("public static void ApplyTitleBarMetrics(", helper, StringComparison.Ordinal);
        Assert.Contains("ApplyTitleBarMetrics(bar, null, title, buttons, compact)", helper, StringComparison.Ordinal);
        Assert.Contains("public static void ApplyWindowButtonMetrics(", helper, StringComparison.Ordinal);
        Assert.Contains("ResolveWindowButtonRightInset(compact)", helper, StringComparison.Ordinal);

        // Главное окно берёт те же отступы и свою высоту, не дублируя числа.
        Assert.Contains("{x:Static themes:WindowChromeMetrics.MainTitleBarHeight}", xaml, StringComparison.Ordinal);
        Assert.Contains("{x:Static themes:WindowChromeMetrics.TitleBarLeftInset}", xaml, StringComparison.Ordinal);
        Assert.Contains("{x:Static themes:WindowChromeMetrics.WindowButtonRightInset}", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfDialogs_FollowCompactMode()
    {
        var helper = ReadProjectFile("Workspace1C", "Views", "WindowChromeHelper.cs");
        var theme = ReadProjectFile("Workspace1C", "Themes", "ThemeManager.cs");

        // Диалоги создаются после главного окна и не попадают в обход ApplyCompact —
        // поэтому берут состояние из ThemeManager.IsCompactMode.
        Assert.Contains("ThemeManager.IsCompactMode", helper, StringComparison.Ordinal);
        Assert.Contains("public static bool IsCompactMode", theme, StringComparison.Ordinal);
        Assert.Contains("IsCompactMode = compact;", theme, StringComparison.Ordinal);

        // Компактные константы полосы диалогов, кнопок и правого зазора реально используются.
        Assert.Contains("WindowChromeMetrics.CompactChildTitleBarHeight", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactWindowButtonHeight", helper, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.CompactWindowButtonRightInset", helper, StringComparison.Ordinal);
    }

    [Fact]
    public void WpfTitleFontWeight_IsRestoredAfterElementFonts()
    {
        var theme = ReadProjectFile("Workspace1C", "Themes", "ThemeManager.cs");

        // Проход «По умолчанию» ставил Normal и затирал SemiBold шапки главного окна
        // (у диалогов начертание локальное и не перетиралось) — теперь восстанавливается.
        Assert.Contains("RestoreTitleBarTypography(window);", theme, StringComparison.Ordinal);
        Assert.Contains("TextBlock.FontWeightProperty", theme, StringComparison.Ordinal);
        Assert.Contains("FontWeights.SemiBold", theme, StringComparison.Ordinal);
        Assert.Contains("WindowChromeMetrics.TitleBarFontSize", theme, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaTitleBar_UsesDedicatedCompactConstants()
    {
        var uiMetrics = ReadProjectFile("Workspace1C", "Controls", "UiMetrics.Avalonia.cs");

        // В компактном режиме — отдельные константы главного/дочернего окна,
        // а не общий масштаб 0.8: иначе полоса, кнопки и подложка расходились бы
        // с WPF и метриками.
        Assert.Contains("Themes.WindowChromeMetrics.CompactMainTitleBarHeight", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("Themes.WindowChromeMetrics.CompactChildTitleBarHeight", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("Themes.WindowChromeMetrics.CompactWindowButtonHeight", uiMetrics, StringComparison.Ordinal);
        Assert.Contains("public static double WindowButtonHeight", uiMetrics, StringComparison.Ordinal);
    }

    [Fact]
    public void AvaloniaMainAndDialog_UseSameButtonHeight()
    {
        var main = ReadProjectFile("Workspace1C", "Views", "MainWindow.Avalonia.Controls.cs");
        var dialog = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        foreach (var code in new[] { main, dialog })
        {
            Assert.Contains("Height = UiMetrics.WindowButtonHeight", code, StringComparison.Ordinal);
            Assert.DoesNotContain("UiMetrics.Scaled(WindowChromeMetrics.WindowButtonHeight)",
                code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AvaloniaDialogTitle_HasNoLocalHeightOverride()
    {
        var dialog = ReadProjectFile("Workspace1C", "Views", "ModalWindowBase.cs");

        var start = dialog.IndexOf("var title = new TextBlock", StringComparison.Ordinal);
        Assert.True(start >= 0, "Заголовок диалога не найден");
        var end = dialog.IndexOf("_titleSub = title.Bind", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец блока заголовка диалога");
        var block = dialog[start..end];

        // Локальная высота 30 DIP расходилась с полосой и обрезала текст.
        Assert.DoesNotContain("Height =", block, StringComparison.Ordinal);
    }
}

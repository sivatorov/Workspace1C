using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #174/#175 «Linux — отступы от края и разброс вкладок настроек»:
/// содержимое вкладок Linux-настроек должно иметь такие же боковые отступы, как
/// в Windows (12 DIP), группы — видимую рамку, кнопка «Синхронизация настроек» —
/// размер по содержимому, а порядок вкладок — совпадать с Windows.
/// <para>
/// Issue #174 (1.0.1.133): отдельная группа проверок — инвариант переключателя.
/// Подпись переносится по словам, а дорожка/галочка НИКОГДА не выходит за правый
/// край контента при любой ширине окна. Причина «улетающей» галочки на 1.0.1.132 —
/// не шаблон <c>SettingsToggle</c>, а <c>ScrollViewer.Padding</c>: в Avalonia 11
/// <c>ScrollContentPresenter</c> меряет содержимое полной шириной (без Padding), а
/// укладывает уже с вычтенным Padding. Растянутый переключатель с переносимой
/// подписью получал DesiredSize больше доступной ширины, и вертикальный
/// StackPanel укладывал его собственной шириной — дорожка уезжала вправо ровно на
/// правый Padding. Поэтому отступы вкладок задаются Border ВНУТРИ прокрутки.
/// </para>
/// Тесты — стражи исходников Avalonia-версии окна настроек.
/// </summary>
public sealed class Issue174LinuxSettingsLayoutTests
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

    [Fact]
    public void Tabs_HaveTwelveDipSidePadding()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #174: галочки и поля не должны сливаться с краем окна.
        Assert.Contains("new Thickness(12, 12, 12, 0)", code);
        Assert.DoesNotContain("new Thickness(4, 12, 4, 0)", code);
    }

    [Fact]
    public void LoggingGroups_UseBorderedSettingsCards()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.Logging.cs");

        // Issue #175: группы вкладки «Логирование» — карточки с видимой рамкой.
        Assert.Contains("SettingsGroup(", code);
        Assert.Contains("Settings.Logging.Directions", code);
        Assert.Contains("Settings.Logging.Diagnostics", code);
    }

    [Fact]
    public void SettingsSyncButton_DoesNotStretchAcrossFooter()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #175 п.8: кнопка синхронизации — по содержимому, у левого края.
        Assert.Contains("HorizontalAlignment = HorizontalAlignment.Left", code);
    }

    [Fact]
    public void TabOrder_LoggingBeforeBackupLikeWindows()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        var logging = code.IndexOf("tabs.Items.Add(tabLogging)", StringComparison.Ordinal);
        var profile = code.IndexOf("tabs.Items.Add(tabProfile)", StringComparison.Ordinal);
        Assert.True(logging > 0, "Вкладка логирования не добавляется в TabControl");
        Assert.True(profile > 0, "Вкладка резервного копирования не добавляется в TabControl");
        // Issue #175 п.6: «Логирование» идёт перед «Резервным копированием», как в Windows.
        Assert.True(logging < profile, "Порядок вкладок не совпадает с Windows");
    }

    [Fact]
    public void TabHeaders_HaveWidthAndPaddingToAvoidClipping()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #175 п.8 (1.0.1.128): заголовки вкладок не обрезаются.
        Assert.Contains("tab.Width = UiMetrics.Scaled(260)", code);
        Assert.Contains("tab.MinWidth = UiMetrics.Scaled(240)", code);
        Assert.Contains("tab.Padding = new Thickness(12, 10)", code);
    }

    [Fact]
    public void LoggingGroups_HaveInnerPaddingForCheckboxes()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.Logging.cs");

        // Issue #175 п.7 (1.0.1.128): галочки не сливаются с краем карточки.
        Assert.Contains("new Thickness(10, 8)", code);
        Assert.DoesNotContain("new Thickness(8), 0", code);
    }

    [Fact]
    public void ContentRightInset_IsGreaterThanTwelveAndIncludesScrollBar()
    {
        var metrics = ReadProjectFile("Workspace1C", "Controls", "UiMetrics.Avalonia.cs");
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #174 (1.0.1.129): правый отступ контента больше 12 DIP
        // и складывается из бокового отступа и ширины скроллбара.
        Assert.Contains("public const double ScrollBarWidth = 12", metrics);
        Assert.Contains("public const double SettingsSideInset = 12", metrics);
        Assert.Contains("public const double SettingsContentRightInset = 12 + ScrollBarWidth", metrics);
        Assert.Contains(
            "public const double SettingsContentRightPadding = SettingsContentRightInset + SettingsSideInset",
            metrics);
        Assert.Contains(
            "public const double SettingsContentTotalRightInset = SettingsSideInset + SettingsContentRightPadding",
            metrics);
        // Единый помощник правого отступа вкладок настроек.
        Assert.Contains("private static Thickness SettingsScrollPadding =>", code);
        Assert.Contains("new(0, 0, UiMetrics.SettingsContentRightPadding, 0)", code);

        // Ширина вкладок и отсутствие обрезки «Резервное копирование» сохранены.
        Assert.Contains("tab.Width = UiMetrics.Scaled(260)", code);
        Assert.Contains("tab.MinWidth = UiMetrics.Scaled(240)", code);
    }

    [Fact]
    public void EverySettingsTab_UsesUnifiedRightPadding()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #174 (1.0.1.133): один и тот же правый отступ у всех прокруток
        // вкладок (клавиши, меню «Утилиты», логирование, о программе, ibases.v8i,
        // темы, платформы, цветовое оформление). Отступ задаётся единым
        // помощником SettingsScroll — раньше часть вкладок имела 0/4/12 DIP.
        var helperUsages = CountOccurrences(code, "SettingsScroll(");
        Assert.True(helperUsages >= 9,
            $"Единый помощник прокрутки применён только к {helperUsages} местам (ожидалось ≥ 9)");

        var paddingUsages = CountOccurrences(code, "SettingsScrollPadding");
        Assert.True(paddingUsages >= 8,
            $"Единый правый отступ использован только в {paddingUsages} местах (ожидалось ≥ 8)");

        Assert.DoesNotContain("Padding = new Thickness(0, 0, 4, 0)", code);
        Assert.DoesNotContain("Padding = new Thickness(0, 0, 12, 0)", code);

        // Вкладки без собственной прокрутки задают полный правый отступ полем.
        Assert.Contains("UiMetrics.SettingsContentTotalRightInset", code);
    }

    [Fact]
    public void SubTabs_UseUnifiedRightInset()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #174 (1.0.1.129): вложенные подвкладки («Настройки», «Отображение»,
        // «Базы») тоже получают единый правый отступ, а не прежние 4 DIP.
        Assert.Contains("bool nestedInInset = false", code);
        Assert.Contains("UiMetrics.SettingsContentTotalRightInset, 4", code);
        Assert.Contains("nestedInInset: true", code);

        var start = code.IndexOf("private static TabItem SubTab(", StringComparison.Ordinal);
        Assert.True(start > 0, "Не найден метод SubTab");
        var end = code.IndexOf("\n        }", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец метода SubTab");
        var block = code[start..end];

        // Issue #174 (1.0.1.133): прокрутка подвкладки создаётся помощником,
        // который задаёт отступ Border'ом внутри прокрутки (а не Padding
        // самого ScrollViewer — см. SettingsScroll).
        Assert.Contains("Content = SettingsScroll(", block);
    }

    [Fact]
    public void RightAlignedSwitches_UseFullWidthRowTemplate()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #174 (1.0.1.129): баг выравнивания — переключатель в строке меню
        // лежал в колонке фиксированной ширины 210 DIP, и дорожка оказывалась
        // в середине строки, а не у правого края.
        var start = code.IndexOf("private static Control MenuSettingsRow(", StringComparison.Ordinal);
        Assert.True(start > 0, "Не найдена строка настроек меню MenuSettingsRow");
        var end = code.IndexOf("\n        }", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец MenuSettingsRow");
        var block = code[start..end];

        Assert.DoesNotContain("Width = 210", block);
        Assert.DoesNotContain("ColumnDefinitions(\"210,*\")", block);
        Assert.Contains("ColumnDefinitions = new ColumnDefinitions(\"Auto,*\")", block);
        Assert.Contains("HorizontalAlignment = HorizontalAlignment.Stretch", block);
    }

    [Fact]
    public void ScrollInsets_AreAppliedByInnerBorderNotScrollViewerPadding()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #174 (1.0.1.133) — корневая причина «улетающей» галочки.
        // В Avalonia 11 ScrollContentPresenter.MeasureOverride меряет содержимое
        // полной шириной области прокрутки (Padding не вычитается), а
        // ArrangeOverride укладывает его уже с вычтенным Padding. Из-за
        // расхождения растянутый переключатель с переносимой подписью получал
        // DesiredSize больше доступной ширины, и вертикальный StackPanel
        // укладывал его собственной шириной (StackPanel.ArrangeOverride:
        // Math.Max(finalSize.Width, child.DesiredSize.Width)) — дорожка уезжала
        // за правый край ровно на правый Padding (на скриншоте — 48 DIP).
        var start = code.IndexOf("private static ScrollViewer SettingsScroll(", StringComparison.Ordinal);
        Assert.True(start > 0, "Не найден помощник SettingsScroll");
        var end = code.IndexOf("\n        }", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец SettingsScroll");
        var helper = code[start..end];

        // Отступ — Border ВНУТРИ прокрутки: Border вычитает Padding и при
        // измерении, и при укладке, поэтому ширины совпадают.
        Assert.Contains("Content = new Border { Child = content, Padding = padding },", helper);
        Assert.Contains("HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled", helper);
        Assert.Contains("VerticalScrollBarVisibility = ScrollBarVisibility.Auto", helper);
        Assert.Contains("AllowAutoHide = true", helper);

        // Ни одна прокрутка окна настроек не задаёт Padding самому ScrollViewer:
        // именно это давало измерение шире укладки.
        Assert.DoesNotContain("Padding = SettingsScrollPadding", code);

        // Прокрутки с боковым отступом создаются только помощником. Напрямую
        // остаются: сам помощник, предпросмотр темы, donat.png и три вкладки
        // («Базы», «Профиль», «Учётные записи»), где отступ задан Margin'ом
        // содержимого — Margin Layoutable вычитает и при измерении, и при
        // укладке, поэтому расхождения «измерено шире уложенного» там нет.
        var directScrolls = CountOccurrences(code, "new ScrollViewer");
        Assert.True(directScrolls <= 6,
            $"Прокруток создано напрямую: {directScrolls} (ожидалось ≤ 6)");

        // У этих трёх вкладок отступ всё равно есть — полем содержимого.
        Assert.Contains("UiMetrics.SettingsContentTotalRightInset, 0)", code);
        Assert.Contains("UiMetrics.SettingsSideInset, 0)", code);
    }

    [Fact]
    public void SubTabs_DisableHorizontalScrollingSoLongLabelsWrap()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #174 (1.0.1.130): пока у прокрутки подвкладки горизонтальная
        // прокрутка была Auto, содержимое мерилось бесконечной шириной, TextWrapping
        // у длинной подписи переключателя не срабатывал, и дорожка уезжала за край.
        // 1.0.1.133: помощник SettingsScroll выключает её для всех вкладок.
        var start = code.IndexOf("private static ScrollViewer SettingsScroll(", StringComparison.Ordinal);
        Assert.True(start > 0, "Не найден помощник SettingsScroll");
        var end = code.IndexOf("\n        }", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец SettingsScroll");
        Assert.Contains("HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled", code[start..end]);

        // Единственное исключение — просмотр картинки donat.png в полном размере
        // (ShowDonatImageFullAsync): там горизонтальная прокрутка нужна намеренно.
        var donat = code.IndexOf("ShowDonatImageFullAsync", StringComparison.Ordinal);
        Assert.True(donat > 0, "Не найден просмотр donat.png");
        Assert.Contains("HorizontalScrollBarVisibility = ScrollBarVisibility.Auto",
            code[donat..], StringComparison.Ordinal);

        // Подписи переключателей переносятся по словам, а не обрезаются.
        var switchBlock = ExtractSwitchBlock(code);
        Assert.Contains("TextWrapping = TextWrapping.Wrap", switchBlock, StringComparison.Ordinal);
        Assert.Contains("TextTrimming = TextTrimming.None", switchBlock, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsToggleTemplate_PinsShrinkableCaptionColumnAndFixedTrack()
    {
        var controls = ReadProjectFile("Workspace1C", "Themes", "Controls.axaml");
        var block = ExtractBetween(controls, "x:Key=\"SettingsToggle\"",
            "x:Key=\"ColumnVisibilitySwitch\"");

        // Issue #174 (1.0.1.132): колонки заданы явно — подпись «*» с MinWidth=0,
        // дорожка Auto с фиксированной шириной.
        Assert.Contains("<ColumnDefinition Width=\"*\" MinWidth=\"0\"/>", block);
        Assert.Contains("<ColumnDefinition Width=\"Auto\"/>", block);
        Assert.DoesNotContain("ColumnDefinitions=\"*,Auto\"", block);

        // Содержимое растягивается по колонке (перенос подписи получает конечную
        // ширину), дорожка прижата к правому краю и не сжимается.
        Assert.Contains("HorizontalAlignment=\"Stretch\"", block);
        Assert.Contains("MinWidth=\"0\"", block);
        Assert.Contains(
            "HorizontalContentAlignment=\"{TemplateBinding HorizontalContentAlignment}\"", block);
        Assert.Contains("Name=\"PART_Track\"", block);
        Assert.Contains("Width=\"40\"", block);
        Assert.Contains("HorizontalAlignment=\"Right\"", block);

        // Дорожка не участвует в измерении подписи: фиксированная ширина 40 и
        // отступ 12 — единственное, что она добавляет к строке.
        Assert.Contains("Margin=\"12,0,0,0\"", block);
    }

    [Fact]
    public void SettingsSwitch_CaptionColumnCanShrinkAndWraps()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");
        var block = ExtractSwitchBlock(code);

        // Issue #174 (1.0.1.132): подпись лежит в звёздной колонке, которая может
        // сжиматься (MinWidth=0), и переносится по словам; сам переключатель
        // растягивается по ширине строки. 1.0.1.133: обрезка многоточием выключена.
        Assert.Contains("ColumnDefinitions(\"Auto,*,Auto\")", block);
        Assert.Contains("grid.ColumnDefinitions[1].MinWidth = 0", block);
        Assert.Contains("TextWrapping = TextWrapping.Wrap", block);
        Assert.Contains("TextTrimming = TextTrimming.None", block);
        Assert.Contains("MinWidth = 0", block);
        Assert.Contains("HorizontalAlignment = HorizontalAlignment.Stretch", block);
        Assert.Contains("HorizontalContentAlignment = HorizontalAlignment.Stretch", block);

        // Внутри переключателя нет горизонтального StackPanel: он отдаёт
        // подписи бесконечную ширину, и перенос не срабатывает.
        Assert.DoesNotContain("Orientation = Orientation.Horizontal", block);
    }

    [Fact]
    public void SwitchRows_ArePlacedInVerticalContainersOnly()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Issue #174: строки переключателей — прямые дети вертикальных панелей,
        // поэтому получают конечную ширину (горизонтальный StackPanel дал бы
        // бесконечную и вынес дорожку за край). Проверяем самые длинные подписи.
        Assert.Contains("settingsBehavior.Children.Add(notificationsCheck)", code);
        Assert.Contains("settingsBehavior.Children.Add(catchUpCheck)", code);
        // issue #198 п.4: значок в трее переехал во вкладку «Запуск и трей» (settingsStartup).
        Assert.Contains("settingsStartup.Children.Add(trayIconCheck)", code);
        Assert.Contains("settingsBehavior.Children.Add(themeFollowsOsCheck)", code);
        Assert.Contains("displayIcons.Children.Add(check)", code);

        // Ни один переключатель не добавлен в горизонтальную панель инлайном.
        Assert.DoesNotContain("Children = { notificationsCheck", code);
        Assert.DoesNotContain("Children = { trayIconCheck", code);
        Assert.DoesNotContain("Children = { catchUpCheck", code);
    }

    [Fact]
    public void SwitchTrack_FitsInsideContentAtCommonWindowWidths()
    {
        var metrics = ReadProjectFile("Workspace1C", "Controls", "UiMetrics.Avalonia.cs");
        var controls = ReadProjectFile("Workspace1C", "Themes", "Controls.axaml");
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        // Итоговый правый отступ подвкладки (базовый запас под скроллбар + боковое поле).
        var rightInset = ParseConstant(metrics, "SettingsContentTotalRightInset");
        Assert.True(rightInset > 0, "Правый отступ подвкладки должен быть положительным");

        // Ширина дорожки и её левый отступ из шаблона SettingsToggle.
        var toggleTheme = ExtractBetween(controls, "x:Key=\"SettingsToggle\"",
            "x:Key=\"ColumnVisibilitySwitch\"");
        var trackMatch = Regex.Match(toggleTheme, @"Name=""PART_Track""\s+Width=""(\d+)""");
        Assert.True(trackMatch.Success, "Не найдена ширина дорожки PART_Track");
        var track = double.Parse(trackMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        var trackGapMatch = Regex.Match(toggleTheme, @"Margin=""(\d+),0,0,0""");
        var trackGap = trackGapMatch.Success
            ? double.Parse(trackGapMatch.Groups[1].Value, CultureInfo.InvariantCulture)
            : 12;
        var trackBlock = track + trackGap;

        // Ширина колонки вкладок и зазор контента из шаблона ConnTabControl.
        var navMatch = Regex.Match(code, @"tab\.Width = UiMetrics\.Scaled\((\d+)\)");
        Assert.True(navMatch.Success, "Не найдена ширина колонки вкладок");
        var navWidth = double.Parse(navMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        var connTheme = ExtractBetween(controls, "x:Key=\"ConnTabControl\"",
            "x:Key=\"ConnTabItem\"");
        var navGapMatch = Regex.Match(connTheme, @"Margin=""(\d+),0,0,0""");
        var navGap = navGapMatch.Success
            ? double.Parse(navGapMatch.Groups[1].Value, CultureInfo.InvariantCulture)
            : 8;

        // Внешнее поле корня окна настроек (BuildRoot: new Grid { Margin = new Thickness(16) }).
        var marginMatch = Regex.Match(code, @"new Grid \{ Margin = new Thickness\((\d+)\) \}");
        var windowMargin = marginMatch.Success
            ? double.Parse(marginMatch.Groups[1].Value, CultureInfo.InvariantCulture)
            : 16;

        // Окно настроек не сужается ниже MinWidth (960 DIP), поэтому «узкие»
        // 480–640 DIP относятся к ширине области контента подвкладки: она может
        // быть такой при масштабировании системы/компактном режиме. Инвариант
        // проверяем для ширины контента напрямую.
        Assert.Contains("MinWidth = 960;", code);

        // Натуральная ширина самой длинной подписи (для проверки переноса):
        // оценка по числу символов при кегле 13 DIP (~6.2 DIP на символ).
        var caption = ReadLongestCaption();
        var naturalCaptionWidth = caption.Length * 6.2;
        Assert.True(naturalCaptionWidth > 600,
            $"Подпись «{caption}» короче ожидаемой — проверка переноса потеряла смысл");

        foreach (var contentWidth in new[] { 480d, 640d, 800d, 1024d, 1280d })
        {
            // Правый край дорожки ≤ правого края контента.
            Assert.True(contentWidth > trackBlock,
                $"При ширине контента {contentWidth} DIP он не вмещает дорожку {trackBlock} DIP");

            var captionWidth = contentWidth - trackBlock;
            Assert.True(captionWidth > 0,
                $"При ширине контента {contentWidth} DIP подписи не остаётся места");

            // На узких ширинах подпись гарантированно переносится минимум на 2 строки.
            if (contentWidth <= 640)
            {
                Assert.True(captionWidth < naturalCaptionWidth,
                    $"При ширине контента {contentWidth} DIP подпись «{caption}» " +
                    $"({naturalCaptionWidth:F0} DIP) не переносится: колонка {captionWidth} DIP");
            }
        }

        // Для реальных ширин окна (не ниже MinWidth) проверяем весь путь:
        // окно → поле окна → колонка вкладок → зазор → правый отступ.
        foreach (var window in new[] { 960d, 1024d, 1200d, 1280d })
        {
            var content = window - 2 * windowMargin - navWidth - navGap - rightInset;
            Assert.True(content > trackBlock,
                $"При ширине окна {window} DIP контент {content} DIP не вмещает дорожку " +
                $"{trackBlock} DIP — галочка выйдет за правый край");

            var captionWidth = content - trackBlock;
            Assert.True(captionWidth >= 160,
                $"При ширине окна {window} DIP подписи остаётся только {captionWidth} DIP — " +
                "длинный текст не переносится, а выталкивает дорожку");
        }
    }

    [Fact]
    public void SubTabs_ReserveScrollBarGutterIndependentlyOfVisibility()
    {
        var code = ReadProjectFile("Workspace1C", "Views", "SettingsWindow.Avalonia.cs");

        var start = code.IndexOf("private static ScrollViewer SettingsScroll(", StringComparison.Ordinal);
        Assert.True(start > 0, "Не найден помощник SettingsScroll");
        var end = code.IndexOf("\n        }", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец SettingsScroll");
        var helper = code[start..end];

        // Issue #174 (1.0.1.132): вертикальная полоса — оверлей (AllowAutoHide),
        // поэтому её появление не отнимает ширину у строк; правый отступ уже
        // включает ScrollBarWidth и не зависит от видимости скроллбара.
        Assert.Contains("AllowAutoHide = true", helper);
        Assert.Contains("HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled", helper);

        // Подвкладка передаёт отступ, включающий запас под скроллбар.
        var subTab = code.IndexOf("private static TabItem SubTab(", StringComparison.Ordinal);
        Assert.True(subTab > 0, "Не найден метод SubTab");
        var subTabEnd = code.IndexOf("\n        }", subTab, StringComparison.Ordinal);
        Assert.True(subTabEnd > subTab, "Не найден конец метода SubTab");
        var subTabBlock = code[subTab..subTabEnd];
        Assert.Contains("UiMetrics.SettingsContentTotalRightInset", subTabBlock);
        Assert.Contains("UiMetrics.SettingsContentRightPadding", subTabBlock);
    }

    private static string ExtractSwitchBlock(string code)
    {
        var start = code.IndexOf("private static ToggleButton SettingsSwitch(", StringComparison.Ordinal);
        Assert.True(start > 0, "Не найден метод SettingsSwitch");
        var end = code.IndexOf("private static ToggleButton DisplayCheck(", start, StringComparison.Ordinal);
        Assert.True(end > start, "Не найден конец метода SettingsSwitch");
        return code[start..end];
    }

    /// <summary>
    /// Самая длинная подпись переключателя из русской локализации — та, что
    /// на скриншоте issue #174 выносила дорожку за правый край.
    /// </summary>
    private static string ReadLongestCaption()
    {
        var ru = ReadProjectFile("Workspace1C", "Localization", "Languages", "ru.json");
        var match = Regex.Match(ru,
            "\"Settings\\.General\\.ShowSystemNotifications\"\\s*:\\s*\"([^\"]+)\"");
        Assert.True(match.Success, "Не найдена подпись Settings.General.ShowSystemNotifications");
        return match.Groups[1].Value;
    }

    private static string ExtractBetween(string text, string startMarker, string endMarker)
    {
        var start = text.IndexOf(startMarker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Не найден маркер «{startMarker}»");
        var end = text.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
        Assert.True(end > start, $"Не найден маркер «{endMarker}» после «{startMarker}»");
        return text[start..end];
    }

    /// <summary>
    /// Достаёт числовое значение константы из исходника UiMetrics. Поддерживает
    /// простые суммы вида <c>12 + ScrollBarWidth</c> и ссылки на другие константы.
    /// </summary>
    private static double ParseConstant(string source, string name)
    {
        var match = Regex.Match(source, $@"public const double {Regex.Escape(name)} = ([^;]+);");
        Assert.True(match.Success, $"Не найдена константа UiMetrics.{name}");
        var expression = match.Groups[1].Value.Trim();

        var total = 0d;
        foreach (var part in expression.Split('+'))
        {
            var token = part.Trim();
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                total += value;
            else
                total += ParseConstant(source, token);
        }

        return total;
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
    }
}

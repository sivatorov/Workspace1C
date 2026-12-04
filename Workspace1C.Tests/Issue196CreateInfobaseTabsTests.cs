using System;
using System.IO;
using System.Text.Json;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты-стражи перестройки окна «Создание информационной базы» (issue #196).
/// <para>
/// Замечание 7OH: окно не помещалось в экран («еле нажал на кнопку Создать»), поля шли
/// одним плоским списком. Окно перестроено на сворачиваемые группы:
/// </para>
/// <list type="bullet">
/// <item>всегда видимый верх: «Наименование» → «Группа в списке» → «Версия платформы»;</item>
/// <item>группа «Данные ИБ» — тип базы, каталог базы (только для файловой) и серверные поля;</item>
/// <item>группа «Шаблон» — подсказка «Выберите шаблон…», путь к шаблону и дерево шаблонов;</item>
/// <item>кнопки «Создать»/«Отмена» закреплены вне прокрутки и видны всегда.</item>
/// </list>
/// <para>
/// Проверяются WPF-разметка, Avalonia-построитель (обе платформы идентичны), видимость полей
/// по типу базы и ключи локализации в ru.json/en.json.
/// </para>
/// </summary>
public sealed class Issue196CreateInfobaseTabsTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Workspace1C", "Views")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Workspace1C.Tests")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Корень репозитория не найден из тестового каталога.");
    }

    private static string ReadProjectFile(params string[] parts)
    {
        var relativePath = Path.Combine(parts);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    private static string WpfXaml() =>
        ReadProjectFile("Workspace1C", "Views", "CreateInfobaseWindow.xaml");

    private static string WpfCode() =>
        ReadProjectFile("Workspace1C", "Views", "CreateInfobaseWindow.xaml.cs");

    private static string AvaloniaCode() =>
        ReadProjectFile("Workspace1C", "Views", "CreateInfobaseWindow.Avalonia.cs");

    // ===================== Всегда видимый верх (WPF) =====================

    [Fact]
    public void Wpf_TopFieldsOrder_NameGroupPlatform()
    {
        // Issue #196: порядок «Наименование» → «Группа в списке» → «Версия платформы»
        // (неважно, какой тип базы) — эти поля видно всегда.
        var xaml = WpfXaml();

        var namePos = xaml.IndexOf("CreateInfobase.NameLabel", StringComparison.Ordinal);
        var groupPos = xaml.IndexOf("CreateInfobase.GroupLabel", StringComparison.Ordinal);
        var platPos = xaml.IndexOf("CreateInfobase.PlatformVersionLabel", StringComparison.Ordinal);

        Assert.True(namePos >= 0, "Поле «Наименование» не найдено в разметке.");
        Assert.True(groupPos > namePos, "«Группа в списке» должна идти ПОСЛЕ «Наименование».");
        Assert.True(platPos > groupPos, "«Версия платформы» должна идти ПОСЛЕ «Группа в списке».");

        // Группа «Данные ИБ» — ниже всегда видимого верха.
        var dataPos = xaml.IndexOf("x:Name=\"DataGroupExpander\"", StringComparison.Ordinal);
        Assert.True(dataPos > platPos, "Сворачиваемые группы должны идти ниже всегда видимого верха.");
    }

    [Fact]
    public void Wpf_HasCollapsibleGroupsWithLocalizedHeaders()
    {
        // Issue #196: серверные поля — в группе «Данные ИБ», шаблон — в группе «Шаблон»;
        // обе группы сворачиваемые (Expander) и локализованы (без хардкода).
        var xaml = WpfXaml();

        Assert.Contains("x:Name=\"DataGroupExpander\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"{loc:Loc CreateInfobase.GroupDataIb}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"TemplateGroup\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"{loc:Loc CreateInfobase.GroupTemplate}\"", xaml, StringComparison.Ordinal);
        // Единый стиль раскрывающихся групп.
        Assert.Contains("GroupExpanderStyle", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_DataGroupContainsTypeFileServer_AndPrecedesTemplateGroup()
    {
        // «Данные ИБ»: тип базы, каталог базы (файловая), серверные поля — до группы «Шаблон».
        var xaml = WpfXaml();

        var dataPos = xaml.IndexOf("x:Name=\"DataGroupExpander\"", StringComparison.Ordinal);
        var typePos = xaml.IndexOf("x:Name=\"TypeBox\"", StringComparison.Ordinal);
        var filePos = xaml.IndexOf("x:Name=\"FilePanel\"", StringComparison.Ordinal);
        var serverPos = xaml.IndexOf("x:Name=\"ServerPanel\"", StringComparison.Ordinal);
        var tplPos = xaml.IndexOf("x:Name=\"TemplateGroup\"", StringComparison.Ordinal);

        Assert.True(dataPos >= 0, "Группа «Данные ИБ» не найдена.");
        Assert.True(typePos > dataPos, "Тип базы должен быть внутри группы «Данные ИБ».");
        Assert.True(filePos > typePos, "Каталог базы должен идти после типа базы.");
        Assert.True(serverPos > filePos, "Серверные поля должны идти после каталога базы.");
        Assert.True(tplPos > serverPos, "Группа «Шаблон» должна идти после «Данные ИБ».");
    }

    [Fact]
    public void Wpf_ServerFieldsInsideServerPanel()
    {
        // Все серверные поля (issue #305) остаются в группе «Данные ИБ» (внутри ServerPanel).
        var xaml = WpfXaml();
        var serverPos = xaml.IndexOf("x:Name=\"ServerPanel\"", StringComparison.Ordinal);
        Assert.True(serverPos >= 0, "Панель серверных полей ServerPanel не найдена.");

        foreach (var marker in new[]
                 {
                     "x:Name=\"ServerBox\"", "x:Name=\"RefBox\"", "x:Name=\"DbmsBox\"",
                     "x:Name=\"DbServerBox\"", "x:Name=\"DbPortBox\"", "x:Name=\"DbNameBox\"",
                     "x:Name=\"DbUserBox\"", "x:Name=\"DbPwdBox\"",
                     "x:Name=\"CreateDbCheck\"", "x:Name=\"BlockJobsCheck\"", "x:Name=\"ForbidSpeechCheck\""
                 })
        {
            var pos = xaml.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(pos > serverPos, $"{marker} должен быть внутри группы «Данные ИБ».");
        }
    }

    [Fact]
    public void Wpf_TemplateHintInsideTemplateGroup()
    {
        // Issue #196: надпись «Выберите шаблон…» (HintText) перенесена из-под «Группа в списке»
        // в группу «Шаблон»; подсказка пустого создания (EmptyHintText) — в «Данные ИБ».
        var xaml = WpfXaml();

        var dataPos = xaml.IndexOf("x:Name=\"DataGroupExpander\"", StringComparison.Ordinal);
        var tplPos = xaml.IndexOf("x:Name=\"TemplateGroup\"", StringComparison.Ordinal);
        var hintPos = xaml.IndexOf("x:Name=\"HintText\"", StringComparison.Ordinal);
        var emptyHintPos = xaml.IndexOf("x:Name=\"EmptyHintText\"", StringComparison.Ordinal);

        Assert.True(hintPos > tplPos, "Подсказка «Выберите шаблон» должна быть внутри группы «Шаблон».");
        Assert.True(emptyHintPos > dataPos && emptyHintPos < tplPos,
            "Подсказка пустого создания должна быть внутри группы «Данные ИБ».");
    }

    [Fact]
    public void Wpf_ButtonsOutsideScroll_AlwaysVisible()
    {
        // Issue #196: кнопки «Создать»/«Отмена» закреплены вне прокрутки (нижняя строка),
        // поэтому всегда видны, даже если поля прокручиваются.
        var xaml = WpfXaml();

        Assert.Contains("<ScrollViewer Grid.Row=\"1\"", xaml, StringComparison.Ordinal);
        Assert.Contains("<StackPanel Grid.Row=\"2\" Orientation=\"Horizontal\" HorizontalAlignment=\"Right\"",
            xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_FileBase_ShowsOnlyDirInDataGroup()
    {
        // Issue #196: для файловой базы в «Данные ИБ» видна только строка «Каталог базы»
        // (FilePanel), серверные поля (ServerPanel) скрыты.
        var code = WpfCode();

        Assert.Contains("FilePanel.Visibility = isFile ? Visibility.Visible : Visibility.Collapsed;",
            code, StringComparison.Ordinal);
        Assert.Contains("ServerPanel.Visibility = isFile ? Visibility.Collapsed : Visibility.Visible;",
            code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_UsesWorkAreaPolicyForWindowHeight()
    {
        // Issue #196: окно ограничивается рабочей областью монитора — иначе нижние кнопки
        // уходили за край экрана на экранах 768 px с масштабированием.
        var code = WpfCode();

        Assert.Contains("ApplyWorkAreaLimits", code, StringComparison.Ordinal);
        Assert.Contains("DialogWorkAreaPolicy.MaxHeight", code, StringComparison.Ordinal);
    }

    // ===================== Avalonia (идентично WPF) =====================

    [Fact]
    public void Avalonia_TopFieldsOrder_NameGroupPlatform()
    {
        var src = AvaloniaCode();

        var namePos = src.IndexOf("CreateInfobase.NameLabel", StringComparison.Ordinal);
        var groupPos = src.IndexOf("CreateInfobase.GroupLabel", StringComparison.Ordinal);
        var platPos = src.IndexOf("CreateInfobase.PlatformVersionLabel", StringComparison.Ordinal);

        Assert.True(namePos >= 0, "Поле «Наименование» не найдено в построителе Avalonia.");
        Assert.True(groupPos > namePos, "«Группа в списке» должна идти ПОСЛЕ «Наименование».");
        Assert.True(platPos > groupPos, "«Версия платформы» должна идти ПОСЛЕ «Группа в списке».");
    }

    [Fact]
    public void Avalonia_HasDataAndTemplateExpandersWithHeaders()
    {
        var src = AvaloniaCode();

        Assert.Contains("new Expander", src, StringComparison.Ordinal);
        Assert.Contains("Header = LocalizationManager.T(\"CreateInfobase.GroupDataIb\")", src, StringComparison.Ordinal);
        Assert.Contains("Header = LocalizationManager.T(\"CreateInfobase.GroupTemplate\")", src, StringComparison.Ordinal);
        Assert.Contains("Content = dataContent", src, StringComparison.Ordinal);
        Assert.Contains("Content = tplPanel", src, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_DataGroupOrder_TypeFileServer()
    {
        // Внутри группы «Данные ИБ» порядок: тип базы → каталог базы → серверные поля.
        var src = AvaloniaCode();

        var typePos = src.IndexOf("dataPanel.Children.Add(typeField)", StringComparison.Ordinal);
        var filePos = src.IndexOf("dataPanel.Children.Add(_filePanel)", StringComparison.Ordinal);
        var serverPos = src.IndexOf("dataPanel.Children.Add(_serverPanel)", StringComparison.Ordinal);

        Assert.True(typePos >= 0, "Тип базы не добавляется в группу «Данные ИБ».");
        Assert.True(filePos > typePos, "Каталог базы должен идти после типа базы.");
        Assert.True(serverPos > filePos, "Серверные поля должны идти после каталога базы.");
    }

    [Fact]
    public void Avalonia_TemplateHintAddedToTemplatePanel()
    {
        // Issue #196: подсказка «Выберите шаблон…» добавляется первой в tplPanel группы «Шаблон».
        var src = AvaloniaCode();

        var tplPanelPos = src.IndexOf("var tplPanel = new StackPanel();", StringComparison.Ordinal);
        var hintPos = src.IndexOf("Text = LocalizationManager.T(\"CreateInfobase.HintTemplate\")", StringComparison.Ordinal);

        Assert.True(tplPanelPos >= 0, "Панель шаблона не найдена.");
        Assert.True(hintPos > tplPanelPos, "Подсказка шаблона должна добавляться внутри панели шаблона.");
    }

    [Fact]
    public void Avalonia_EmptyHintInsideDataGroup()
    {
        var src = AvaloniaCode();

        Assert.Contains("Text = LocalizationManager.T(\"CreateInfobase.HintEmpty\")", src, StringComparison.Ordinal);
        Assert.Contains("dataContent.Children.Add(emptyHint)", src, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_FileBaseVisibility()
    {
        // Issue #196: для файловой базы видна только панель каталога, серверные поля скрыты.
        var src = AvaloniaCode();

        Assert.Contains("_filePanel.IsVisible = isFile;", src, StringComparison.Ordinal);
        Assert.Contains("_serverPanel.IsVisible = !isFile;", src, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_UsesWorkAreaPolicyForWindowHeight()
    {
        var src = AvaloniaCode();

        Assert.Contains("ApplyWorkAreaLimits", src, StringComparison.Ordinal);
        Assert.Contains("DialogWorkAreaPolicy.MaxHeight", src, StringComparison.Ordinal);
    }

    // ===================== Локализация =====================

    [Fact]
    public void Localization_HasGroupKeysInBothLanguages()
    {
        var ru = ReadProjectFile("Workspace1C", "Localization", "Languages", "ru.json");
        var en = ReadProjectFile("Workspace1C", "Localization", "Languages", "en.json");

        Assert.Contains("\"CreateInfobase.GroupDataIb\"", ru, StringComparison.Ordinal);
        Assert.Contains("\"CreateInfobase.GroupTemplate\"", ru, StringComparison.Ordinal);
        Assert.Contains("\"CreateInfobase.GroupDataIb\"", en, StringComparison.Ordinal);
        Assert.Contains("\"CreateInfobase.GroupTemplate\"", en, StringComparison.Ordinal);
    }

    [Fact]
    public void Localization_RussianGroupTitlesAreHumanReadable()
    {
        // В тестовой среде LocalizationManager не инициализирован — читаем словарь напрямую.
        using var doc = JsonDocument.Parse(
            ReadProjectFile("Workspace1C", "Localization", "Languages", "ru.json"));
        var strings = doc.RootElement.GetProperty("strings");

        Assert.Equal("Данные ИБ", strings.GetProperty("CreateInfobase.GroupDataIb").GetString());
        Assert.Equal("Шаблон", strings.GetProperty("CreateInfobase.GroupTemplate").GetString());
    }

    // ===================== Issue #196, п.1: заголовки групп не обрезаются =====================

    private static string LightTheme() =>
        ReadProjectFile("Workspace1C", "Themes", "LightTheme.xaml");

    private static string DarkTheme() =>
        ReadProjectFile("Workspace1C", "Themes", "DarkTheme.xaml");

    /// <summary>
    /// Вырезает XAML-блок стиля по ключу (от открывающего <Style ... до парного </Style>).
    /// </summary>
    private static string ExtractStyleBlock(string xaml, string styleKey)
    {
        var startMarker = $"x:Key=\"{styleKey}\"";
        var start = xaml.IndexOf(startMarker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Стиль {styleKey} не найден.");
        var open = xaml.LastIndexOf("<Style", start, StringComparison.Ordinal);
        Assert.True(open >= 0, $"Открывающий тег стиля {styleKey} не найден.");
        var close = xaml.IndexOf("</Style>", open, StringComparison.Ordinal);
        Assert.True(close > open, $"Закрывающий тег стиля {styleKey} не найден.");
        return xaml.Substring(open, close - open + "</Style>".Length);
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

    [Theory]
    [InlineData("LightTheme.xaml")]
    [InlineData("DarkTheme.xaml")]
    public void Wpf_GroupExpanderHeader_OptsOutOfImplicitToggleStyle(string themeFile)
    {
        // Issue #196 (п.1): на кнопку-заголовок Expander накладывался неявный стиль
        // MaterialDesign ToggleButton («переключатель»: Width=52, Height=32). Из-за
        // фиксированной ширины 52 заголовок сжимался и обрезался («Данные ИБ» → «Дан»),
        // а кнопка центрировалась. Style="{x:Null}" отключает неявный стиль.
        var xaml = ReadProjectFile("Workspace1C", "Themes", themeFile);
        var block = ExtractStyleBlock(xaml, "GroupExpanderStyle");

        Assert.Contains("x:Name=\"HeaderSite\"", block, StringComparison.Ordinal);
        Assert.Contains("Style=\"{x:Null}\"", block, StringComparison.Ordinal);
        // Заголовок не должен наследовать фиксированную ширину неявного стиля.
        Assert.DoesNotContain("Width=\"52\"", block, StringComparison.Ordinal);
        Assert.DoesNotContain("Height=\"32\"", block, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("LightTheme.xaml")]
    [InlineData("DarkTheme.xaml")]
    public void Wpf_GroupExpanderHeader_FullWidthAndWraps(string themeFile)
    {
        // Issue #196 (п.1): заголовок занимает всю ширину строки и переносится при узком
        // окне, а не обрезается; обрезки (TextTrimming) быть не должно.
        var xaml = ReadProjectFile("Workspace1C", "Themes", themeFile);
        var block = ExtractStyleBlock(xaml, "GroupExpanderStyle");

        Assert.Contains(
            "Content=\"{Binding Header, RelativeSource={RelativeSource AncestorType=Expander}}\"",
            block, StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment=\"Stretch\"", block, StringComparison.Ordinal);
        Assert.Contains("TextWrapping=\"Wrap\"", block, StringComparison.Ordinal);
        Assert.DoesNotContain("TextTrimming", block, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_GroupExpanderStylePresentInBothThemes()
    {
        // Обе темы (светлая/тёмная) содержат одинаково исправленный стиль групп.
        Assert.Contains("x:Key=\"GroupExpanderStyle\"", LightTheme(), StringComparison.Ordinal);
        Assert.Contains("x:Key=\"GroupExpanderStyle\"", DarkTheme(), StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_GroupExpanders_StretchToFullWidth()
    {
        // Issue #196 (п.1): неявная Fluent-тема задаёт Expander HorizontalAlignment=Left —
        // группы получали разную ширину (346 vs 566) и «разъезжались», заголовок мог
        // обрезаться при узком окне. Оба Expander'а («Данные ИБ» и «Шаблон») растягиваются
        // на всю ширину — как в WPF.
        var src = AvaloniaCode();
        var stretch = CountOccurrences(src, "HorizontalAlignment = HorizontalAlignment.Stretch");
        Assert.True(stretch >= 2,
            "Оба Expander'а («Данные ИБ» и «Шаблон») должны растягиваться на всю ширину (Stretch).");

        // Растягивание задано именно в блоках создания групп (рядом с их заголовками).
        var dataPos = src.IndexOf("CreateInfobase.GroupDataIb", StringComparison.Ordinal);
        var tplPos = src.IndexOf("CreateInfobase.GroupTemplate", StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment = HorizontalAlignment.Stretch", src.Substring(dataPos, 200), StringComparison.Ordinal);
        Assert.Contains("HorizontalAlignment = HorizontalAlignment.Stretch", src.Substring(tplPos, 200), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ru.json")]
    [InlineData("en.json")]
    public void Localization_GroupTitlesPresentAndNotTruncated(string langFile)
    {
        // Issue #196 (п.1): заголовки групп заданы в обеих локалях (RU/EN), не пусты и
        // без обрезающих многоточий — надписи должны читаться целиком.
        using var doc = JsonDocument.Parse(
            ReadProjectFile("Workspace1C", "Localization", "Languages", langFile));
        var strings = doc.RootElement.GetProperty("strings");

        var data = strings.GetProperty("CreateInfobase.GroupDataIb").GetString();
        var template = strings.GetProperty("CreateInfobase.GroupTemplate").GetString();

        Assert.False(string.IsNullOrWhiteSpace(data), $"{langFile}: пустой заголовок «Данные ИБ».");
        Assert.False(string.IsNullOrWhiteSpace(template), $"{langFile}: пустой заголовок «Шаблон».");
        Assert.DoesNotContain("…", data);
        Assert.DoesNotContain("...", data);
        Assert.DoesNotContain("…", template);
        Assert.DoesNotContain("...", template);
    }

    // ============ Issue #196, п.2: развёрнута одна верхняя группа, окно в экран ============

    [Fact]
    public void Wpf_TemplateGroupCollapsed_DataGroupExpandedByDefault()
    {
        // Issue #196 (п.2): по умолчанию развёрнута только верхняя группа «Данные ИБ»,
        // группа «Шаблон» — свёрнута, поэтому окно ниже и помещается в экран без прокрутки.
        var xaml = WpfXaml();

        var data = xaml.IndexOf("x:Name=\"DataGroupExpander\"", StringComparison.Ordinal);
        Assert.True(data >= 0, "Группа «Данные ИБ» не найдена.");
        Assert.Contains("IsExpanded=\"True\"", xaml.Substring(data, 160), StringComparison.Ordinal);

        var tpl = xaml.IndexOf("x:Name=\"TemplateGroup\"", StringComparison.Ordinal);
        Assert.True(tpl >= 0, "Группа «Шаблон» не найдена.");
        Assert.Contains("IsExpanded=\"False\"", xaml.Substring(tpl, 160), StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_GroupState_FromSharedPolicy()
    {
        // Начальное состояние групп и сворачивание считаются общей политикой
        // CreateInfobaseGroupState — одинаково для WPF и Avalonia.
        var code = WpfCode();

        Assert.Contains("CreateInfobaseGroupState.VisibleGroupCount", code, StringComparison.Ordinal);
        Assert.Contains("CreateInfobaseGroupState.IsExpandedInitially", code, StringComparison.Ordinal);
        Assert.Contains("CreateInfobaseGroupState.IsCollapsible", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_SingleGroup_NotCollapsible()
    {
        // Issue #196 (п.2): единственная группа (пустая файловая база) не сворачивается —
        // присоединённое свойство ExpanderExtensions.CanCollapse выключает сворачивание.
        var code = WpfCode();
        Assert.Contains("ExpanderExtensions.SetCanCollapse", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_StartHeight_FromSharedPolicy()
    {
        // Issue #196 (п.2): стартовая высота окна берётся из общей политики (под одну группу).
        var code = WpfCode();
        Assert.Contains("CreateInfobaseWindowLayout.StartHeight", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_ExpanderHeader_RespectsCanCollapse()
    {
        // Обе темы: кнопка-заголовок привязана к CanCollapse, а символ сворачивания
        // скрывается, когда группа несворачиваемая.
        foreach (var themeFile in new[] { "LightTheme.xaml", "DarkTheme.xaml" })
        {
            var xaml = ReadProjectFile("Workspace1C", "Themes", themeFile);
            var block = ExtractStyleBlock(xaml, "GroupExpanderStyle");

            Assert.Contains("controls:ExpanderExtensions.CanCollapse", block, StringComparison.Ordinal);
            Assert.Contains("Property=\"IsHitTestVisible\" Value=\"False\"", block, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Avalonia_TemplateGroupCollapsed_DataGroupExpandedByDefault()
    {
        // Issue #196 (п.2): верхняя группа «Данные ИБ» развёрнута (DataGroupIndex),
        // группа «Шаблон» свёрнута (TemplateGroupIndex) — через общую политику.
        var src = AvaloniaCode();

        var data = src.IndexOf("CreateInfobase.GroupDataIb", StringComparison.Ordinal);
        Assert.True(data >= 0, "Группа «Данные ИБ» не найдена.");
        Assert.Contains("CreateInfobaseGroupState.DataGroupIndex", src.Substring(data, 260), StringComparison.Ordinal);

        var tpl = src.IndexOf("CreateInfobase.GroupTemplate", StringComparison.Ordinal);
        Assert.True(tpl >= 0, "Группа «Шаблон» не найдена.");
        Assert.Contains("CreateInfobaseGroupState.TemplateGroupIndex", src.Substring(tpl, 260), StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_SingleGroup_NotCollapsible()
    {
        // Issue #196 (п.2): единственная группа не сворачивается — класс «nocollapse»
        // и страховочный возврат в развёрнутое состояние.
        var src = AvaloniaCode();

        Assert.Contains("CreateInfobaseGroupState.IsCollapsible", src, StringComparison.Ordinal);
        Assert.Contains("MakeExpanderNonCollapsible", src, StringComparison.Ordinal);
        Assert.Contains("Classes.Add(\"nocollapse\")", src, StringComparison.Ordinal);
        Assert.Contains("Expander.IsExpandedProperty", src, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_NonCollapseStylePresent()
    {
        // Стиль «Expander.nocollapse» (ControlDefaults.axaml) отключает кнопку-заголовок
        // и прячет шеврон Fluent-темы у несворачиваемой группы.
        var axaml = ReadProjectFile("Workspace1C", "Themes", "ControlDefaults.axaml");
        Assert.Contains("Expander.nocollapse", axaml, StringComparison.Ordinal);
        Assert.Contains("IsHitTestVisible", axaml, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_StartHeight_FromSharedPolicy()
    {
        // Issue #196 (п.2): стартовые размеры окна берутся из общей политики.
        var src = AvaloniaCode();
        Assert.Contains("CreateInfobaseWindowLayout.StartHeight", src, StringComparison.Ordinal);
        Assert.Contains("CreateInfobaseWindowLayout.MinHeight", src, StringComparison.Ordinal);
    }
}

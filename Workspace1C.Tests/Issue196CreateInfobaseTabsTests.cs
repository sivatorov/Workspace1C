using System;
using System.IO;
using System.Text.Json;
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
}

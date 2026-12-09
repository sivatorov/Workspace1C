using System;
using System.IO;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #207 «Кнопка Очистить в поле поиска по настройкам»: страж структуры UI.
/// Полноценные UI-тесты недоступны (WPF/Avalonia требуют реального окна), поэтому
/// проверяются разметка WPF, код очистки WPF/Avalonia и локализация RU/EN.
///
/// Ожидаемое поведение: кнопка «✕» видна только при непустом запросе, по нажатию
/// очищает текст и возвращает фокус; пустой запрос закрывает попап результатов
/// (существующая логика issue #201).
/// </summary>
public sealed class Issue207SettingsSearchClearTests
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

    private static string ReadSource(params string[] parts)
    {
        var relativePath = Path.Combine(parts);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        Assert.True(File.Exists(fullPath), $"Файл проекта не найден: {relativePath}");
        return File.ReadAllText(fullPath);
    }

    private static string WpfXaml() => ReadSource("Workspace1C", "Views", "SettingsWindow.xaml");
    private static string WpfSearchCode() => ReadSource("Workspace1C", "Views", "SettingsWindow.Search.cs");
    private static string AvaloniaSearchCode() => ReadSource("Workspace1C", "Views", "SettingsWindow.Avalonia.Search.cs");

    // ===================== WPF: разметка кнопки очистки =====================

    [Fact]
    public void Wpf_HasClearButton_InSearchGrid()
    {
        var xaml = WpfXaml();
        Assert.Contains("x:Name=\"SettingsSearchClearButton\"", xaml, StringComparison.Ordinal);
        // Кнопка привязана к обработчику очистки.
        Assert.Contains("Click=\"OnSettingsSearchClear\"", xaml, StringComparison.Ordinal);
        // Подпись/подсказка — через ключ локализации, без «хардкода».
        Assert.Contains("ToolTip=\"{loc:Loc Settings.Search.Clear}\"", xaml, StringComparison.Ordinal);
        // Значок «✕» — тот же ресурс, что и в прочих полях очистки проекта.
        Assert.Contains("IconClose", xaml, StringComparison.Ordinal);
    }

    // ===================== WPF: код очистки =====================

    [Fact]
    public void Wpf_ClearHandler_ResetsTextAndFocus()
    {
        var code = WpfSearchCode();
        Assert.Contains("OnSettingsSearchClear", code, StringComparison.Ordinal);
        Assert.Contains("SettingsSearchBox.Text = string.Empty", code, StringComparison.Ordinal);
        Assert.Contains("SettingsSearchBox.Focus()", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_ClearButtonVisibility_TracksQuery()
    {
        var code = WpfSearchCode();
        // Видимость кнопки вычисляется из наличия запроса.
        Assert.Contains("SettingsSearchClearButton.Visibility", code, StringComparison.Ordinal);
        Assert.Contains("hasQuery ? Visibility.Visible : Visibility.Collapsed", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Wpf_EmptyQuery_ClosesPopup()
    {
        var code = WpfSearchCode();
        // Очистка поля даёт пустой запрос → попап и «ничего не найдено» закрываются.
        Assert.Contains("SettingsSearchPopup.IsOpen = false", code, StringComparison.Ordinal);
    }

    // ===================== Avalonia: код кнопки очистки =====================

    [Fact]
    public void Avalonia_HasClearButton()
    {
        var code = AvaloniaSearchCode();
        Assert.Contains("_settingsSearchClearButton", code, StringComparison.Ordinal);
        Assert.Contains("IconHelper.MakeIcon(\"IconClose\"", code, StringComparison.Ordinal);
        Assert.Contains("LocalizationManager.T(\"Settings.Search.Clear\")", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_ClearButton_ResetsTextAndFocus()
    {
        var code = AvaloniaSearchCode();
        Assert.Contains("_settingsSearchBox.Text = string.Empty", code, StringComparison.Ordinal);
        Assert.Contains("_settingsSearchBox.Focus()", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_ClearButtonVisibility_TracksQuery()
    {
        var code = AvaloniaSearchCode();
        Assert.Contains("_settingsSearchClearButton.IsVisible = hasQuery", code, StringComparison.Ordinal);
    }

    [Fact]
    public void Avalonia_ClearButton_IsPlacedNextToSearchBox()
    {
        var code = AvaloniaSearchCode();
        // Поле и кнопка — в одной ячейке (searchBoxHost): кнопка справа от поля.
        Assert.Contains("searchBoxHost.Children.Add(_settingsSearchBox)", code, StringComparison.Ordinal);
        Assert.Contains("searchBoxHost.Children.Add(_settingsSearchClearButton)", code, StringComparison.Ordinal);
        Assert.Contains("Grid.SetColumn(_settingsSearchClearButton, 1)", code, StringComparison.Ordinal);
    }

    // ===================== Локализация RU/EN =====================

    [Theory]
    [InlineData("ru")]
    [InlineData("en")]
    public void Localization_HasClearKey(string language)
    {
        var json = ReadSource("Workspace1C", "Localization", "Languages", $"{language}.json");
        Assert.Contains("\"Settings.Search.Clear\":", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Localization_ClearValues_AreHumanReadable()
    {
        var ru = ReadSource("Workspace1C", "Localization", "Languages", "ru.json");
        var en = ReadSource("Workspace1C", "Localization", "Languages", "en.json");
        Assert.Contains("\"Settings.Search.Clear\": \"Очистить поиск\"", ru, StringComparison.Ordinal);
        Assert.Contains("\"Settings.Search.Clear\": \"Clear search\"", en, StringComparison.Ordinal);
    }
}

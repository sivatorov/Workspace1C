using System;
using System.Collections.Generic;
using System.Linq;

namespace Workspace1C.Services;

/// <summary>
/// Готовые пресеты ключей командной строки запуска 1С:Предприятие для конструктора
/// параметров запуска (<c>LaunchParametersWindow</c>) и быстрого объединения без дубликатов.
/// </summary>
public static class LaunchParameterPresets
{
    public sealed record Preset(string Id, string TitleKey, string FallbackTitle, string Parameters);

    public static IReadOnlyList<Preset> All { get; } = new[]
    {
        new Preset("debug", "LaunchPreset.Debug", "Отладка (/Debug)", "/Debug -http -attach"),
        new Preset("test_client", "LaunchPreset.TestClient", "Тест-клиент (/TestClient)", "/TestClient"),
        new Preset("no_dialogs", "LaunchPreset.NoDialogs", "Без стартовых диалогов", "/DisableStartupMessages /DisableStartupDialogs"),
        new Preset("no_hw_lic", "LaunchPreset.NoHwLic", "Без аппаратных лицензий", "/UseHwLicenses-"),
        new Preset("execute_epf", "LaunchPreset.Execute", "Запуск обработки (/Execute)", "/Execute \"\"")
    };

    /// <summary>
    /// Добавляет ключи пресета к существующей строке параметров запуска без дублирования
    /// уже присутствующих токенов (сравнение без учёта регистра).
    /// </summary>
    public static string Merge(string? currentParameters, string presetParameters)
    {
        var current = (currentParameters ?? string.Empty).Trim();
        var preset = (presetParameters ?? string.Empty).Trim();
        if (preset.Length == 0)
            return current;
        if (current.Length == 0)
            return preset;

        // Если пресет целиком уже присутствует в строке — ничего не меняем.
        if (current.Contains(preset, StringComparison.OrdinalIgnoreCase))
            return current;

        var existingTokens = new HashSet<string>(
            current.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            StringComparer.OrdinalIgnoreCase);

        var tokensToAdd = new List<string>();
        foreach (var token in preset.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token == "\"\"" || !existingTokens.Contains(token))
                tokensToAdd.Add(token);
        }

        return tokensToAdd.Count == 0
            ? current
            : current + " " + string.Join(' ', tokensToAdd);
    }
}

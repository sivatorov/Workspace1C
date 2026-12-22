using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Описание ситуации «у базы задана платформа, которой нет на компьютере»
/// (issue #218): запрошенная версия, список установленных версий и новейшая
/// установленная версия для автоматического фолбэка.
/// </summary>
/// <param name="Requested">Запрошенная версия платформы (без суффикса разрядности).</param>
/// <param name="Installed">Установленные версии платформы (новейшие — первыми, без повторов).</param>
/// <param name="Suggested">Выбираемая версия — новейшая установленная нужной разрядности
/// (если такой нет — новейшая другой разрядности).</param>
public sealed record PlatformUnavailableInfo(
    string Requested,
    IReadOnlyList<string> Installed,
    string Suggested);

/// <summary>
/// Определяет ситуацию «у базы задана платформа, которой нет на компьютере» (issue #218),
/// выбирает новейшую установленную платформу для автоматического запуска (как штатный
/// стартер 1С, без модального диалога) и формирует понятное сообщение об ошибке, если
/// запуск всё же не удался или на компьютере вообще не установлено ни одной платформы.
/// Общая часть для Windows (WPF) и Linux (Avalonia).
/// </summary>
public static class PlatformFallbackAdvisor
{
    /// <summary>
    /// Анализирует установленные платформы и возвращает описание проблемы либо null,
    /// если версия у базы не задана, запрошенная версия установлена (проблема в другом)
    /// или платформ нет вовсе (тогда уместно прежнее сообщение «платформа не найдена»).
    /// </summary>
    public static PlatformUnavailableInfo? Describe(Infobase infobase, OneCArchitecture preferred)
    {
        if (infobase is null)
            return null;

        return Describe(
            infobase.PlatformVersion,
            preferred,
            PlatformVersionService.FindPlatformVersionDirs("64").Select(v => v.Version),
            PlatformVersionService.FindPlatformVersionDirs("32").Select(v => v.Version));
    }

    /// <summary>Чистая логика анализа (без обращения к файловой системе) — для тестов.</summary>
    internal static PlatformUnavailableInfo? Describe(
        string? requestedVariant,
        OneCArchitecture preferred,
        IEnumerable<string> installed64,
        IEnumerable<string> installed32)
    {
        if (string.IsNullOrWhiteSpace(requestedVariant))
            return null;

        PlatformVersionService.ParseVariant(requestedVariant, out var requested, out _);
        requested = (requested ?? string.Empty).Trim();
        if (requested.Length == 0)
            return null;

        var list64 = Normalize(installed64);
        var list32 = Normalize(installed32);
        var all = list64.Concat(list32)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (all.Count == 0)
            return null;

        // Запрошенная версия (точная или префикс «8.3», «8.3.27») установлена —
        // отказ запуска вызван иной причиной, предлагать другую платформу не нужно.
        if (all.Any(v => Matches(requested, v)))
            return null;

        var primary = preferred == OneCArchitecture.x64 ? list64 : list32;
        var secondary = preferred == OneCArchitecture.x64 ? list32 : list64;
        var suggested = Newest(primary) ?? Newest(secondary);
        if (suggested is null)
            return null;

        all.Sort((a, b) => Compare(b, a));
        return new PlatformUnavailableInfo(requested, all, suggested);
    }

    /// <summary>
    /// Формирует понятное сообщение об ошибке, если запуск базы не удался даже после
    /// автоматического фолбэка (или на компьютере вообще не установлено ни одной платформы).
    /// </summary>
    public static string BuildLaunchErrorMessage(Infobase? infobase, OneCArchitecture preferred)
    {
        return BuildLaunchErrorMessage(
            infobase?.Name,
            infobase?.PlatformVersion,
            preferred,
            PlatformVersionService.FindPlatformVersionDirs("64").Select(v => v.Version),
            PlatformVersionService.FindPlatformVersionDirs("32").Select(v => v.Version));
    }

    /// <summary>Чистая логика формирования текста ошибки запуска (без ФС) — для тестов.</summary>
    internal static string BuildLaunchErrorMessage(
        string? infobaseName,
        string? requestedVariant,
        OneCArchitecture preferred,
        IEnumerable<string> installed64,
        IEnumerable<string> installed32)
    {
        var list64 = Normalize(installed64);
        var list32 = Normalize(installed32);

        if (list64.Count == 0 && list32.Count == 0)
        {
            return Localization.LocalizationManager.T("Launcher.PlatformNotFoundTitle")
                + "\n"
                + Localization.LocalizationManager.T("Launcher.PlatformVersionHint");
        }

        if (!string.IsNullOrWhiteSpace(infobaseName))
        {
            var info = Describe(requestedVariant, preferred, list64, list32);
            if (info is not null)
                return BuildMessage(infobaseName!, info, withOffer: false);
        }

        return Localization.LocalizationManager.T("Main.OperationFailedDefault");
    }

    /// <summary>Текст сообщения: запрошенная версия, список установленных и (опционально) вопрос о запуске.</summary>
    public static string BuildMessage(string infobaseName, PlatformUnavailableInfo info, bool withOffer)
    {
        var list = string.Join("\n", info.Installed.Select(v => "• " + v));
        var text = string.Format(
            Localization.LocalizationManager.T("Launcher.PlatformMissingFormat"),
            infobaseName, info.Requested, list);
        if (withOffer)
            text += "\n\n" + string.Format(
                Localization.LocalizationManager.T("Launcher.PlatformOfferFormat"), info.Suggested);
        return text;
    }

    /// <summary>Версия установлена: точное совпадение либо запрошенная — префикс по границе сегмента.</summary>
    internal static bool Matches(string requested, string installed)
        => string.Equals(requested, installed, StringComparison.OrdinalIgnoreCase)
           || installed.StartsWith(requested + ".", StringComparison.OrdinalIgnoreCase);

    /// <summary>Числовое сравнение номеров версий 1С (8.3.24.1000): >0, если a новее b.</summary>
    internal static int Compare(string a, string b)
    {
        static int[] Parts(string v)
        {
            var list = new List<int>();
            foreach (var p in v.Split(new[] { '.', ' ', '(' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!int.TryParse(p, out var n))
                    break;
                list.Add(n);
            }
            return list.ToArray();
        }

        var pa = Parts(a);
        var pb = Parts(b);
        var len = Math.Max(pa.Length, pb.Length);
        for (var i = 0; i < len; i++)
        {
            var va = i < pa.Length ? pa[i] : 0;
            var vb = i < pb.Length ? pb[i] : 0;
            if (va != vb)
                return va.CompareTo(vb);
        }
        return 0;
    }

    private static List<string> Normalize(IEnumerable<string>? versions)
        => (versions ?? Enumerable.Empty<string>())
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static string? Newest(List<string> versions)
    {
        string? best = null;
        foreach (var v in versions)
        {
            if (best is null || Compare(v, best) > 0)
                best = v;
        }
        return best;
    }
}

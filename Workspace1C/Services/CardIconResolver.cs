using System;
using System.Collections.Generic;
using System.Globalization;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Канонические значения режима отображения списка информационных баз:
/// таблица/дерево («table») или сетка карточек («cards»).
/// </summary>
public static class BaseListViewModes
{
    public const string Table = "table";
    public const string Cards = "cards";
    public const string Default = Table;

    public static string Normalize(string? value)
    {
        if (string.Equals(value?.Trim(), Cards, StringComparison.OrdinalIgnoreCase))
            return Cards;
        return Table;
    }

    public static bool IsCards(string? value)
        => string.Equals(Normalize(value), Cards, StringComparison.Ordinal);
}

/// <summary>
/// Визуальная категория значка карточки информационной базы.
/// </summary>
public enum CardIconKind
{
    Accounting,
    Payroll,
    Trade,
    Erp,
    Retail,
    SmallBusiness,
    Documents,
    Holding,
    PublicSector,
    Medicine,
    Database,
    Server,
    File,
    Cloud,
    Code,
    Shield,
    Star,
    Rocket
}

/// <summary>
/// Описание значка карточки: вид, палитра подложки и глифа для светлой и тёмной темы,
/// а также геометрия векторного пути (24×24 viewBox) для кроссплатформенной отрисовки.
/// </summary>
public sealed record CardIconDescriptor(
    CardIconKind Kind,
    string LightBackgroundHex,
    string LightForegroundHex,
    string DarkBackgroundHex,
    string DarkForegroundHex,
    string SvgPathData);

/// <summary>
/// Пункт каталога выбора иконки для конкретной информационной базы.
/// </summary>
public sealed record CardIconOption(
    string Key,
    string LabelKey,
    CardIconDescriptor Descriptor);

/// <summary>
/// Пункт палитры акцентных цветов иконки информационной базы.
/// </summary>
public sealed record CardIconColorOption(
    string Hex,
    string LabelKey);

/// <summary>
/// Пользовательское правило сопоставления конфигурации со значком и цветом базы (issue #231).
/// </summary>
public sealed class ConfigurationIconRule
{
    /// <summary>Подстрока названия конфигурации или имени базы (без учёта регистра).</summary>
    public string Pattern { get; set; } = string.Empty;

    /// <summary>Ключ иконки из <see cref="CardIconResolver.Catalog"/> (например "accounting", "trade").</summary>
    public string Icon { get; set; } = string.Empty;

    /// <summary>Необязательный hex-цвет (#RRGGBB) или пустая строка для цвета иконки по умолчанию.</summary>
    public string Color { get; set; } = string.Empty;
}

/// <summary>
/// Подбирает значок и палитру для информационной базы: сначала учитывает
/// пользовательские <see cref="Infobase.Icon"/> и <see cref="Infobase.IconColor"/>,
/// затем пользовательские правила соответствия конфигураций (<see cref="ConfigurationIconRule"/>),
/// а при их отсутствии — автоматически определяет категорию по конфигурации,
/// названию и типу подключения. Используется в WPF и Avalonia.
/// </summary>
public static class CardIconResolver
{
    // Векторные пути в системе координат Material Design Icons 24×24.
    private const string PathCalculator = "M7,2H17A2,2 0 0,1 19,4V20A2,2 0 0,1 17,22H7A2,2 0 0,1 5,20V4A2,2 0 0,1 7,2M7,4V8H17V4H7M7,10V12H9V10H7M11,10V12H13V10H11M15,10V12H17V10H15M7,14V16H9V14H7M11,14V16H13V14H11M15,14V16H17V14H15M7,18V20H9V18H7M11,18V20H13V18H11M15,18V20H17V18H15Z";
    private const string PathPeople = "M16,13C15.71,13 15.38,13 15.03,13.05C16.19,13.89 17,15 17,16.5V19H23V16.5C23,14.17 18.33,13 16,13M8,13C5.67,13 1,14.17 1,16.5V19H15V16.5C15,14.17 10.33,13 8,13M8,11A3,3 0 0,0 11,8A3,3 0 0,0 8,5A3,3 0 0,0 5,8A3,3 0 0,0 8,11M16,11A3,3 0 0,0 19,8A3,3 0 0,0 16,5A3,3 0 0,0 13,8A3,3 0 0,0 16,11Z";
    private const string PathCart = "M17,18A2,2 0 0,1 19,20A2,2 0 0,1 17,22C15.89,22 15,21.1 15,20C15,18.89 15.89,18 17,18M1,2H4.27L5.21,4H20A1,1 0 0,1 21,5C21,5.17 20.95,5.34 20.88,5.5L17.3,11.97C16.96,12.58 16.3,13 15.55,13H8.1L7.2,14.63L7.17,14.75A0.25,0.25 0 0,0 7.42,15H19V17H7C5.89,17 5,16.1 5,15C5,14.65 5.09,14.32 5.24,14.04L6.6,11.59L3,4H1V2M7,18A2,2 0 0,1 9,20A2,2 0 0,1 7,22C5.89,22 5,21.1 5,20C5,18.89 5.89,18 7,18Z";
    private const string PathCube = "M21,16.5C21,16.88 20.79,17.21 20.47,17.38L12.57,21.82C12.41,21.94 12.21,22 12,22C11.79,22 11.59,21.94 11.43,21.82L3.53,17.38C3.21,17.21 3,16.88 3,16.5V7.5C3,7.12 3.21,6.79 3.53,6.62L11.43,2.18C11.59,2.06 11.79,2 12,2C12.21,2 12.41,2.06 12.57,2.18L20.47,6.62C20.79,6.79 21,7.12 21,7.5V16.5M12,4.15L6.04,7.5L12,10.85L17.96,7.5L12,4.15M5,15.91L11,19.29V12.58L5,9.21V15.91M19,15.91V9.21L13,12.58V19.29L19,15.91Z";
    private const string PathStore = "M12,18H6V14H12M21,14V12L20,7H4L3,12V14H4V20H14V14H18V20H20V14M20,4H4V6H20V4Z";
    private const string PathChart = "M19,3H5C3.89,3 3,3.89 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5C21,3.89 20.1,3 19,3M9,17H7V10H9V17M13,17H11V7H13V17M17,17H15V13H17V17Z";
    private const string PathDocument = "M14,2H6A2,2 0 0,0 4,4V20A2,2 0 0,0 6,22H18A2,2 0 0,0 20,20V8L14,2M18,20H6V4H13V9H18V20M8,12H16V14H8V12M8,16H13V18H8V16Z";
    private const string PathBuilding = "M15,11V5L12,2L9,5V7H3V21H21V11H15M7,19H5V17H7V19M7,15H5V13H7V15M7,11H5V9H7V11M13,19H11V17H13V19M13,15H11V13H13V15M13,11H11V9H13V11M13,7H11V5H13V7M19,19H17V17H19V19M19,15H17V13H19V15Z";
    private const string PathBank = "M11.5,1L2,6V8H21V6M16,10V17H19V10M2,22H21V19H2M10,10V17H13V10M4,10V17H7V10H4Z";
    private const string PathMedicine = "M19,3H5A2,2 0 0,0 3,5V19A2,2 0 0,0 5,21H19A2,2 0 0,0 21,19V5A2,2 0 0,0 19,3M18,14H14V18H10V14H6V10H10V6H14V10H18V14Z";
    private const string PathDatabase = "M12,3C7.58,3 4,4.79 4,7C4,9.21 7.58,11 12,11C16.42,11 20,9.21 20,7C20,4.79 16.42,3 12,3M4,9V12C4,14.21 7.58,16 12,16C16.42,16 20,14.21 20,12V9C20,11.21 16.42,13 12,13C7.58,13 4,11.21 4,9M4,14V17C4,19.21 7.58,21 12,21C16.42,21 20,19.21 20,17V14C20,16.21 16.42,18 12,18C7.58,18 4,16.21 4,14Z";
    private const string PathServer = "M4,1H20A1,1 0 0,1 21,2V6A1,1 0 0,1 20,7H4A1,1 0 0,1 3,6V2A1,1 0 0,1 4,1M4,9H20A1,1 0 0,1 21,10V14A1,1 0 0,1 20,15H4A1,1 0 0,1 3,14V10A1,1 0 0,1 4,9M4,17H20A1,1 0 0,1 21,18V22A1,1 0 0,1 20,23H4A1,1 0 0,1 3,22V18A1,1 0 0,1 4,17M9,5H10V3H9V5M9,13H10V11H9V13M9,21H10V19H9V21M5,3V5H7V3H5M5,11V13H7V11H5M5,19V21H7V19H5Z";
    private const string PathFolder = "M10,4H4C2.89,4 2,4.89 2,6V18A2,2 0 0,0 4,20H20A2,2 0 0,0 22,18V8C22,6.89 21.1,6 20,6H12L10,4Z";
    private const string PathCloud = "M19.35,10.04C18.67,6.59 15.64,4 12,4C9.11,4 6.6,5.64 5.35,8.04C2.34,8.36 0,10.91 0,14A6,6 0 0,0 6,20H19A5,5 0 0,0 24,15C24,12.36 21.95,10.22 19.35,10.04Z";
    private const string PathCode = "M14.6,16.6L19.2,12L14.6,7.4L16,6L22,12L16,18L14.6,16.6M9.4,16.6L4.8,12L9.4,7.4L8,6L2,12L8,18L9.4,16.6Z";
    private const string PathShield = "M12,1L3,5V11C3,16.55 6.84,21.74 12,23C17.16,21.74 21,16.55 21,11V5L12,1M12,5A3,3 0 0,1 15,8A3,3 0 0,1 12,11A3,3 0 0,1 9,8A3,3 0 0,1 12,5M17.13,17C15.92,18.85 14.11,20.24 12,20.92C9.89,20.24 8.08,18.85 6.87,17C6.53,16.5 6.24,16 6,15.47C6,13.82 8.71,12.47 12,12.47C15.29,12.47 18,13.79 18,15.47C17.76,16 17.47,16.5 17.13,17Z";
    private const string PathStar = "M12,17.27L18.18,21L16.54,13.97L22,9.24L14.81,8.62L12,2L9.19,8.62L2,9.24L7.45,13.97L5.82,21L12,17.27Z";
    private const string PathRocket = "M13.13,22.19L11.5,18.36C13.07,17.78 14.54,17 15.9,16.09L13.13,22.19M5.64,12.5L1.81,10.87L7.91,8.1C7,9.46 6.22,10.93 5.64,12.5M21.61,2.39C21.61,2.39 16.66,0.269 11,5.93C8.81,8.12 7.5,10.53 6.65,12.64C6.37,13.39 6.56,14.21 7.11,14.77L9.24,16.89C9.79,17.45 10.61,17.63 11.36,17.35C13.5,16.53 15.88,15.19 18.07,13C23.73,7.34 21.61,2.39 21.61,2.39M14.54,9.46C13.76,8.68 13.76,7.41 14.54,6.63C15.32,5.85 16.59,5.85 17.37,6.63C18.14,7.41 18.15,8.68 17.37,9.46C16.59,10.24 15.32,10.24 14.54,9.46M8.88,16.53L7.47,15.12L8.88,16.53M6.24,22L9.88,18.36C9.54,18.27 9.21,18.12 8.91,17.91L4.83,22H6.24M2,22H3.41L8.18,17.24L6.76,15.83L2,20.59V22M2,19.17L6.09,15.09C5.88,14.79 5.73,14.47 5.64,14.12L2,17.76V19.17Z";

    private static readonly CardIconDescriptor AccountingDesc = new(
        CardIconKind.Accounting, "#E8F1FD", "#2563EB", "#1E3A5F", "#60A5FA", PathCalculator);

    private static readonly CardIconDescriptor PayrollDesc = new(
        CardIconKind.Payroll, "#F3E8FF", "#7C3AED", "#3B1F5E", "#C084FC", PathPeople);

    private static readonly CardIconDescriptor TradeDesc = new(
        CardIconKind.Trade, "#E6F7EE", "#059669", "#134232", "#34D399", PathCart);

    private static readonly CardIconDescriptor ErpDesc = new(
        CardIconKind.Erp, "#FFF1E6", "#EA580C", "#4C2512", "#FB923C", PathCube);

    private static readonly CardIconDescriptor RetailDesc = new(
        CardIconKind.Retail, "#FCE7F3", "#DB2777", "#4E1B37", "#F472B6", PathStore);

    private static readonly CardIconDescriptor SmallBusinessDesc = new(
        CardIconKind.SmallBusiness, "#E6F4F6", "#0891B2", "#143B44", "#22D3EE", PathChart);

    private static readonly CardIconDescriptor DocumentsDesc = new(
        CardIconKind.Documents, "#EEF2FF", "#4F46E5", "#242759", "#818CF8", PathDocument);

    private static readonly CardIconDescriptor HoldingDesc = new(
        CardIconKind.Holding, "#FEF3C7", "#D97706", "#4B3611", "#FBBF24", PathBuilding);

    private static readonly CardIconDescriptor PublicSectorDesc = new(
        CardIconKind.PublicSector, "#E0F2FE", "#0284C7", "#143752", "#38BDF8", PathBank);

    private static readonly CardIconDescriptor MedicineDesc = new(
        CardIconKind.Medicine, "#FEE2E2", "#DC2626", "#4F1B1D", "#F87171", PathMedicine);

    private static readonly CardIconDescriptor DatabaseDesc = new(
        CardIconKind.Database, "#EFF6FF", "#1D4ED8", "#1E325C", "#93C5FD", PathDatabase);

    private static readonly CardIconDescriptor ServerDesc = new(
        CardIconKind.Server, "#EDF2F7", "#475569", "#283344", "#94A3B8", PathServer);

    private static readonly CardIconDescriptor FileDesc = new(
        CardIconKind.File, "#F1F5F9", "#64748B", "#2B323D", "#94A3B8", PathFolder);

    private static readonly CardIconDescriptor CloudDesc = new(
        CardIconKind.Cloud, "#E0F2FE", "#0284C7", "#123A52", "#38BDF8", PathCloud);

    private static readonly CardIconDescriptor CodeDesc = new(
        CardIconKind.Code, "#F5F3FF", "#6D28D9", "#2E1D59", "#A78BFA", PathCode);

    private static readonly CardIconDescriptor ShieldDesc = new(
        CardIconKind.Shield, "#ECFDF5", "#047857", "#113A2E", "#34D399", PathShield);

    private static readonly CardIconDescriptor StarDesc = new(
        CardIconKind.Star, "#FEF3C7", "#D97706", "#4A3410", "#FBBF24", PathStar);

    private static readonly CardIconDescriptor RocketDesc = new(
        CardIconKind.Rocket, "#FFF1F2", "#E11D48", "#4D1625", "#FB7185", PathRocket);

    /// <summary>
    /// Каталог всех иконок, доступных для назначения отдельной информационной базе.
    /// Первый элемент (пустой ключ) означает автоподбор по конфигурации и названию.
    /// </summary>
    public static IReadOnlyList<CardIconOption> Catalog { get; } = new[]
    {
        new CardIconOption("accounting", "BaseIcon.Accounting", AccountingDesc),
        new CardIconOption("payroll", "BaseIcon.Payroll", PayrollDesc),
        new CardIconOption("trade", "BaseIcon.Trade", TradeDesc),
        new CardIconOption("erp", "BaseIcon.Erp", ErpDesc),
        new CardIconOption("retail", "BaseIcon.Retail", RetailDesc),
        new CardIconOption("smallbusiness", "BaseIcon.SmallBusiness", SmallBusinessDesc),
        new CardIconOption("documents", "BaseIcon.Documents", DocumentsDesc),
        new CardIconOption("holding", "BaseIcon.Holding", HoldingDesc),
        new CardIconOption("publicsector", "BaseIcon.PublicSector", PublicSectorDesc),
        new CardIconOption("medicine", "BaseIcon.Medicine", MedicineDesc),
        new CardIconOption("database", "BaseIcon.Database", DatabaseDesc),
        new CardIconOption("server", "BaseIcon.Server", ServerDesc),
        new CardIconOption("file", "BaseIcon.File", FileDesc),
        new CardIconOption("cloud", "BaseIcon.Cloud", CloudDesc),
        new CardIconOption("code", "BaseIcon.Code", CodeDesc),
        new CardIconOption("shield", "BaseIcon.Shield", ShieldDesc),
        new CardIconOption("star", "BaseIcon.Star", StarDesc),
        new CardIconOption("rocket", "BaseIcon.Rocket", RocketDesc)
    };

    /// <summary>
    /// Предустановленные акцентные цвета для иконки информационной базы.
    /// </summary>
    public static IReadOnlyList<CardIconColorOption> ColorPresets { get; } = new[]
    {
        new CardIconColorOption("", "BaseIcon.ColorAuto"),
        new CardIconColorOption("#2563EB", "BaseIcon.ColorBlue"),
        new CardIconColorOption("#7C3AED", "BaseIcon.ColorPurple"),
        new CardIconColorOption("#059669", "BaseIcon.ColorGreen"),
        new CardIconColorOption("#EA580C", "BaseIcon.ColorOrange"),
        new CardIconColorOption("#DB2777", "BaseIcon.ColorPink"),
        new CardIconColorOption("#0891B2", "BaseIcon.ColorCyan"),
        new CardIconColorOption("#4F46E5", "BaseIcon.ColorIndigo"),
        new CardIconColorOption("#D97706", "BaseIcon.ColorAmber"),
        new CardIconColorOption("#DC2626", "BaseIcon.ColorRed"),
        new CardIconColorOption("#475569", "BaseIcon.ColorSlate")
    };

    private static readonly Dictionary<string, CardIconDescriptor> ByKey = BuildByKey();
    private static volatile IReadOnlyList<ConfigurationIconRule> _customRules = Array.Empty<ConfigurationIconRule>();

    public static IReadOnlyList<ConfigurationIconRule> GetCustomRules() => _customRules;

    public static void SetCustomRules(IEnumerable<ConfigurationIconRule>? rules)
    {
        if (rules is null)
        {
            _customRules = Array.Empty<ConfigurationIconRule>();
            return;
        }

        var list = new List<ConfigurationIconRule>();
        foreach (var r in rules)
        {
            if (r is null || string.IsNullOrWhiteSpace(r.Pattern))
                continue;
            list.Add(new ConfigurationIconRule
            {
                Pattern = r.Pattern.Trim(),
                Icon = r.Icon?.Trim() ?? string.Empty,
                Color = r.Color?.Trim() ?? string.Empty
            });
        }
        _customRules = list;
    }

    public static ConfigurationIconRule? MatchCustomRule(string? name, string? configName)
    {
        var rules = _customRules;
        if (rules.Count == 0)
            return null;

        var cfg = configName ?? string.Empty;
        var baseName = name ?? string.Empty;

        // Сначала ищем совпадение в названии конфигурации (точнее), затем в общем тексте.
        if (!string.IsNullOrWhiteSpace(cfg))
        {
            foreach (var r in rules)
            {
                if (cfg.Contains(r.Pattern, StringComparison.OrdinalIgnoreCase))
                    return r;
            }
        }

        if (!string.IsNullOrWhiteSpace(baseName))
        {
            foreach (var r in rules)
            {
                if (baseName.Contains(r.Pattern, StringComparison.OrdinalIgnoreCase))
                    return r;
            }
        }

        return null;
    }

    private static Dictionary<string, CardIconDescriptor> BuildByKey()
    {
        var map = new Dictionary<string, CardIconDescriptor>(StringComparer.OrdinalIgnoreCase);
        foreach (var opt in Catalog)
            map[opt.Key] = opt.Descriptor;
        return map;
    }

    public static CardIconDescriptor? FindByKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;
        return ByKey.TryGetValue(key.Trim(), out var desc) ? desc : null;
    }

    public static CardIconDescriptor Resolve(Infobase? ib)
    {
        if (ib is null)
            return FileDesc;

        var explicitIcon = FindByKey(ib.Icon);
        if (explicitIcon is not null)
        {
            return !string.IsNullOrWhiteSpace(ib.IconColor)
                ? ApplyCustomColor(explicitIcon, ib.IconColor)
                : explicitIcon;
        }

        var rule = MatchCustomRule(ib.Name, ib.ConfigurationName);
        var baseDesc = (rule is not null ? FindByKey(rule.Icon) : null)
            ?? ResolveAuto(ib.Name, ib.ConfigurationName, ib.Connection.Type);

        var effectiveColor = !string.IsNullOrWhiteSpace(ib.IconColor)
            ? ib.IconColor
            : rule?.Color;

        if (!string.IsNullOrWhiteSpace(effectiveColor))
            return ApplyCustomColor(baseDesc, effectiveColor);

        return baseDesc;
    }

    public static CardIconDescriptor Resolve(string? name, string? configName, bool isServer)
    {
        var rule = MatchCustomRule(name, configName);
        var baseDesc = (rule is not null ? FindByKey(rule.Icon) : null)
            ?? ResolveAuto(name, configName, isServer ? ConnectionType.ClientServer : ConnectionType.File);

        if (rule is not null && !string.IsNullOrWhiteSpace(rule.Color))
            return ApplyCustomColor(baseDesc, rule.Color);

        return baseDesc;
    }

    public static CardIconDescriptor ResolveAuto(string? name, string? configName, ConnectionType connectionType)
    {
        var haystack = $"{configName} {name}".ToLowerInvariant();

        if (ContainsAny(haystack, "erp", "ерп", "управление предприятием"))
            return ErpDesc;

        if (ContainsAny(haystack, "бгу", "государственн", "бюджет"))
            return PublicSectorDesc;

        if (ContainsAny(haystack, "бухгалтер", "бп", "accounting", "финанс", "учет"))
            return AccountingDesc;

        if (ContainsAny(haystack, "зуп", "зарплат", "кадр", "payroll", "hrm"))
            return PayrollDesc;

        if (ContainsAny(haystack, "розниц", "retail", "касса", "магазин"))
            return RetailDesc;

        if (ContainsAny(haystack, "ут", "торговл", "склад", "trade", "stock", "продаж", "комплексн", "ка 2", "ка2"))
            return TradeDesc;

        if (ContainsAny(haystack, "документооборот", "до ", " до", "сэд", "docflow"))
            return DocumentsDesc;

        if (ContainsAny(haystack, "унф", "небольшой фирм", "нашей фирм", "управление фирмой", "демо", "demo", "аналит"))
            return SmallBusinessDesc;

        if (ContainsAny(haystack, "холдинг", "ух", "корп"))
            return HoldingDesc;

        if (ContainsAny(haystack, "медицин", "больниц", "аптек", "клиник"))
            return MedicineDesc;

        return connectionType switch
        {
            ConnectionType.ClientServer => ServerDesc,
            ConnectionType.WebServer => CloudDesc,
            _ => FileDesc
        };
    }

    /// <summary>
    /// Строит светлую и тёмную палитру значка из произвольного hex-цвета (#RRGGBB).
    /// При некорректном hex возвращает исходный дескриптор без изменений.
    /// </summary>
    public static CardIconDescriptor ApplyCustomColor(CardIconDescriptor source, string? hex)
    {
        if (!TryParseRgb(hex, out var r, out var g, out var b))
            return source;

        var lightBg = MixHex(r, g, b, 255, 255, 255, 0.86);
        var lightFg = $"#{r:X2}{g:X2}{b:X2}";
        var darkBg = MixHex(r, g, b, 15, 23, 42, 0.72);
        var darkFg = MixHex(r, g, b, 255, 255, 255, 0.38);

        return source with
        {
            LightBackgroundHex = lightBg,
            LightForegroundHex = lightFg,
            DarkBackgroundHex = darkBg,
            DarkForegroundHex = darkFg
        };
    }

    /// <summary>
    /// Короткая подпись активного сеанса на карточке: «1С + К», «1С», «К» или пустая строка.
    /// </summary>
    public static string FormatRunningBadge(Infobase? ib)
    {
        if (ib is null || !ib.IsRunning)
            return string.Empty;

        if (ib.IsEnterpriseRunning && ib.IsConfiguratorRunning)
            return "1С + К";
        if (ib.IsEnterpriseRunning)
            return "1С";
        if (ib.IsConfiguratorRunning)
            return "К";
        return string.Empty;
    }

    /// <summary>
    /// Строка кратких сведений карточки: версия платформы и дата последнего запуска через «·».
    /// </summary>
    public static string FormatMetaLine(Infobase? ib)
    {
        if (ib is null)
            return string.Empty;

        var platform = ib.PlatformVersionDisplay?.Trim();
        var lastLaunch = ib.LastLaunchDisplay?.Trim();

        if (!string.IsNullOrEmpty(platform) && !string.IsNullOrEmpty(lastLaunch))
            return $"{platform} · {lastLaunch}";
        if (!string.IsNullOrEmpty(platform))
            return platform;
        return lastLaunch ?? string.Empty;
    }

    private static bool ContainsAny(string text, params string[] needles)
    {
        foreach (var n in needles)
        {
            if (text.Contains(n, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool TryParseRgb(string? hex, out byte r, out byte g, out byte b)
    {
        r = g = b = 0;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        var s = hex.Trim();
        if (s.StartsWith('#'))
            s = s[1..];
        if (s.Length == 8)
            s = s[2..];
        if (s.Length != 6)
            return false;

        return byte.TryParse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
            && byte.TryParse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
            && byte.TryParse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
    }

    private static string MixHex(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2, double weight2)
    {
        var w1 = 1.0 - weight2;
        var r = (byte)Math.Clamp(Math.Round(r1 * w1 + r2 * weight2), 0, 255);
        var g = (byte)Math.Clamp(Math.Round(g1 * w1 + g2 * weight2), 0, 255);
        var b = (byte)Math.Clamp(Math.Round(b1 * w1 + b2 * weight2), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }
}

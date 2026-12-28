using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Workspace1C.Models;

namespace Workspace1C.Services;

/// <summary>
/// Проверка наличия новых версий приложения через GitHub Releases API.
/// Кроссплатформенный: имя искомого asset выбирается по текущей ОС и режиму
/// развёртывания (полная self-contained сборка или облегчённая framework-dependent
/// «-lite», см. AssemblyMetadata "DeploymentMode" в Workspace1C.csproj и release.yml).
/// </summary>
public class GitHubReleaseService
{
    /// <summary>Базовый URL приёмника GitHub Releases (latest release).</summary>
    private const string ApiUrl = "https://api.github.com/repos/sivatorov/Workspace1C/releases/latest";

    /// <summary>Резервный источник — Atom-лента релизов (доступна через обычный github.com).</summary>
    private const string AtomUrl = "https://github.com/sivatorov/Workspace1C/releases.atom";

#if WINDOWS
    internal const string FullAssetName = "Workspace1C.exe";
    internal const string LiteAssetName = "Workspace1C-lite.exe";
#else
    internal const string FullAssetName = "Workspace1C-linux-x64";
    internal const string LiteAssetName = "Workspace1C-linux-x64-lite";
#endif

    /// <summary>
    /// true, если текущий экземпляр приложения собран как облегчённый
    /// framework-dependent (без встроенного .NET Runtime). Определяется по
    /// метаданным сборки (<c>DeploymentMode=framework-dependent</c>), а при их
    /// отсутствии — по суффиксу «-lite» в имени запущенного файла.
    /// </summary>
    internal static bool IsFrameworkDependentBuild { get; } = DetectFrameworkDependentBuild();

    private static bool DetectFrameworkDependentBuild()
    {
        var meta = typeof(GitHubReleaseService).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => string.Equals(a.Key, "DeploymentMode", StringComparison.OrdinalIgnoreCase))
            ?.Value;
        if (string.Equals(meta, "framework-dependent", StringComparison.OrdinalIgnoreCase))
            return true;
        if (string.Equals(meta, "self-contained", StringComparison.OrdinalIgnoreCase))
            return false;

        var procPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(procPath))
        {
            var fileName = System.IO.Path.GetFileName(procPath);
            if (fileName.Contains("-lite", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    internal static string GetExpectedAssetName(bool isLite) => isLite ? LiteAssetName : FullAssetName;

    /// <summary>
    /// Определяет целевой режим сборки (Full vs Lite) с учётом пользовательской настройки
    /// <see cref="Models.AppSettings.PreferredUpdateVariant"/> (<c>Auto</c>/<c>Full</c>/<c>Lite</c>).
    /// </summary>
    public static bool ResolveTargetLiteMode(string? preferredVariant, bool currentIsLite)
    {
        if (string.IsNullOrWhiteSpace(preferredVariant))
            return currentIsLite;
        return preferredVariant.Trim().ToLowerInvariant() switch
        {
            "lite" => true,
            "full" => false,
            _ => currentIsLite
        };
    }

    /// <summary>
    /// Возвращает актуальный целевой режим (Lite/Full) на основе настроек пользователя
    /// и текущей запущенной сборки.
    /// </summary>
    public static bool GetEffectiveTargetLiteMode()
    {
        try
        {
            var variant = AppServices.TryGetService<IInfobaseRepository>()?.LoadSettings()?.PreferredUpdateVariant;
            return ResolveTargetLiteMode(variant, IsFrameworkDependentBuild);
        }
        catch
        {
            return IsFrameworkDependentBuild;
        }
    }

    /// <summary>
    /// Отображаемое имя скачиваемого ассета текущей платформы и выбранного варианта сборки
    /// («Workspace1C.exe» / «Workspace1C-lite.exe» на Windows,
    /// «Workspace1C-linux-x64» / «Workspace1C-linux-x64-lite» на Linux).
    /// </summary>
    internal static string AssetDisplayName => GetExpectedAssetName(GetEffectiveTargetLiteMode());

    /// <summary>Шаблон прямой ссылки на asset release в GitHub Releases (без нормализации тега).</summary>
    private const string DownloadUrlBaseTemplate =
        "https://github.com/sivatorov/Workspace1C/releases/download/{0}/{1}";

    /// <summary>Namespace Atom-ленты GitHub.</summary>
    private static readonly XNamespace AtomNs = XNamespace.Get("http://www.w3.org/2005/Atom");

    private static readonly HttpClient HttpClient = CreateHttpClient();

    /// <summary>
    /// Возвращает информацию о последнем выпуске из GitHub Releases.
    /// Сначала пробуется GitHub Releases API; если он недоступен/не распознан
    /// (api.github.com может не отвечать, хотя github.com работает), используется
    /// резервный источник — Atom-лента релизов. При сбое всех источников возвращает
    /// null и не бросает исключения наружу.
    /// </summary>
    public virtual async Task<ReleaseInfo?> GetLatestReleaseAsync(CancellationToken ct = default)
    {
        // Основной источник — GitHub Releases API.
        var apiRelease = await GetLatestFromApiAsync(ct).ConfigureAwait(false);
        if (apiRelease is not null)
            return apiRelease;

        // Резервный источник — Atom-лента релизов через обычный github.com.
        return await GetLatestFromAtomAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Шаблон URL выпуска по тегу в GitHub Releases API.</summary>
    private const string ApiTagUrlTemplate = "https://api.github.com/repos/sivatorov/Workspace1C/releases/tags/{0}";

    /// <summary>
    /// Описание изменений выпуска по тегу (issue #44): для уведомления «Приложение
    /// обновлено до версии X», когда маркер обновления описания не содержит (маркер
    /// записан прежней версией приложения). Возвращает (описание, ссылка) или null
    /// при любой ошибке; исключения наружу не бросает.
    /// </summary>
    public virtual async Task<(string Body, string HtmlUrl)?> GetReleaseNotesByTagAsync(string tag, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;
        try
        {
            var url = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                ApiTagUrlTemplate, Uri.EscapeDataString(tag.Trim()));
            using var response = await HttpClient.GetAsync(url, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            return (GetString(root, "body"), GetString(root, "html_url"));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Получает последний выпуск через GitHub Releases API.</summary>
    private static async Task<ReleaseInfo?> GetLatestFromApiAsync(CancellationToken ct)
    {
        try
        {
            using var response = await HttpClient.GetAsync(ApiUrl, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);

            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            var release = new ReleaseInfo
            {
                TagName = GetString(root, "tag_name"),
                Name = GetString(root, "name"),
                Body = GetString(root, "body"),
                Prerelease = root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True,
                PublishedAt = TryGetDateTimeOffset(root, "published_at"),
                HtmlUrl = GetString(root, "html_url"),
            };

            var fullAsset = FindAsset(root, isLite: false);
            var liteAsset = FindAsset(root, isLite: true);
            release.FullDownloadUrl = fullAsset.Url;
            release.FullAssetSize = fullAsset.Size;
            release.LiteDownloadUrl = liteAsset.Url;
            release.LiteAssetSize = liteAsset.Size;

            var wantLite = GetEffectiveTargetLiteMode();
            if (!release.SelectVariant(wantLite))
                (release.DownloadUrl, release.AssetSize) = FindAsset(root, wantLite);
            return release;
        }
        catch
        {
            // Сбой сети, HTTP или JSON — переходим к резервному источнику.
            return null;
        }
    }

    /// <summary>
    /// Получает последний выпуск через Atom-ленту релизов (резервный источник).
    /// Из первого <c><entry></c> ленты извлекаются тег, дата и ссылка на страницу
    /// релиза. Прямой ссылки на asset в ленте нет, поэтому она собирается по шаблону
    /// GitHub Releases из полного тега (см. <see cref="BuildWindowsDownloadUrl"/>).
    /// DownloadUrl заполняется, когда тег позволяет собрать валидный URL; HtmlUrl
    /// (страница релиза) заполняется всегда, как запасной путь для ручной загрузки.
    /// </summary>
    private static async Task<ReleaseInfo?> GetLatestFromAtomAsync(CancellationToken ct)
    {
        try
        {
            using var response = await HttpClient.GetAsync(AtomUrl, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            var xml = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var doc = XDocument.Parse(xml);

            var entry = doc.Root?.Element(AtomNs + "entry");
            if (entry is null)
                return null;

            var tag = entry.Element(AtomNs + "title")?.Value ?? string.Empty;
            if (string.IsNullOrWhiteSpace(tag))
                return null;

            var htmlUrl = entry.Elements(AtomNs + "link")
                .Where(l => (string?)l.Attribute("rel") == "alternate")
                .Select(l => (string?)l.Attribute("href"))
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

            var publishedAt = DateTimeOffset.TryParse(entry.Element(AtomNs + "updated")?.Value, out var parsed)
                ? parsed
                : (DateTimeOffset?)null;

            return new ReleaseInfo
            {
                TagName = tag,
                Name = tag,
                Body = CleanText(entry.Element(AtomNs + "content")?.Value ?? string.Empty),
                Prerelease = false,
                PublishedAt = publishedAt,
                DownloadUrl = BuildDownloadUrl(tag),
                HtmlUrl = htmlUrl,
            };
        }
        catch
        {
            // Лента недоступна или не распознана — обновление недоступно.
            return null;
        }
    }

    /// <summary>
    /// Строит прямую ссылку на сборку текущей платформы (<see cref="AssetName"/>) для тега
    /// релиза из Atom-ленты. Тег подставляется в путь загрузки БЕЗ нормализации — таким,
    /// каким он указан в <c><title></c> ленты, чтобы ссылка точно совпадала с
    /// фактическим именем release на GitHub. Небезопасные символы пути экранируются,
    /// итоговый URL проверяется через <see cref="Uri.TryCreate(string, UriKind, out Uri)"/>.
    /// Возвращает null, если тег пуст или из него не удалось собрать валидную ссылку.
    /// </summary>
    internal static string? BuildDownloadUrl(string tag, bool isLite)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        var url = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            DownloadUrlBaseTemplate,
            Uri.EscapeDataString(tag),
            GetExpectedAssetName(isLite));

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? url
            : null;
    }

    private static string? BuildDownloadUrl(string tag) => BuildDownloadUrl(tag, IsFrameworkDependentBuild);

    /// <summary>
    /// Приводит текстовое содержимое <c><content></c> ленты к читаемому виду:
    /// убирает пустые строки, обрезает краевые пробелы и сворачивает переносы.
    /// HTML-теги отсутствуют, т.к. берётся текстовое значение элемента (XElement.Value).
    /// </summary>
    private static string CleanText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        return string.Join(
            "\n",
            text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0));
    }

    /// <summary>
    /// Сравнивает версию выпуска с текущей версией приложения.
    /// Тег нормализуется (обрезается ведущий «v») и сравнивается как 4-частная версия.
    /// Возвращает true, если выпуск новее текущей версии.
    /// При невозможности распарсить одну из версий возвращает false.
    /// </summary>
    public static bool IsNewerThan(ReleaseInfo release, string currentVersion)
        => TryCompareVersions(release, currentVersion, out var comparison) && comparison > 0;

    /// <summary>
    /// Совпадает ли версия выпуска с указанной версией (issue #129). Тег нормализуется
    /// так же, как в <see cref="IsNewerThan"/>. Нужно, чтобы отличить «тот же релиз»
    /// (например, реальную сборку при включённом «Считать версию прошлой») от
    /// действительно более новой версии. При невозможности распарсить — false.
    /// </summary>
    public static bool IsSameVersion(ReleaseInfo release, string version)
        => TryCompareVersions(release, version, out var comparison) && comparison == 0;

    /// <summary>
    /// Сравнивает версию выпуска с произвольной версией по правилам
    /// <see cref="IsNewerThan"/> (issue #155): нормализация тега, разбор через
    /// <see cref="Version"/> и дополнение отсутствующих частей нулями.
    /// Возвращает false, если хотя бы одна из версий не распознана — вызывающий код
    /// сам решает, что делать с нераспознанной версией (для пропуска это «не пропущено»).
    /// </summary>
    /// <param name="release">Выпуск GitHub.</param>
    /// <param name="version">Версия для сравнения (например, пропущенная).</param>
    /// <param name="comparison">Результат сравнения: <0 — выпуск старше,
    /// 0 — равен, >0 — новее.</param>
    internal static bool TryCompareVersions(
        ReleaseInfo release, string version, out int comparison)
    {
        comparison = 0;
        if (release is null)
            return false;

        if (!TryParseVersion(NormalizeTag(release.TagName), out var releaseVer))
            return false;

        if (!TryParseVersion(NormalizeTag(version), out var versionVer))
            return false;

        comparison = releaseVer.CompareTo(versionVer);
        return true;
    }

    /// <summary>
    /// Извлекает из строки тега подстроку, начинающуюся с первой цифры, и обрезает
    /// хвост на первом пробеле, двоеточии или «+». Это устойчиво к произвольным
    /// префиксам тегов: «new-0.3.5.75» → «0.3.5.75», «v0.3.5.74» → «0.3.5.74»,
    /// «new-0.3.5.16: Merge …» → «0.3.5.16», «0.3.5.70» → «0.3.5.70».
    /// </summary>
    private static string NormalizeTag(string tag)
    {
        if (string.IsNullOrEmpty(tag))
            return tag;

        var start = -1;
        for (var i = 0; i < tag.Length; i++)
        {
            if (char.IsDigit(tag[i]))
            {
                start = i;
                break;
            }
        }

        // В теге нет цифр — парсить нечего.
        if (start < 0)
            return tag;

        var end = tag.Length;
        for (var i = start; i < tag.Length; i++)
        {
            var c = tag[i];
            if (c == ' ' || c == ':' || c == '+')
            {
                end = i;
                break;
            }
        }

        return tag.Substring(start, end - start);
    }

    private static bool TryParseVersion(string text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(text))
            return false;

        // Защита от хвостовых суффиксов вида «+sha», если они не были обрезаны ранее.
        var plus = text.IndexOf('+');
        if (plus >= 0)
            text = text.Substring(0, plus);

        // Устойчиво и к 3-частным, и к 4-частным версиям (например «0.3.5.75»).
        if (!Version.TryParse(text.Trim(), out var parsed))
            return false;

        // Issue #155: приводим к 4 частям, иначе «1.0.1» (Build = -1) сравнивался бы
        // как МЕНЬШИЙ, чем «1.0.1.0» — релиз выглядел бы «прошлым» из-за формы записи.
        version = new Version(
            parsed.Major,
            parsed.Minor,
            parsed.Build >= 0 ? parsed.Build : 0,
            parsed.Revision >= 0 ? parsed.Revision : 0);
        return true;
    }

    /// <summary>
    /// Ищет в assets выпуска asset, подходящий для текущей платформы, и возвращает
    /// пару «ссылка + точный размер файла в байтах» (поле <c>size</c> ассета из GitHub
    /// API). Размер используется загрузчиком для строгой проверки скачанного файла
    /// (issue #302).
    /// <para>
    /// Поиск двухпроходный (issue #358): сначала ищется ассет с ТОЧНЫМ именем
    /// <see cref="AssetName"/> (для Windows — «Workspace1C.exe», для Linux —
    /// «Workspace1C-linux-x64») — он имеет жёсткий приоритет; лишь если его нет,
    /// принимаются прочие ассеты по признакам <see cref="IsPlatformAsset"/> (но не
    /// ZIP-архивы: они не могут быть поданы загрузчику напрямую и разрывали бы
    /// автообновление; на Linux также отбрасываются любые «.exe», issue #89).
    /// </para>
    /// </summary>
    internal static (string Url, long Size) FindAsset(JsonElement root)
        => FindAsset(root, IsFrameworkDependentBuild);

    internal static (string Url, long Size) FindAsset(JsonElement root, bool isLite)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return (string.Empty, 0);

        var primaryName = GetExpectedAssetName(isLite);

        // Проход 1: точное совпадение имени текущей сборки (полной или -lite) — высший приоритет.
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object)
                continue;

            var name = GetString(asset, "name");
            if (string.IsNullOrEmpty(name) || !string.Equals(name.Trim(), primaryName, StringComparison.OrdinalIgnoreCase))
                continue;

            if (TryGetAssetDownload(asset, out var result))
            {
                LogSelectedAsset(asset, name, exact: true);
                return result;
            }
        }

        // Проход 2 (резервный для lite): если в старом релизе нет -lite файла,
        // откатываемся на точную полную сборку, чтобы lite-пользователь не остался без обновления.
        if (isLite)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.ValueKind != JsonValueKind.Object)
                    continue;

                var name = GetString(asset, "name");
                if (string.IsNullOrEmpty(name) || !string.Equals(name.Trim(), FullAssetName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (TryGetAssetDownload(asset, out var result))
                {
                    LogSelectedAsset(asset, name, exact: false);
                    return result;
                }
            }
        }

        // Проход 3: прочие ассеты по признакам платформы (ZIP-архивы исключены;
        // для полной сборки также исключаются ассеты с «-lite», чтобы не перевести
        // автономного пользователя на framework-dependent).
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object)
                continue;

            var name = GetString(asset, "name");
            if (string.IsNullOrEmpty(name) || !IsPlatformAsset(name))
                continue;
            if (!isLite && name.Contains("-lite", StringComparison.OrdinalIgnoreCase))
                continue;

            if (TryGetAssetDownload(asset, out var result))
            {
                LogSelectedAsset(asset, name, exact: false);
                return result;
            }
        }

        return (string.Empty, 0);
    }

    /// <summary>
    /// Диагностика выбора ассета (issue #89): пишет в журнал приложения имя выбранного
    /// ассета и его размер — чтобы по логу пользователя было видно, какой файл выбрал
    /// загрузчик и на какой платформе. Пишется только результат выбора, без спама;
    /// гейт — диагностический флаг CM_UPDATES (trace.json, как у проверки обновлений
    /// конфигураций), включается во вкладке «Логирование».
    /// </summary>
    private static void LogSelectedAsset(JsonElement asset, string name, bool exact)
    {
        var size = asset.TryGetProperty("size", out var sizeEl) && sizeEl.ValueKind == JsonValueKind.Number
            && sizeEl.TryGetInt64(out var parsed)
            ? parsed
            : 0;
        Log.Info(TraceFlags.UpdatesFlag,
            $"Выбран {(exact ? "точный" : "запасной")} ассет для обновления: {name} ({size} байт).");
    }

    /// <summary>Проверяет, совпадает ли имя ассета с точным именем сборки текущей платформы.</summary>
    private static bool IsExactAssetName(string name) =>
        string.Equals(name.Trim(), AssetDisplayName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Извлекает из ассета ссылку на скачивание и размер. Возвращает false, если ссылки нет.
    /// </summary>
    private static bool TryGetAssetDownload(JsonElement asset, out (string Url, long Size) result)
    {
        result = default;
        var url = GetString(asset, "browser_download_url");
        if (string.IsNullOrEmpty(url))
            return false;

        // Размер ассета GitHub отдаёт целым числом байт; отсутствует/не число — 0.
        var size = asset.TryGetProperty("size", out var sizeEl) && sizeEl.ValueKind == JsonValueKind.Number
            && sizeEl.TryGetInt64(out var parsed)
            ? parsed
            : 0;
        result = (url, size);
        return true;
    }

#if WINDOWS
    /// <summary>
    /// Признак Windows-ассета. ZIP-архивы (в том числе «…win-x64.zip» с exe внутри)
    /// всегда false: загрузчик автообновления устанавливает скачанный файл напрямую
    /// (см. UpdatePayload), поэтому подсовывать ему архив нельзя (issue #358).
    /// Точное имя «Workspace1C.exe» обрабатывается отдельным проходом
    /// <see cref="FindAsset"/> (высший приоритет).
    /// </summary>
    internal static bool IsPlatformAsset(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.EndsWith(".zip", StringComparison.Ordinal))
            return false;
        return lower.EndsWith(".exe", StringComparison.Ordinal)
            || lower.Contains("win-x64", StringComparison.Ordinal)
            || lower.Contains("configurationmanagement.exe", StringComparison.Ordinal);
    }
#else
    /// <summary>
    /// Признак Linux-ассета. ZIP-архивы исключены: загрузчик ставит скачанный файл
    /// напрямую (issue #358). Любые «.exe» (Windows-сборка) тоже исключены (issue #89):
    /// на Linux автообновление должно получать ELF-бинарник, а не Windows-EXE.
    /// Штатная Linux-сборка — single-file исполняемый файл «Workspace1C-linux-x64»
    /// (см. release.yml); как запасные признаки принимаются «linux-x64» в имени,
    /// старое имя «Workspace1C» без суффикса (build-linux-single-file.sh),
    /// AppImage или архив .tar.gz.
    /// </summary>
    internal static bool IsPlatformAsset(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.EndsWith(".zip", StringComparison.Ordinal))
            return false;
        if (lower.EndsWith(".exe", StringComparison.Ordinal))
            return false;
        return string.Equals(name.Trim(), "Workspace1C", StringComparison.OrdinalIgnoreCase)
            || lower.Contains("linux-x64", StringComparison.Ordinal)
            || lower.EndsWith(".appimage", StringComparison.Ordinal)
            || lower.EndsWith(".tar.gz", StringComparison.Ordinal);
    }
#endif

    private static string GetString(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }

    private static DateTimeOffset? TryGetDateTimeOffset(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String)
            return null;

        return DateTimeOffset.TryParse(value.GetString(), out var parsed) ? parsed : null;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient();
        // GitHub API требует корректный User-Agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Workspace1C/1.0");
        client.Timeout = TimeSpan.FromSeconds(15);
        return client;
    }
}
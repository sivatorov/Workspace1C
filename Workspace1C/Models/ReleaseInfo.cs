namespace Workspace1C.Models;

/// <summary>
/// Информация о выпуске (release) приложения, полученная из GitHub Releases API.
/// </summary>
public class ReleaseInfo
{
    /// <summary>Имя тега выпуска, например «v0.3.5.71».</summary>
    public string TagName { get; set; } = string.Empty;

    /// <summary>Название выпуска (может отличаться от тега или быть пустым).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Описание выпуска (Markdown-текст заметок к версии).</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Признак предварительного (pre-release) выпуска.</summary>
    public bool Prerelease { get; set; }

    /// <summary>Дата публикации выпуска, если известна.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>
    /// Прямая ссылка на Windows-инсталлятор (.exe) из assets выпуска.
    /// null — если подходящий asset не найден.
    /// </summary>
    public string? DownloadUrl { get; set; }

    /// <summary>
    /// Точный размер файла платформенного ассета в байтах (поле <c>size</c> из
    /// GitHub API). Используется для строгой проверки скачанного файла: обрезанная
    /// или склеенная из старой и новой версий загрузка не принимается (issue #302).
    /// 0 — размер неизвестен (резервный источник Atom-лента размеров не отдаёт).
    /// </summary>
    public long AssetSize { get; set; }

    /// <summary>Прямая ссылка и размер полной (self-contained) сборки в релизе (если есть).</summary>
    public string? FullDownloadUrl { get; set; }
    public long FullAssetSize { get; set; }

    /// <summary>Прямая ссылка и размер облегчённой (Lite) сборки в релизе (если есть).</summary>
    public string? LiteDownloadUrl { get; set; }
    public long LiteAssetSize { get; set; }

    /// <summary>True, если в релизе доступны оба варианта (полная и Lite) и между ними можно переключиться.</summary>
    public bool HasBothVariants =>
        !string.IsNullOrWhiteSpace(FullDownloadUrl)
        && !string.IsNullOrWhiteSpace(LiteDownloadUrl)
        && !string.Equals(FullDownloadUrl, LiteDownloadUrl, System.StringComparison.OrdinalIgnoreCase);

    /// <summary>Переключает активные <see cref="DownloadUrl"/> и <see cref="AssetSize"/> на полную или Lite-сборку.</summary>
    public bool SelectVariant(bool lite)
    {
        if (lite && !string.IsNullOrWhiteSpace(LiteDownloadUrl))
        {
            DownloadUrl = LiteDownloadUrl;
            AssetSize = LiteAssetSize;
            return true;
        }
        if (!lite && !string.IsNullOrWhiteSpace(FullDownloadUrl))
        {
            DownloadUrl = FullDownloadUrl;
            AssetSize = FullAssetSize;
            return true;
        }
        return false;
    }

    /// <summary>
    /// URL страницы релиза на GitHub (html_url из API или href из Atom-ленты).
    /// Используется как fallback, когда прямая ссылка на asset недоступна.
    /// </summary>
    public string? HtmlUrl { get; set; }
}
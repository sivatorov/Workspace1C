using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Workspace1C.Services;

/// <summary>Строка HTML-отчёта экспресс-проверки (тексты уже локализованы в ViewModel).</summary>
public sealed class ServerCheckHtmlRow
{
    public string Title { get; init; } = string.Empty;
    public string StatusText { get; init; } = string.Empty;
    public string Measured { get; init; } = string.Empty;
    public string Advice { get; init; } = string.Empty;

    /// <summary>Уровень статуса: 0 — норма, 1 — внимание, 2 — проблема (для цвета).</summary>
    public int Level { get; init; }
}

/// <summary>
/// Генератор HTML-отчёта экспресс-проверки базы и сервера. Чистый .NET без внешних
/// зависимостей: все подписи приходят готовыми (локализованы в ViewModel), генератор
/// только экранирует значения и расставляет цвета статусов. Обе платформы.
/// </summary>
public static class ServerCheckHtmlReport
{
    /// <summary>Полный HTML-документ отчёта.</summary>
    public static string Build(
        string title, string subtitle, string overallText, int overallLevel,
        string colItem, string colStatus, string colMeasured, string colAdvice,
        IReadOnlyList<ServerCheckHtmlRow>? rows)
    {
        var sb = new StringBuilder(4096);
        sb.Append("<!DOCTYPE html>\n<html lang=\"ru\">\n<head>\n<meta charset=\"utf-8\">\n");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        sb.Append("<title>").Append(Escape(title)).Append("</title>\n");
        sb.Append("<style>");
        sb.Append("body{font-family:'Segoe UI',Roboto,Arial,sans-serif;margin:0;padding:24px;background:#f5f6f8;color:#1f2430;}");
        sb.Append("h1{font-size:20px;margin:0 0 4px;} .sub{color:#5b6472;font-size:13px;margin-bottom:16px;}");
        sb.Append(".overall{display:inline-block;padding:6px 12px;border-radius:6px;font-weight:600;margin-bottom:18px;}");
        sb.Append("table{border-collapse:collapse;width:100%;background:#fff;border-radius:8px;overflow:hidden;}");
        sb.Append("th,td{padding:10px 12px;text-align:left;border-bottom:1px solid #e6e8ec;font-size:13px;vertical-align:top;}");
        sb.Append("th{background:#eef1f5;font-weight:600;}");
        sb.Append(".lv0{color:#137333;} .lv1{color:#a15c00;} .lv2{color:#b3261e;font-weight:600;}");
        sb.Append(".ov0{background:#e6f4ea;color:#137333;} .ov1{background:#fef3e2;color:#a15c00;} .ov2{background:#fce8e6;color:#b3261e;}");
        sb.Append("</style>\n</head>\n<body>\n");
        sb.Append("<h1>").Append(Escape(title)).Append("</h1>\n");
        sb.Append("<div class=\"sub\">").Append(Escape(subtitle)).Append("</div>\n");
        sb.Append("<div class=\"overall ov").Append(Clamp(overallLevel)).Append("\">")
          .Append(Escape(overallText)).Append("</div>\n");
        sb.Append("<table>\n<thead><tr>");
        sb.Append("<th>").Append(Escape(colItem)).Append("</th>");
        sb.Append("<th>").Append(Escape(colStatus)).Append("</th>");
        sb.Append("<th>").Append(Escape(colMeasured)).Append("</th>");
        sb.Append("<th>").Append(Escape(colAdvice)).Append("</th>");
        sb.Append("</tr></thead>\n<tbody>\n");
        foreach (var row in rows ?? Array.Empty<ServerCheckHtmlRow>())
        {
            sb.Append("<tr>");
            sb.Append("<td>").Append(Escape(row.Title)).Append("</td>");
            sb.Append("<td class=\"lv").Append(Clamp(row.Level)).Append("\">")
              .Append(Escape(row.StatusText)).Append("</td>");
            sb.Append("<td>").Append(Escape(row.Measured)).Append("</td>");
            sb.Append("<td>").Append(Escape(row.Advice)).Append("</td>");
            sb.Append("</tr>\n");
        }
        sb.Append("</tbody>\n</table>\n</body>\n</html>\n");
        return sb.ToString();
    }

    /// <summary>Пишет HTML-отчёт в файл (UTF-8 с BOM).</summary>
    public static void WriteFile(string path, string html) =>
        File.WriteAllText(path, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

    private static int Clamp(int level) => level < 0 ? 0 : level > 2 ? 2 : level;

    private static string Escape(string? value) =>
        System.Net.WebUtility.HtmlEncode(value ?? string.Empty);
}

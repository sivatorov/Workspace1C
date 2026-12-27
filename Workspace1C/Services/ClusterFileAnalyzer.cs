using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Workspace1C.Services;

/// <summary>
/// Анализатор файлов кластера 1С (<c>1CV8Clst.lst</c> / <c>1CV8Reg.lst</c>) — только чтение.
/// Извлекает кластеры, информационные базы, типы СУБД и выявляет незащищённые параметры
/// подключения. Пароли СУБД НИКОГДА не выводятся, не сохраняются и не попадают в отчёты.
/// </summary>
public static class ClusterFileAnalyzer
{
    private static readonly Regex GuidRegex = new(
        @"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$",
        RegexOptions.Compiled);

    private static readonly string[] KnownDbms =
    {
        "MSSQLServer", "PostgreSQL", "IBMDB2", "OracleDatabase"
    };

    /// <summary>Ищет стандартные файлы <c>1CV8Clst.lst</c> и <c>1CV8Reg.lst</c> на локальном компьютере.</summary>
    public static IReadOnlyList<string> DetectClusterFiles()
    {
        var roots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var pfx86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            var pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            if (!string.IsNullOrWhiteSpace(pf)) roots.Add(Path.Combine(pf, "1cv8", "srvinfo"));
            if (!string.IsNullOrWhiteSpace(pfx86)) roots.Add(Path.Combine(pfx86, "1cv8", "srvinfo"));
            if (!string.IsNullOrWhiteSpace(pd)) roots.Add(Path.Combine(pd, "1C", "1cv8"));
        }
        else
        {
            roots.Add("/home/usr1cv8/.1cv8/1C/1cv8");
            roots.Add("/var/1C/srvinfo");
        }

        var found = new List<string>();
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root))
                continue;
            try
            {
                foreach (var name in new[] { "1CV8Clst.lst", "1CV8Reg.lst" })
                    found.AddRange(Directory.EnumerateFiles(root, name, SearchOption.AllDirectories));
            }
            catch
            {
                // Нет прав на подкаталог — пропускаем без падения.
            }
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Читает и анализирует файл <c>1CV8Clst.lst</c> / <c>1CV8Reg.lst</c>.</summary>
    public static ClusterFileReport AnalyzeFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            throw new FileNotFoundException("Cluster file not found.", filePath);

        var content = File.ReadAllText(filePath, Encoding.UTF8);
        return AnalyzeContent(content, filePath);
    }

    /// <summary>Разбирает текстовое содержимое файла кластера (только чтение, пароли маскируются).</summary>
    public static ClusterFileReport AnalyzeContent(string content, string sourcePath = "")
    {
        var report = new ClusterFileReport { SourcePath = sourcePath ?? string.Empty };
        if (string.IsNullOrWhiteSpace(content))
            return report;

        var tokens = ParseNestedBraces(content);
        WalkNodes(tokens, report);
        return report;
    }

    /// <summary>Экспорт инвентаризации в CSV (UTF-8 с BOM, разделитель «;», без паролей).</summary>
    public static string ExportCsv(ClusterFileReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Name;GUID;DBMS;DbServer;DbName;DbUser;PasswordStatus;Warning");
        foreach (var ib in report.Infobases)
        {
            var pwdStatus = ib.HasStoredPassword ? "STORED_MASKED" : "EMPTY";
            var warning = ib.HasStoredPassword ? "DBMS password stored in cluster file" : "";
            sb.AppendLine(string.Join(";",
                CsvCell(ib.Name),
                CsvCell(ib.Guid),
                CsvCell(ib.Dbms),
                CsvCell(ib.DbServer),
                CsvCell(ib.DbName),
                CsvCell(ib.DbUser),
                CsvCell(pwdStatus),
                CsvCell(warning)));
        }
        return sb.ToString();
    }

    /// <summary>Экспорт инвентаризации в Markdown (без паролей).</summary>
    public static string ExportMarkdown(ClusterFileReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Инвентаризация кластера 1С");
        if (!string.IsNullOrWhiteSpace(report.SourcePath))
            sb.AppendLine($"- Источник: `{report.SourcePath}`");
        sb.AppendLine($"- Найдено баз: **{report.Infobases.Count}**");
        sb.AppendLine($"- Предупреждений безопасности: **{report.Warnings.Count}**");
        sb.AppendLine();
        sb.AppendLine("| База | СУБД | Сервер БД | Имя БД | Пользователь БД | Пароль в файле |");
        sb.AppendLine("|---|---|---|---|---|---|");
        foreach (var ib in report.Infobases)
        {
            var pwd = ib.HasStoredPassword ? "⚠️ сохранён (скрыт)" : "нет";
            sb.AppendLine($"| {ib.Name} | {ib.Dbms} | {ib.DbServer} | {ib.DbName} | {ib.DbUser} | {pwd} |");
        }
        return sb.ToString();
    }

    private static void WalkNodes(List<object> nodes, ClusterFileReport report)
    {
        // Ищем узлы ИБ формата: {GUID, "Name", "Descr", "DBMS", "DbServer", "DbName", "DbUser", "DbPwd", ...}
        if (nodes.Count >= 8 && nodes[0] is string id && GuidRegex.IsMatch(id))
        {
            var dbms = nodes.ElementAtOrDefault(3) as string ?? string.Empty;
            if (KnownDbms.Any(d => string.Equals(d, dbms, StringComparison.OrdinalIgnoreCase)))
            {
                var name = nodes.ElementAtOrDefault(1) as string ?? string.Empty;
                var dbServer = nodes.ElementAtOrDefault(4) as string ?? string.Empty;
                var dbName = nodes.ElementAtOrDefault(5) as string ?? string.Empty;
                var dbUser = nodes.ElementAtOrDefault(6) as string ?? string.Empty;
                var rawPwd = nodes.ElementAtOrDefault(7) as string ?? string.Empty;
                var hasPwd = !string.IsNullOrEmpty(rawPwd);

                report.Infobases.Add(new ClusterInfobaseEntry
                {
                    Guid = id,
                    Name = name,
                    Dbms = dbms,
                    DbServer = dbServer,
                    DbName = dbName,
                    DbUser = dbUser,
                    HasStoredPassword = hasPwd
                });

                if (hasPwd)
                {
                    report.Warnings.Add($"База «{name}» ({dbms} @ {dbServer}/{dbName}): пароль СУБД присутствует в файле кластера (значение скрыто).");
                }
            }
        }

        foreach (var child in nodes)
        {
            if (child is List<object> sub)
                WalkNodes(sub, report);
        }
    }

    /// <summary>Простой безопасный парсер вложенных скобок 1С <c>{a, "b", {c, d}}</c>.</summary>
    private static List<object> ParseNestedBraces(string text)
    {
        var root = new List<object>();
        var stack = new Stack<List<object>>();
        stack.Push(root);
        var current = new StringBuilder();
        bool inQuotes = false;

        void FlushToken()
        {
            var s = current.ToString().Trim();
            current.Clear();
            if (s.Length > 0)
                stack.Peek().Add(s);
        }

        for (int i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                        stack.Peek().Add(current.ToString());
                        current.Clear();
                    }
                }
                else
                {
                    current.Append(ch);
                }
                continue;
            }

            switch (ch)
            {
                case '"':
                    current.Clear();
                    inQuotes = true;
                    break;
                case '{':
                    FlushToken();
                    var list = new List<object>();
                    stack.Peek().Add(list);
                    stack.Push(list);
                    break;
                case '}':
                    FlushToken();
                    if (stack.Count > 1)
                        stack.Pop();
                    break;
                case ',':
                    FlushToken();
                    break;
                default:
                    current.Append(ch);
                    break;
            }
        }
        FlushToken();
        return root;
    }

    private static string CsvCell(string? value)
    {
        var s = value ?? string.Empty;
        if (s.Contains(';') || s.Contains('"') || s.Contains('\n'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }
}

public sealed class ClusterFileReport
{
    public string SourcePath { get; set; } = string.Empty;
    public List<ClusterInfobaseEntry> Infobases { get; } = new();
    public List<string> Warnings { get; } = new();
}

public sealed class ClusterInfobaseEntry
{
    public string Guid { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Dbms { get; set; } = string.Empty;
    public string DbServer { get; set; } = string.Empty;
    public string DbName { get; set; } = string.Empty;
    public string DbUser { get; set; } = string.Empty;
    /// <summary>Присутствует ли непустой пароль СУБД в файле (сам пароль никогда не сохраняется).</summary>
    public bool HasStoredPassword { get; set; }
}

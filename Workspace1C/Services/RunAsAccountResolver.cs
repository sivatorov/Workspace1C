using System;

namespace Workspace1C.Services;

/// <summary>
/// Issue #178: нормализация учётной записи для <c>runas /savecred /user:...</c>.
/// Пользователь вводит локального или доменного администратора по-разному:
/// <c>Administrator</c>, <c>Администратор</c>, <c>C776-24\Администратор</c>,
/// <c>.\Администратор</c>, <c>DOMAIN\admin</c>, <c>user@domain</c>. <c>runas</c>
/// не понимает <c>.\</c>, а локальное имя встроенного администратора на русской
/// Windows — <c>Администратор</c>, поэтому имя нужно привести к каноническому
/// <c>MACHINE\user</c> / <c>DOMAIN\user</c> до формирования аргументов.
/// <para>
/// Класс не зависит от UI-платформы (только строки), покрыт юнит-тестами;
/// локализованное имя встроенного администратора определяет Windows-помощник
/// в <c>CustomProgramLauncher</c> и передаёт параметром.
/// </para>
/// </summary>
public static class RunAsAccountResolver
{
    /// <summary>
    /// Приводит введённую учётную запись к каноническому виду:
    /// <list type="bullet">
    /// <item><c>.\user</c> → <c>MACHINE\user</c>;</item>
    /// <item>имя без домена → <c>MACHINE\user</c> (локальная учётная запись);</item>
    /// <item><c>Administrator</c>/локализованное имя администратора → <c>MACHINE\<локальное имя></c>;</item>
    /// <item><c>DOMAIN\user</c> и <c>user@domain</c> — без изменений.</item>
    /// </list>
    /// Пустая строка остаётся пустой (обычный UAC-запрос без учётной записи).
    /// </summary>
    /// <param name="raw">Введённое пользователем значение.</param>
    /// <param name="machineName">Имя компьютера (<see cref="Environment.MachineName"/>).</param>
    /// <param name="localizedAdministrator">
    /// Локализованное имя встроенного администратора (например «Администратор»);
    /// null/пусто — используется «Administrator».
    /// </param>
    public static string Normalize(string? raw, string machineName, string? localizedAdministrator = null)
    {
        var value = raw?.Trim() ?? string.Empty;
        // Пользователь мог скопировать имя в кавычках — снимаем внешние кавычки.
        value = value.Trim('"').Trim();
        if (value.Length == 0)
            return string.Empty;

        var machine = string.IsNullOrWhiteSpace(machineName) ? string.Empty : machineName.Trim();

        // «.\user» — локальная учётная запись; runas не понимает точку как домен.
        if (value.StartsWith(".\\", StringComparison.Ordinal))
        {
            var local = value.Substring(2).Trim();
            return machine.Length == 0 || local.Length == 0 ? local : machine + "\\" + local;
        }

        // Доменная учётная запись или UPN — не переписываем.
        if (value.Contains('\\', StringComparison.Ordinal) || value.Contains('@', StringComparison.Ordinal))
            return value;

        // Имя без домена — локальная учётная запись компьютера.
        var administrator = string.IsNullOrWhiteSpace(localizedAdministrator)
            ? "Administrator"
            : localizedAdministrator.Trim();
        if (value.Equals("Administrator", StringComparison.OrdinalIgnoreCase)
            || value.Equals(administrator, StringComparison.OrdinalIgnoreCase))
        {
            return machine.Length == 0 ? administrator : machine + "\\" + administrator;
        }

        return machine.Length == 0 ? value : machine + "\\" + value;
    }

    /// <summary>
    /// Экранирует учётную запись для аргумента <c>/user:</c>: имя с пробелами
    /// передаётся в кавычках, иначе <c>runas</c> разобьёт его на два аргумента.
    /// </summary>
    public static string QuoteUser(string account)
    {
        if (string.IsNullOrEmpty(account))
            return string.Empty;
        if (account.IndexOf(' ') < 0 && account.IndexOf('\t') < 0 && account.IndexOf('"') < 0)
            return account;
        return "\"" + account.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }
}

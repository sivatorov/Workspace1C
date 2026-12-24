using System;
using System.Collections.Generic;
using System.Linq;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты чистого анализатора аудита паролей и входов (пункт 1 бесплатной редакции):
/// категории находок, уровни важности, определение администраторов и проверка
/// «давно не входил» (в том числе когда данные журнала регистрации недоступны).
/// </summary>
public sealed class InfobaseAccessAuditAnalyzerTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Local);

    private static Infobase Base(string id = "b1", string name = "БП") => new() { Id = id, Name = name };

    private static InfobaseUserInfo User(
        string name, bool std = true, bool os = false, bool show = true, bool pwd = true) => new()
    {
        Name = name,
        StandardAuthentication = std,
        OSAuthentication = os,
        ShowInList = show,
        PasswordIsSet = pwd
    };

    private static Dictionary<string, IReadOnlyList<string>> Roles(
        params (string User, string[] Roles)[] items)
    {
        var map = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (user, roles) in items)
            map[user] = roles;
        return map;
    }

    private static InfobaseAccessAuditOptions OnlyStale(int staleDays = 90) => new()
    {
        CheckPasswordless = false,
        CheckAdministrators = false,
        CheckVisibleInList = false,
        CheckDisabled = false,
        CheckStaleLogin = true,
        StaleDays = staleDays
    };

    private static List<AccessAuditFinding> Analyze(
        IReadOnlyList<InfobaseUserInfo> users,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? roles = null,
        IReadOnlyDictionary<string, DateTime?>? lastSeen = null,
        InfobaseAccessAuditOptions? options = null)
        => InfobaseAccessAuditAnalyzer.Analyze(
            Base(), users, roles, lastSeen, options ?? new InfobaseAccessAuditOptions(), Now);

    [Fact]
    public void EmptyUsers_NoFindings()
    {
        Assert.Empty(Analyze(Array.Empty<InfobaseUserInfo>()));
    }

    [Fact]
    public void Passwordless_StandardAuthWithoutPassword_Detected()
    {
        var findings = Analyze(new[] { User("user1", pwd: false) },
            options: new InfobaseAccessAuditOptions
            {
                CheckPasswordless = true,
                CheckAdministrators = false,
                CheckVisibleInList = false,
                CheckDisabled = false,
                CheckStaleLogin = false
            });

        var finding = Assert.Single(findings);
        Assert.Equal(AccessAuditCategory.Passwordless, finding.Category);
        Assert.Equal(AccessAuditSeverity.Warning, finding.Severity);
    }

    [Fact]
    public void Passwordless_Administrator_EscalatesToHigh()
    {
        var findings = Analyze(
            new[] { User("admin", pwd: false) },
            roles: Roles(("admin", new[] { "ПолныеПрава" })),
            options: new InfobaseAccessAuditOptions
            {
                CheckPasswordless = true,
                CheckAdministrators = false,
                CheckVisibleInList = false,
                CheckDisabled = false,
                CheckStaleLogin = false
            });

        var finding = Assert.Single(findings);
        Assert.Equal(AccessAuditCategory.Passwordless, finding.Category);
        Assert.Equal(AccessAuditSeverity.High, finding.Severity);
        Assert.True(finding.IsAdministrator);
    }

    [Fact]
    public void Passwordless_NotReported_WhenPasswordSet()
    {
        var findings = Analyze(new[] { User("user1", pwd: true) },
            options: new InfobaseAccessAuditOptions
            {
                CheckPasswordless = true,
                CheckAdministrators = false,
                CheckVisibleInList = false,
                CheckDisabled = false,
                CheckStaleLogin = false
            });

        Assert.Empty(findings);
    }

    [Fact]
    public void Passwordless_NotReported_WhenLoginDisabled()
    {
        var findings = Analyze(new[] { User("user1", std: false, os: false, pwd: false) },
            options: new InfobaseAccessAuditOptions
            {
                CheckPasswordless = true,
                CheckAdministrators = false,
                CheckVisibleInList = false,
                CheckDisabled = false,
                CheckStaleLogin = false
            });

        Assert.Empty(findings);
    }

    [Fact]
    public void Administrator_Detected_WithRoles_AndHighSeverity()
    {
        var findings = Analyze(
            new[] { User("admin") },
            roles: Roles(("admin", new[] { "АдминистраторСистемы", "Пользователь" })),
            options: new InfobaseAccessAuditOptions
            {
                CheckPasswordless = false,
                CheckAdministrators = true,
                CheckVisibleInList = false,
                CheckDisabled = false,
                CheckStaleLogin = false
            });

        var finding = Assert.Single(findings);
        Assert.Equal(AccessAuditCategory.Administrator, finding.Category);
        Assert.Equal(AccessAuditSeverity.High, finding.Severity);
        Assert.Contains("АдминистраторСистемы", finding.Roles);
    }

    [Fact]
    public void Administrator_RoleMatch_IsCaseInsensitive()
    {
        Assert.True(InfobaseAccessAuditAnalyzer.IsAdministrator(
            "admin", Roles(("admin", new[] { "полныеправа" })), new[] { "ПолныеПрава" }));
        Assert.False(InfobaseAccessAuditAnalyzer.IsAdministrator(
            "admin", Roles(("admin", new[] { "Пользователь" })), new[] { "ПолныеПрава" }));
    }

    [Fact]
    public void VisibleInList_WarningForUser_HighForAdmin()
    {
        var options = new InfobaseAccessAuditOptions
        {
            CheckPasswordless = false,
            CheckAdministrators = false,
            CheckVisibleInList = true,
            CheckDisabled = false,
            CheckStaleLogin = false
        };

        var userFindings = Analyze(new[] { User("user1", show: true) }, options: options);
        var userFinding = Assert.Single(userFindings);
        Assert.Equal(AccessAuditCategory.VisibleInList, userFinding.Category);
        Assert.Equal(AccessAuditSeverity.Warning, userFinding.Severity);

        var adminFindings = Analyze(
            new[] { User("admin", show: true) },
            roles: Roles(("admin", new[] { "ПолныеПрава" })),
            options: options);
        var adminFinding = Assert.Single(adminFindings);
        Assert.Equal(AccessAuditSeverity.High, adminFinding.Severity);
    }

    [Fact]
    public void DisabledLogin_InfoSeverity()
    {
        var findings = Analyze(new[] { User("user1", std: false, os: false) },
            options: new InfobaseAccessAuditOptions
            {
                CheckPasswordless = false,
                CheckAdministrators = false,
                CheckVisibleInList = false,
                CheckDisabled = true,
                CheckStaleLogin = false
            });

        var finding = Assert.Single(findings);
        Assert.Equal(AccessAuditCategory.DisabledLogin, finding.Category);
        Assert.Equal(AccessAuditSeverity.Info, finding.Severity);
    }

    [Fact]
    public void StaleLogin_Skipped_WhenJournalDataUnavailable()
    {
        var findings = Analyze(new[] { User("user1") }, lastSeen: null, options: OnlyStale());
        Assert.Empty(findings);
    }

    [Fact]
    public void StaleLogin_Reported_WhenNoActivityInWindow()
    {
        var findings = Analyze(new[] { User("user1") },
            lastSeen: new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase),
            options: OnlyStale());

        var finding = Assert.Single(findings);
        Assert.Equal(AccessAuditCategory.StaleLogin, finding.Category);
        Assert.Equal(AccessAuditSeverity.Warning, finding.Severity);
        Assert.Null(finding.LastSeenLocal);
    }

    [Fact]
    public void StaleLogin_Reported_WhenLastSeenOlderThanThreshold()
    {
        var lastSeen = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase)
        {
            ["user1"] = Now.AddDays(-120)
        };

        var findings = Analyze(new[] { User("user1") }, lastSeen: lastSeen, options: OnlyStale(90));
        var finding = Assert.Single(findings);
        Assert.Equal(AccessAuditCategory.StaleLogin, finding.Category);
        Assert.Equal(120, finding.DaysSinceLastSeen);
    }

    [Fact]
    public void StaleLogin_NotReported_WhenLastSeenRecent()
    {
        var lastSeen = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase)
        {
            ["user1"] = Now.AddDays(-5)
        };

        var findings = Analyze(new[] { User("user1") }, lastSeen: lastSeen, options: OnlyStale(90));
        Assert.Empty(findings);
    }

    [Fact]
    public void StaleLogin_Administrator_EscalatesToHigh()
    {
        var lastSeen = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
        var findings = Analyze(
            new[] { User("admin") },
            roles: Roles(("admin", new[] { "ПолныеПрава" })),
            lastSeen: lastSeen,
            options: OnlyStale());

        var finding = Assert.Single(findings);
        Assert.Equal(AccessAuditSeverity.High, finding.Severity);
    }

    [Fact]
    public void MultipleCategories_ProduceMultipleFindingsForSameUser()
    {
        var findings = Analyze(
            new[] { User("admin", pwd: false, show: true) },
            roles: Roles(("admin", new[] { "ПолныеПрава" })),
            options: new InfobaseAccessAuditOptions
            {
                CheckPasswordless = true,
                CheckAdministrators = true,
                CheckVisibleInList = true,
                CheckDisabled = false,
                CheckStaleLogin = false
            });

        Assert.Equal(3, findings.Count);
        Assert.Contains(findings, f => f.Category == AccessAuditCategory.Passwordless);
        Assert.Contains(findings, f => f.Category == AccessAuditCategory.Administrator);
        Assert.Contains(findings, f => f.Category == AccessAuditCategory.VisibleInList);
    }

    [Fact]
    public void Analyze_ReportsInfobaseIdentity()
    {
        var findings = InfobaseAccessAuditAnalyzer.Analyze(
            Base("id-42", "УТ"),
            new[] { User("user1", std: false, os: false) },
            null,
            null,
            new InfobaseAccessAuditOptions
            {
                CheckPasswordless = false,
                CheckAdministrators = false,
                CheckVisibleInList = false,
                CheckDisabled = true,
                CheckStaleLogin = false
            },
            Now);

        var finding = Assert.Single(findings);
        Assert.Equal("id-42", finding.InfobaseId);
        Assert.Equal("УТ", finding.InfobaseName);
        Assert.Equal("user1", finding.UserName);
    }
}

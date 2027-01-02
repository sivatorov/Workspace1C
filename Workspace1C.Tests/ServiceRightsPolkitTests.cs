using System;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты генерации и разбора правил Polkit для выдачи прав на службы systemd (issue #241).
/// </summary>
public sealed class ServiceRightsPolkitTests
{
    [Theory]
    [InlineData("semion", true)]
    [InlineData("srv1cv8-8.3.27.1483@default.service", true)]
    [InlineData("postgresql.service", true)]
    [InlineData("", false)]
    [InlineData("bad\"name", false)]
    [InlineData("bad name", false)]
    [InlineData("bad\nname", false)]
    public void IsSafePolkitIdentifier_ValidatesCorrectly(string value, bool expected)
    {
        Assert.Equal(expected, ServiceRights.IsSafePolkitIdentifier(value));
    }

    [Fact]
    public void BuildAndParsePolkitRule_RoundTripsUnitsForSameUser()
    {
        var rule = ServiceRights.BuildPolkitRule("semion", new[]
        {
            "srv1cv8.service",
            "postgresql.service",
            "srv1cv8.service",
            "bad\"unit"
        });

        Assert.Contains("org.freedesktop.systemd1.manage-units", rule, StringComparison.Ordinal);
        Assert.Contains("subject.user == \"semion\"", rule, StringComparison.Ordinal);
        Assert.Contains("polkit.Result.YES", rule, StringComparison.Ordinal);

        var parsed = ServiceRights.ParsePolkitRuleUnits(rule, "semion");
        Assert.Equal(2, parsed.Count);
        Assert.Contains("postgresql.service", parsed);
        Assert.Contains("srv1cv8.service", parsed);

        // Для другого пользователя правило не считается совпадающим
        var other = ServiceRights.ParsePolkitRuleUnits(rule, "root");
        Assert.Empty(other);
    }
}

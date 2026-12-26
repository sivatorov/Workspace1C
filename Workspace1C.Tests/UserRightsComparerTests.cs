using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Тесты чистого сравнения ролей двух пользователей (пункт 4 бесплатной редакции):
/// общие роли, роли только у первого и только у второго, регистронезависимость,
/// игнорирование пустых имён и признак совпадения наборов.
/// </summary>
public sealed class UserRightsComparerTests
{
    [Fact]
    public void Compare_SplitsCommonLeftAndRight_AndSorts()
    {
        var cmp = UserRightsComparer.Compare(
            "admin", new[] { "ПолныеПрава", "Пользователь", "Чтение" },
            "user1", new[] { "Пользователь", "Запись" });

        Assert.Equal("admin", cmp.LeftName);
        Assert.Equal("user1", cmp.RightName);
        Assert.Equal(new[] { "Пользователь" }, cmp.Common);
        Assert.Equal(new[] { "ПолныеПрава", "Чтение" }, cmp.LeftOnly);
        Assert.Equal(new[] { "Запись" }, cmp.RightOnly);
        Assert.False(cmp.Identical);
    }

    [Fact]
    public void Compare_IsCaseInsensitive_AndTrims()
    {
        var cmp = UserRightsComparer.Compare(
            "a", new[] { "Роль", " Роль ", "Пользователь" },
            "b", new[] { "роль" });

        Assert.Equal(new[] { "Роль" }, cmp.Common);
        Assert.Equal(new[] { "Пользователь" }, cmp.LeftOnly);
        Assert.Empty(cmp.RightOnly);
    }

    [Fact]
    public void Compare_IdenticalSets_ReportsIdentical()
    {
        var cmp = UserRightsComparer.Compare(
            "a", new[] { "Пользователь", "Чтение" },
            "b", new[] { "Чтение", "Пользователь" });

        Assert.True(cmp.Identical);
        Assert.Empty(cmp.LeftOnly);
        Assert.Empty(cmp.RightOnly);
        Assert.Equal(2, cmp.Common.Count);
    }

    [Fact]
    public void Compare_IgnoresBlankRoles_AndNullInputs()
    {
        var cmp = UserRightsComparer.Compare("a", null, "b", new[] { "  ", "Роль" });

        Assert.Empty(cmp.Common);
        Assert.Empty(cmp.LeftOnly);
        Assert.Equal(new[] { "Роль" }, cmp.RightOnly);
    }

    [Fact]
    public void Compare_WithAccessGroups_SplitsCommonLeftAndRight()
    {
        var cmp = UserRightsComparer.Compare(
            "admin", new[] { "Пользователь" }, new[] { "Администраторы", "Бухгалтеры" },
            "user1", new[] { "Пользователь" }, new[] { "Бухгалтеры", "Кассиры" });

        Assert.Equal(new[] { "Пользователь" }, cmp.Common);
        Assert.Empty(cmp.LeftOnly);
        Assert.Empty(cmp.RightOnly);
        Assert.Equal(new[] { "Бухгалтеры" }, cmp.CommonGroups);
        Assert.Equal(new[] { "Администраторы" }, cmp.LeftOnlyGroups);
        Assert.Equal(new[] { "Кассиры" }, cmp.RightOnlyGroups);
        Assert.True(cmp.HasGroups);
        Assert.False(cmp.Identical);
    }

    [Fact]
    public void ParseAccessGroups_AndAttach_MatchesByIbNameThenFullName()
    {
        using var doc = JsonDocument.Parse("""
        {
          "available": true,
          "items": [
            { "ibName": "admin", "refName": "Администратор", "group": "Администраторы" },
            { "ibName": "", "refName": "Иванов И.И.", "group": "Бухгалтеры" },
            { "ibName": "admin", "refName": "Администратор", "group": "Бухгалтеры" }
          ]
        }
        """);

        var (available, items) = UserRightsService.ParseAccessGroups(doc.RootElement);
        Assert.True(available);
        Assert.Equal(3, items.Count);

        var users = new List<UserRightsUser>
        {
            new() { Name = "admin", FullName = "Администратор" },
            new() { Name = "ivanov", FullName = "Иванов И.И." }
        };
        UserRightsService.AttachAccessGroups(users, items);

        Assert.Equal(new[] { "Администраторы", "Бухгалтеры" }, users[0].AccessGroups);
        Assert.Equal(new[] { "Бухгалтеры" }, users[1].AccessGroups);
    }

    [Fact]
    public void ComTools_AreMarkedWindowsOnly_InUtilitiesMenuCatalog()
    {
        var audit = UtilitiesMenuCatalog.Find("InfobaseAccessAudit");
        var rights = UtilitiesMenuCatalog.Find("UserRights");

        Assert.NotNull(audit);
        Assert.NotNull(rights);
        Assert.True(audit!.WindowsOnly);
        Assert.True(rights!.WindowsOnly);
        Assert.False(string.IsNullOrWhiteSpace(audit.DisplayToolTip()));
        Assert.False(string.IsNullOrWhiteSpace(rights.DisplayToolTip()));
    }
}

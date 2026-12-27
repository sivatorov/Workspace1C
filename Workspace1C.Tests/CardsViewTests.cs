using System;
using Workspace1C.Models;
using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

public sealed class CardsViewTests
{
    [Theory]
    [InlineData(null, "table", false)]
    [InlineData("", "table", false)]
    [InlineData("unknown", "table", false)]
    [InlineData("table", "table", false)]
    [InlineData("TABLE", "table", false)]
    [InlineData("cards", "cards", true)]
    [InlineData("  Cards  ", "cards", true)]
    public void BaseListViewModes_Normalize_And_IsCards(string? raw, string expected, bool expectedIsCards)
    {
        Assert.Equal(expected, BaseListViewModes.Normalize(raw));
        Assert.Equal(expectedIsCards, BaseListViewModes.IsCards(raw));
    }

    [Theory]
    [InlineData("Бухгалтерия", "БП 3.0", false, CardIconKind.Accounting)]
    [InlineData("Зарплата и кадры", "ЗУП 3.1", true, CardIconKind.Payroll)]
    [InlineData("Управление торговлей", "УТ 11.5", true, CardIconKind.Trade)]
    [InlineData("ERP — тестирование", "ERP 2.5", true, CardIconKind.Erp)]
    [InlineData("Розница", "Розница 3.0", true, CardIconKind.Retail)]
    [InlineData("Демо-база", "УНФ 3.0", false, CardIconKind.SmallBusiness)]
    [InlineData("СЭД компании", "Документооборот", true, CardIconKind.Documents)]
    [InlineData("Бюджет", "БГУ 2.0", true, CardIconKind.PublicSector)]
    [InlineData("Холдинг", "Управление холдингом", true, CardIconKind.Holding)]
    [InlineData("Клиника", "Медицина", false, CardIconKind.Medicine)]
    [InlineData("CustomServerBase", "", true, CardIconKind.Server)]
    [InlineData("CustomFileBase", "", false, CardIconKind.File)]
    public void CardIconResolver_DetectsExpectedKind(string name, string config, bool isServer, CardIconKind expected)
    {
        var desc = CardIconResolver.Resolve(name, config, isServer);
        Assert.Equal(expected, desc.Kind);
        Assert.StartsWith("#", desc.LightBackgroundHex);
        Assert.StartsWith("#", desc.LightForegroundHex);
        Assert.StartsWith("#", desc.DarkBackgroundHex);
        Assert.StartsWith("#", desc.DarkForegroundHex);
        Assert.False(string.IsNullOrWhiteSpace(desc.SvgPathData));
    }

    [Fact]
    public void CardIconResolver_CustomBaseIconAndColor_OverridesAutoDetection()
    {
        var ib = new Infobase
        {
            Name = "Бухгалтерия",
            ConfigurationName = "БП 3.0",
            Icon = "rocket",
            IconColor = "#059669"
        };

        var desc = CardIconResolver.Resolve(ib);
        Assert.Equal(CardIconKind.Rocket, desc.Kind);
        Assert.Equal("#059669", desc.LightForegroundHex);
        Assert.StartsWith("#", desc.LightBackgroundHex);
        Assert.StartsWith("#", desc.DarkBackgroundHex);
        Assert.StartsWith("#", desc.DarkForegroundHex);
    }

    [Fact]
    public void CardIconResolver_CatalogAndPresets_AreNonEmptyAndValid()
    {
        Assert.True(CardIconResolver.Catalog.Count >= 18);
        Assert.True(CardIconResolver.ColorPresets.Count >= 10);
        foreach (var opt in CardIconResolver.Catalog)
        {
            Assert.NotNull(CardIconResolver.FindByKey(opt.Key));
            Assert.False(string.IsNullOrWhiteSpace(opt.Descriptor.SvgPathData));
        }
    }

    [Fact]
    public void InfobaseEditor_ApplyEdits_PreservesCustomIconAndColor()
    {
        var target = new Infobase { Id = "1", Name = "Old" };
        var edited = new Infobase
        {
            Id = "1",
            Name = "New",
            Icon = "shield",
            IconColor = "#7C3AED"
        };

        InfobaseEditor.ApplyEdits(target, edited);
        Assert.Equal("shield", target.Icon);
        Assert.Equal("#7C3AED", target.IconColor);
    }

    [Fact]
    public void ColorScheme_BlueAndGreen_UseHarmoniousNonYellowHoverTints()
    {
        var blue = ColorScheme.CreateBlue();
        var green = ColorScheme.CreateGreen();

        Assert.NotEqual("#FFF3CD", blue.LightColors["ItemHoverColor"]);
        Assert.NotEqual("#FFF3CD", green.LightColors["ItemHoverColor"]);
        Assert.Equal("#EEF4FF", blue.LightColors["ContentBackgroundColor"]);
        Assert.Equal("#ECFDF5", green.LightColors["ContentBackgroundColor"]);
    }

    [Fact]
    public void CardIconResolver_FormatRunningBadge_ReflectsRunningState()
    {
        var ib = new Infobase { Name = "Test" };
        Assert.Equal(string.Empty, CardIconResolver.FormatRunningBadge(ib));

        ib.IsEnterpriseRunning = true;
        Assert.Equal("1С", CardIconResolver.FormatRunningBadge(ib));

        ib.IsConfiguratorRunning = true;
        Assert.Equal("1С + К", CardIconResolver.FormatRunningBadge(ib));

        ib.IsEnterpriseRunning = false;
        Assert.Equal("К", CardIconResolver.FormatRunningBadge(ib));
    }

    [Fact]
    public void CardIconResolver_FormatMetaLine_CombinesPlatformAndLastLaunch()
    {
        var ib = new Infobase
        {
            Name = "Test",
            PlatformVersion = "8.3.27.1500"
        };
        var line = CardIconResolver.FormatMetaLine(ib);
        Assert.Contains("8.3.27.1500", line, StringComparison.Ordinal);
    }

    [Fact]
    public void AppSettings_DefaultBaseListViewMode_IsTable()
    {
        var settings = new AppSettings();
        Assert.Equal(BaseListViewModes.Table, settings.BaseListViewMode);
    }

    [Fact]
    public void CardIconResolver_CustomConfigRule_OverridesAutoHeuristicAndAppliesColor()
    {
        try
        {
            CardIconResolver.SetCustomRules(new[]
            {
                new ConfigurationIconRule
                {
                    Pattern = "Альфа-Авто",
                    Icon = "rocket",
                    Color = "#DC2626"
                }
            });

            var ib = new Infobase
            {
                Name = "Рабочая",
                ConfigurationName = "1С-Рарус: Альфа-Авто 6",
                Connection = new() { Type = ConnectionType.ClientServer }
            };

            var desc = CardIconResolver.Resolve(ib);
            Assert.Equal(CardIconKind.Rocket, desc.Kind);
            Assert.Equal("#DC2626", desc.LightForegroundHex);
        }
        finally
        {
            CardIconResolver.SetCustomRules(null);
        }
    }

    [Fact]
    public void CardIconResolver_ExplicitBaseIcon_TakesPrecedenceOverCustomConfigRule()
    {
        try
        {
            CardIconResolver.SetCustomRules(new[]
            {
                new ConfigurationIconRule
                {
                    Pattern = "Бухгалтерия",
                    Icon = "rocket",
                    Color = "#DC2626"
                }
            });

            var ib = new Infobase
            {
                Name = "БП Основная",
                ConfigurationName = "Бухгалтерия предприятия 3.0",
                Icon = "shield",
                IconColor = "#059669",
                Connection = new() { Type = ConnectionType.File }
            };

            var desc = CardIconResolver.Resolve(ib);
            Assert.Equal(CardIconKind.Shield, desc.Kind);
            Assert.Equal("#059669", desc.LightForegroundHex);
        }
        finally
        {
            CardIconResolver.SetCustomRules(null);
        }
    }
}

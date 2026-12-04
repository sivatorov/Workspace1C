using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Issue #196 (п.2): чистая логика начального состояния сворачиваемых групп окна
/// «Создание информационной базы» и стартовой высоты окна. Обе платформы (WPF и
/// Avalonia) считают одинаково, поэтому проверяется без запуска окон.
/// </summary>
public sealed class Issue196CreateInfobaseGroupsTests
{
    // ===================== Начальное состояние групп =====================

    [Fact]
    public void VisibleGroupCount_TwoFromTemplate_OneEmpty()
    {
        // Из шаблона — две группы («Данные ИБ» и «Шаблон»); пустая база — одна.
        Assert.Equal(2, CreateInfobaseGroupState.VisibleGroupCount(fromTemplate: true));
        Assert.Equal(1, CreateInfobaseGroupState.VisibleGroupCount(fromTemplate: false));
    }

    [Fact]
    public void IsCollapsible_OnlyWhenMoreThanOneGroup()
    {
        // Сворачивание применяется только когда групп больше одной.
        Assert.True(CreateInfobaseGroupState.IsCollapsible(groupCount: 2));
        Assert.False(CreateInfobaseGroupState.IsCollapsible(groupCount: 1));
        Assert.False(CreateInfobaseGroupState.IsCollapsible(groupCount: 0));
    }

    [Fact]
    public void IsExpandedInitially_OnlyTopGroup()
    {
        // Развёрнута только верхняя группа («Данные ИБ»), остальные свёрнуты.
        Assert.True(CreateInfobaseGroupState.IsExpandedInitially(
            CreateInfobaseGroupState.DataGroupIndex));
        Assert.False(CreateInfobaseGroupState.IsExpandedInitially(
            CreateInfobaseGroupState.TemplateGroupIndex));
    }

    [Fact]
    public void EmptyBase_SingleGroup_NotCollapsibleAndExpanded()
    {
        // Пустая файловая база: группа одна — сворачивание не применяется, группа развёрнута.
        var groupCount = CreateInfobaseGroupState.VisibleGroupCount(fromTemplate: false);
        Assert.False(CreateInfobaseGroupState.IsCollapsible(groupCount));
        Assert.True(CreateInfobaseGroupState.IsExpandedInitially(
            CreateInfobaseGroupState.DataGroupIndex));
    }

    [Fact]
    public void FromTemplate_TopExpanded_TemplateCollapsed()
    {
        // Создание из шаблона: верхняя группа развёрнута, «Шаблон» свёрнута.
        var groupCount = CreateInfobaseGroupState.VisibleGroupCount(fromTemplate: true);
        Assert.True(CreateInfobaseGroupState.IsCollapsible(groupCount));
        Assert.True(CreateInfobaseGroupState.IsExpandedInitially(
            CreateInfobaseGroupState.DataGroupIndex));
        Assert.False(CreateInfobaseGroupState.IsExpandedInitially(
            CreateInfobaseGroupState.TemplateGroupIndex));
    }

    // ===================== Стартовая высота окна =====================

    [Fact]
    public void StartHeight_FitsTypicalSmallScreen()
    {
        // Экран 768 px при масштабировании 125 % даёт рабочую область ~614 DIP.
        // Стартовая высота (под одну развёрнутую группу) должна в неё помещаться.
        const double workAreaDip = 768 / 1.25;
        Assert.True(CreateInfobaseWindowLayout.StartHeight
            <= DialogWorkAreaPolicy.MaxHeight(workAreaDip));
    }

    [Fact]
    public void StartHeightFor_TypicalScreen_KeepsStartHeight()
    {
        // На типичном экране стартовая высота не клампится (помещается как есть).
        const double workAreaDip = 768 / 1.25;
        Assert.Equal(
            CreateInfobaseWindowLayout.StartHeight,
            CreateInfobaseWindowLayout.StartHeightFor(workAreaDip));
    }

    [Fact]
    public void StartHeightFor_TinyScreen_ClampedToWorkArea()
    {
        // На очень маленьком экране окно уменьшается до рабочей области,
        // но остаётся не меньше нуля и помещается целиком.
        const double workAreaDip = 360;
        var height = CreateInfobaseWindowLayout.StartHeightFor(workAreaDip);
        Assert.True(height <= DialogWorkAreaPolicy.MaxHeight(workAreaDip));
        Assert.True(height > 0);
    }

    [Fact]
    public void StartHeight_NotBelowMinHeight()
    {
        Assert.True(CreateInfobaseWindowLayout.MinHeight <= CreateInfobaseWindowLayout.StartHeight);
        Assert.True(CreateInfobaseWindowLayout.StartHeight <= CreateInfobaseWindowLayout.MaxHeight);
    }
}

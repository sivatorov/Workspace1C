using Workspace1C.Services;
using Xunit;

namespace Workspace1C.Tests;

/// <summary>
/// Разбор вывода 1С при выполнении CREATEINFOBASE (issue #197): распознавание сообщения
/// «База данных уже существует» (RU/EN), чтобы вместо «кода 1» показать понятную причину.
/// Без реальной платформы 1С.
/// </summary>
public sealed class Issue197CreateInfobaseErrorParsingTests
{
    [Theory]
    [InlineData("База данных уже существует")]
    [InlineData("Ошибка: База данных уже существует.")]
    [InlineData("Информационная база уже существует в кластере")]
    [InlineData("База с таким именем уже существует")]
    [InlineData("The database already exists")]
    [InlineData("database already exists")]
    [InlineData("Infobase already exists")]
    [InlineData("...уже существует...")]
    public void IsAlreadyExists_RecognizesMarkers(string output)
        => Assert.True(CreateInfobaseOutputParser.IsAlreadyExists(output));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1cv8 завершился с кодом 1")]
    [InlineData("Недостаточно прав пользователя на информационную базу")]
    [InlineData("Ошибка подключения к серверу 1С")]
    public void IsAlreadyExists_IgnoresUnrelated(string? output)
        => Assert.False(CreateInfobaseOutputParser.IsAlreadyExists(output));

    [Fact]
    public void IsAlreadyExists_IsCaseInsensitive()
        => Assert.True(CreateInfobaseOutputParser.IsAlreadyExists("ALREADY EXISTS"));

    [Fact]
    public void FirstMeaningfulLine_SkipsEmptyLines()
        => Assert.Equal("Ошибка создания",
            CreateInfobaseOutputParser.FirstMeaningfulLine("\r\n   \nОшибка создания\nещё строка"));

    [Fact]
    public void FirstMeaningfulLine_NullForEmpty()
        => Assert.Null(CreateInfobaseOutputParser.FirstMeaningfulLine("  \r\n \n"));

    [Fact]
    public void FirstMeaningfulLine_NullForNull()
        => Assert.Null(CreateInfobaseOutputParser.FirstMeaningfulLine(null));
}

namespace FrameForge.Core.Tests;

public sealed class FrameworkSupportLevelTests
{
    [Fact]
    public void DefaultValueIsTheSafestSupportLevel()
    {
        Assert.Equal(FrameworkSupportLevel.Reference, default);
    }

    [Fact]
    public void SupportLevelsMatchTheCatalogContract()
    {
        Assert.Equal(
            ["Reference", "Experimental", "Verified"],
            Enum.GetNames<FrameworkSupportLevel>());
    }

    [Fact]
    public void FrameworkDefinitionDefaultsToReferenceSupport()
    {
        var definition = CreateDefinition();

        Assert.Equal(FrameworkSupportLevel.Reference, definition.SupportLevel);
    }

    [Fact]
    public void FrameworkDefinitionCopiesItsCollections()
    {
        var useCases = new List<string> { "Applications web" };
        var definition = CreateDefinition(useCases: useCases);
        useCases.Add("Autre cas");

        Assert.Equal(["Applications web"], definition.UseCases);
    }

    [Theory]
    [InlineData("../framework")]
    [InlineData("Framework")]
    [InlineData("double--hyphen")]
    public void FrameworkDefinitionRejectsInvalidIdentifiers(string id)
    {
        var exception = Assert.Throws<ArgumentException>(() => CreateDefinition(id: id));

        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void FrameworkDefinitionRequiresHttpsDocumentation()
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            CreateDefinition(documentationUri: new Uri("http://example.test/docs")));

        Assert.Equal("documentationUri", exception.ParamName);
    }

    [Fact]
    public void FrameworkCommandRejectsExecutablePaths()
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            FrameworkCommand.Create("../dotnet", ["new", "web"]));

        Assert.Equal("executable", exception.ParamName);
    }

    [Fact]
    public void FrameworkCommandPreservesSeparateArguments()
    {
        var arguments = new List<string> { "new", "web", "--name", "sample;echo unsafe", "" };
        var command = FrameworkCommand.Create("dotnet", arguments);
        arguments.Clear();

        Assert.Equal(["new", "web", "--name", "sample;echo unsafe", ""], command.Arguments);
    }

    [Theory]
    [InlineData("--dotnet")]
    [InlineData("..")]
    public void FrameworkCommandRejectsNonExecutableNames(string executable)
    {
        Assert.Throws<ArgumentException>(() => FrameworkCommand.Create(executable, []));
    }

    private static FrameworkDefinition CreateDefinition(
        string id = "asp-net-core",
        IEnumerable<string>? useCases = null,
        Uri? documentationUri = null)
    {
        return FrameworkDefinition.Create(
            id,
            "ASP.NET Core",
            "C#",
            "Web",
            "Framework web multiplateforme.",
            useCases ?? ["Applications web"],
            ["Intégré à .NET"],
            ["Nécessite le SDK .NET"],
            documentationUri ?? new Uri("https://learn.microsoft.com/aspnet/core"),
            FrameworkCommand.Create("dotnet", ["new", "web"]));
    }
}

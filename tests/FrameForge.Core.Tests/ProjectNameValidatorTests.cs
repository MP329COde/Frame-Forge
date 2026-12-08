using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class ProjectNameValidatorTests
{
    [Theory]
    [InlineData("Demo")]
    [InlineData("my-project_2")]
    [InlineData("Project.Name")]
    public void GetValidationError_ReturnsNullForValidNames(string name)
    {
        Assert.Null(ProjectNameValidator.GetValidationError(name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../outside")]
    [InlineData("folder/name")]
    [InlineData("folder\\name")]
    [InlineData("1project")]
    [InlineData("project.")]
    [InlineData("CON")]
    [InlineData("con.settings")]
    public void GetValidationError_RejectsInvalidOrReservedNames(string name)
    {
        Assert.NotNull(ProjectNameValidator.GetValidationError(name));
    }

    [Fact]
    public void GetValidationError_RejectsNamesLongerThan64Characters()
    {
        var name = $"a{new string('b', 64)}";

        Assert.NotNull(ProjectNameValidator.GetValidationError(name));
    }
}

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
}

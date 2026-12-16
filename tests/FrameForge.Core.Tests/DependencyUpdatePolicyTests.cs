using FrameForge.Core;

namespace FrameForge.Core.Tests;

public sealed class DependencyUpdatePolicyTests
{
    [Fact]
    public void RecommendsHighestStablePatchWithinCurrentMajorOnly()
    {
        var decision = DependencyUpdatePolicy.Recommend("2.4.0",
            ["2.4.1", "2.9.0-beta.1", "3.0.0", "2.8.2", "2.8.2"]);

        Assert.Equal(DependencyUpdateStatus.UpdateAvailable, decision.Status);
        Assert.Equal("2.8.2", decision.RecommendedVersion);
        Assert.Equal("3.0.0", decision.HigherMajorVersion);
        Assert.Contains("3.0.0", decision.Message, StringComparison.Ordinal);
        Assert.Contains("ne sera pas sélectionnée", decision.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("4.1.0-beta.1")]
    [InlineData("*")]
    [InlineData("latest")]
    [InlineData("<4.0")]
    [InlineData(">=2.0")]
    [InlineData("^2.4.0")]
    [InlineData("~2.4.0")]
    [InlineData(null)]
    public void UnknownOrPrereleaseCurrentVersionsRemainUnverified(string? current)
    {
        var decision = DependencyUpdatePolicy.Recommend(current, ["4.2.0", "5.0.0"]);

        Assert.Equal(DependencyUpdateStatus.Unverified, decision.Status);
        Assert.Null(decision.RecommendedVersion);
    }

    [Fact]
    public void NoSameMajorStableUpdateIsNotAnUpdate()
    {
        var decision = DependencyUpdatePolicy.Recommend("1.2.0", ["1.2.0", "2.0.0"]);

        Assert.Equal(DependencyUpdateStatus.UpToDate, decision.Status);
        Assert.Null(decision.RecommendedVersion);
        Assert.Equal("2.0.0", decision.HigherMajorVersion);
        Assert.Contains("2.0.0", decision.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HighestStableMajorIsReportedWithoutSelectingPrereleases()
    {
        var decision = DependencyUpdatePolicy.Recommend("1.2.0",
            ["1.3.0", "2.9.0", "3.1.0", "4.0.0-beta.1", "3.0.0"]);

        Assert.Equal("1.3.0", decision.RecommendedVersion);
        Assert.Equal("3.1.0", decision.HigherMajorVersion);
        Assert.Contains("3.1.0", decision.Message, StringComparison.Ordinal);
    }
}

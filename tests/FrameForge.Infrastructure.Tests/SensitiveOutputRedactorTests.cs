using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class SensitiveOutputRedactorTests
{
    [Fact]
    public void RedactReplacesSecretValuesInProcessOutput()
    {
        var result = SensitiveOutputRedactor.Redact(
            "token=password; password",
            ["pass", "password"]);

        Assert.Equal("token=[masqué]; [masqué]", result);
    }

    [Fact]
    public void RedactMasksEachLineOfMultilineSecrets()
    {
        var result = SensitiveOutputRedactor.Redact(
            "first=alpha; second=beta",
            ["alpha\nbeta"]);

        Assert.Equal("first=[masqué]; second=[masqué]", result);
    }
}

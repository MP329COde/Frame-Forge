using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class RuntimePinServiceTests : IDisposable
{
    private readonly string root = Path.Combine(
        Directory.GetCurrentDirectory(),
        $"runtime-pin-tests-{Guid.NewGuid():N}");
    private readonly RuntimePinService service = new();

    [Fact]
    public void CreatesProjectLocalRecognizedPinWithoutRunningAManager()
    {
        var project = CreateProject();
        var plan = service.Plan(project, RuntimeManager.Fnm, "22.11.0");

        Assert.Equal(Path.Combine(project, ".nvmrc"), plan.FilePath);
        Assert.Null(plan.ExistingSha256);
        Assert.False(File.Exists(plan.FilePath));

        var result = service.Apply(plan);

        Assert.True(result.Changed);
        Assert.Equal("22.11.0" + Environment.NewLine, File.ReadAllText(plan.FilePath));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plan.Contents))), result.Sha256);
        Assert.Equal(new[] { ".nvmrc" }, Directory.GetFiles(project).Select(Path.GetFileName));
    }

    [Fact]
    public void ExistingPinRequiresMatchingFingerprintAndFreshContent()
    {
        var project = CreateProject();
        var path = Path.Combine(project, ".python-version");
        File.WriteAllText(path, "3.12.0" + Environment.NewLine);
        var plan = service.Plan(project, RuntimeManager.Uv, "3.13.2");

        Assert.Throws<InvalidOperationException>(() => service.Apply(plan));
        Assert.Throws<InvalidOperationException>(() => service.Apply(plan, new string('0', 64)));
        Assert.Equal("3.12.0" + Environment.NewLine, File.ReadAllText(path));

        File.WriteAllText(path, "3.12.1" + Environment.NewLine);
        var error = Assert.Throws<InvalidOperationException>(() =>
            service.Apply(plan, plan.ExistingSha256));

        Assert.Contains("changé depuis", error.Message, StringComparison.Ordinal);
        Assert.Equal("3.12.1" + Environment.NewLine, File.ReadAllText(path));

        var refreshedPlan = service.Plan(project, RuntimeManager.Uv, "3.13.2");
        var result = service.Apply(refreshedPlan, refreshedPlan.ExistingSha256);
        Assert.True(result.Changed);
        Assert.Equal("3.13.2" + Environment.NewLine, File.ReadAllText(path));
    }

    [Fact]
    public void FailedAtomicPublicationKeepsOriginalAndRemovesTemporaryFile()
    {
        var project = CreateProject();
        var path = Path.Combine(project, ".python-version");
        var original = "3.12.0" + Environment.NewLine;
        File.WriteAllText(path, original);
        var plan = service.Plan(project, RuntimeManager.Uv, "3.13.2");
        var failingService = new RuntimePinService((_, _, _) => throw new IOException("publication failure"));

        var error = Assert.Throws<IOException>(() => failingService.Apply(plan, plan.ExistingSha256));

        Assert.Equal("publication failure", error.Message);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Equal(new[] { ".python-version" }, Directory.GetFiles(project).Select(Path.GetFileName));
    }

    [Fact]
    public void IdenticalPinIsNoOpAndAmbiguousFilesAreRejected()
    {
        var project = CreateProject();
        File.WriteAllText(Path.Combine(project, ".nvmrc"), "22.11.0" + Environment.NewLine);
        Assert.True(service.Plan(project, RuntimeManager.Fnm, "22.11.0").IsNoOp);

        File.WriteAllText(Path.Combine(project, ".node-version"), "22.11.0" + Environment.NewLine);
        var error = Assert.Throws<InvalidOperationException>(() =>
            service.Plan(project, RuntimeManager.Fnm, "22.11.0"));

        Assert.Contains("Plusieurs fichiers", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NoOpRechecksThePlannedFingerprintBeforeReturning()
    {
        var project = CreateProject();
        var path = Path.Combine(project, ".nvmrc");
        File.WriteAllText(path, "22.11.0" + Environment.NewLine);
        var plan = service.Plan(project, RuntimeManager.Fnm, "22.11.0");
        File.WriteAllText(path, "20.1.0" + Environment.NewLine);

        var error = Assert.Throws<IOException>(() => service.Apply(plan));

        Assert.Contains("changé depuis", error.Message, StringComparison.Ordinal);
        Assert.Equal("20.1.0" + Environment.NewLine, File.ReadAllText(path));
    }

    [Fact]
    public void WritesRustupProjectToolchainFileWithoutChangingGlobalDefaults()
    {
        var project = CreateProject();
        var plan = service.Plan(project, RuntimeManager.Rustup, "1.85.0-aarch64-apple-darwin");

        Assert.Equal("rust-toolchain.toml", plan.FileName);
        var result = service.Apply(plan);

        Assert.True(result.Changed);
        Assert.Equal(
            $"[toolchain]{Environment.NewLine}channel = \"1.85.0-aarch64-apple-darwin\"{Environment.NewLine}",
            File.ReadAllText(plan.FilePath));
    }

    [Fact]
    public void ReplacingPrivateUnixPinPreservesItsPermissions()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var project = CreateProject();
        var path = Path.Combine(project, "rust-toolchain.toml");
        File.WriteAllText(path, $"[toolchain]{Environment.NewLine}channel = \"stable\"{Environment.NewLine}");
        var privateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        File.SetUnixFileMode(path, privateMode);

        var plan = service.Plan(project, RuntimeManager.Rustup, "1.85.0-aarch64-apple-darwin");
        service.Apply(plan, plan.ExistingSha256);

        Assert.Equal(privateMode, File.GetUnixFileMode(path));
        Assert.Contains("channel = \"1.85.0-aarch64-apple-darwin\"", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void RustupTomlUpdatePreservesSupportedComponentsTargetsAndProfile()
    {
        var project = CreateProject();
        var path = Path.Combine(project, "rust-toolchain.toml");
        var previous =
            $"[toolchain]{Environment.NewLine}" +
            $"channel = \"stable\"{Environment.NewLine}" +
            $"components = [\"rustfmt\", \"clippy\"]{Environment.NewLine}" +
            $"targets = [\"wasm32-wasip1\"]{Environment.NewLine}" +
            $"profile = \"minimal\"{Environment.NewLine}";
        File.WriteAllText(path, previous);

        var plan = service.Plan(project, RuntimeManager.Rustup, "1.85.0-aarch64-apple-darwin");
        Assert.Contains("components = [\"rustfmt\", \"clippy\"]", plan.Contents, StringComparison.Ordinal);
        Assert.Contains("targets = [\"wasm32-wasip1\"]", plan.Contents, StringComparison.Ordinal);
        Assert.Contains("profile = \"minimal\"", plan.Contents, StringComparison.Ordinal);

        service.Apply(plan, plan.ExistingSha256);

        Assert.Equal(
            previous.Replace("channel = \"stable\"", "channel = \"1.85.0-aarch64-apple-darwin\"", StringComparison.Ordinal),
            File.ReadAllText(path));
    }

    [Fact]
    public void RustupTomlRejectsUnsupportedFieldsWithoutChangingTheFile()
    {
        var project = CreateProject();
        var path = Path.Combine(project, "rust-toolchain.toml");
        var existing = $"[toolchain]{Environment.NewLine}channel = \"stable\"{Environment.NewLine}path = \"../local\"{Environment.NewLine}";
        File.WriteAllText(path, existing);

        var error = Assert.Throws<InvalidOperationException>(() =>
            service.Plan(project, RuntimeManager.Rustup, "1.85.0-aarch64-apple-darwin"));

        Assert.Contains("formes complexes", error.Message, StringComparison.Ordinal);
        Assert.Equal(existing, File.ReadAllText(path));
    }

    [Fact]
    public void RejectsLinksAndUnrecognizedOrInexactVersions()
    {
        var project = CreateProject();
        var target = Path.Combine(project, "target-version");
        File.WriteAllText(target, "22.11.0" + Environment.NewLine);
        File.CreateSymbolicLink(Path.Combine(project, ".nvmrc"), target);

        Assert.Throws<IOException>(() => service.Plan(project, RuntimeManager.Fnm, "22.11.0"));
        Assert.Throws<ArgumentException>(() => service.Plan(project, RuntimeManager.Fnm, "latest"));
        Assert.Throws<ArgumentException>(() => service.Plan(project, RuntimeManager.Rustup, "stable"));
        Assert.Throws<ArgumentException>(() => service.Plan(project, RuntimeManager.Uv, "3.13"));
    }

    [Fact]
    public void RejectsHardLinkedAndOversizedPinFiles()
    {
        var project = CreateProject();
        var path = Path.Combine(project, ".nvmrc");
        var hardLink = Path.Combine(project, ".node-version");
        File.WriteAllText(path, "22.11.0" + Environment.NewLine);
        CreateHardLink(hardLink, path);

        Assert.Throws<IOException>(() => service.Plan(project, RuntimeManager.Fnm, "20.1.0"));

        File.Delete(hardLink);
        File.WriteAllText(path, new string('x', 64 * 1024 + 1));
        Assert.Throws<IOException>(() => service.Plan(project, RuntimeManager.Fnm, "20.1.0"));
    }

    [Theory]
    [InlineData(DriveType.Network)]
    [InlineData(DriveType.Unknown)]
    [InlineData(DriveType.NoRootDirectory)]
    public void RejectsNetworkOrUnverifiableWindowsDriveTypes(DriveType driveType) =>
        Assert.Throws<ArgumentException>(() => RuntimePinService.EnsureLocalDriveType(driveType));

    private string CreateProject()
    {
        var project = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(project);
        return project;
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void CreateHardLink(string linkPath, string existingPath)
    {
        var succeeded = OperatingSystem.IsWindows()
            ? CreateHardLinkWindows(linkPath, existingPath, IntPtr.Zero)
            : CreateHardLinkUnix(existingPath, linkPath) == 0;
        Assert.True(succeeded, "The test filesystem must support hard links.");
    }

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int CreateHardLinkUnix(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string existingPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string linkPath);

    [DllImport("kernel32.dll", EntryPoint = "CreateHardLinkW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkWindows(string linkPath, string existingPath, IntPtr security);
}

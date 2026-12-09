using System.Diagnostics;
using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class NpmWorkspaceIsolationTests
{
    [Fact]
    public async Task DeclaredNpmInstallDoesNotWriteTheParentWorkspaceLockfile()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"npm-isolation-{Guid.NewGuid():N}");
        var child = Path.Combine(root, "child");
        var dependency = Path.Combine(root, "dependency");
        Directory.CreateDirectory(child);
        Directory.CreateDirectory(dependency);
        try
        {
            const string parentManifest = """{"name":"frameforge-parent-test","private":true,"workspaces":["child"]}""";
            await File.WriteAllTextAsync(Path.Combine(root, "package.json"), parentManifest);
            await File.WriteAllTextAsync(Path.Combine(child, "package.json"),
                """{"name":"frameforge-child-test","version":"1.0.0","private":true}""");
            await File.WriteAllTextAsync(Path.Combine(dependency, "package.json"),
                """{"name":"frameforge-offline-check","version":"1.0.0","private":true}""");
            var declared = RecipePackageManagerCommandBuilder.Build(
                new AddPackageReferenceRecipeStep(RecipePackageManager.Npm, "frameforge-offline-check", "1.0.0"), "Demo");
            var resolved = ProcessCommandResolver.Resolve(declared.Executable, declared.Arguments);
            var startInfo = new ProcessStartInfo(resolved.Executable)
            {
                WorkingDirectory = child,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in resolved.Arguments.Take(resolved.Arguments.Count - 1))
            {
                startInfo.ArgumentList.Add(argument);
            }
            // Replace only the test dependency with a local fixture to keep this regression test offline.
            startInfo.ArgumentList.Add("frameforge-offline-check@file:../dependency");
            startInfo.Environment["NPM_CONFIG_OFFLINE"] = "true";
            startInfo.Environment["NPM_CONFIG_CACHE"] = Path.Combine(root, "cache");
            startInfo.Environment["NPM_CONFIG_USERCONFIG"] = Path.Combine(root, "empty.npmrc");
            startInfo.Environment["NPM_CONFIG_UPDATE_NOTIFIER"] = "false";
            using var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Impossible de lancer npm pour le test de confinement.");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                throw;
            }
            Assert.True(process.ExitCode == 0, await output + await error);
            Assert.Equal(parentManifest, await File.ReadAllTextAsync(Path.Combine(root, "package.json")));
            Assert.False(File.Exists(Path.Combine(root, "package-lock.json")));
            Assert.True(File.Exists(Path.Combine(child, "package-lock.json")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

using System.Runtime.CompilerServices;

namespace FrameForge.TestSupport;

/// <summary>
/// Redirige FRAMEFORGE_DATA_DIR vers un dossier temporaire pour tout l'assembly de test, afin que ni les
/// services ni les processus enfants (CLI, serveur) n'écrivent dans les données réelles de l'utilisateur.
/// </summary>
internal static class TestDataIsolation
{
    internal const string Variable = "FRAMEFORGE_DATA_DIR";

    [ModuleInitializer]
    internal static void Initialize()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
        {
            var directory = Path.Combine(Path.GetTempPath(), $"frameforge-tests-data-{Environment.ProcessId}");
            Directory.CreateDirectory(directory);
            Environment.SetEnvironmentVariable(Variable, directory);
        }
    }
}

using Microsoft.Data.Sqlite;

namespace FrameForge.Infrastructure.Tests;

internal static class TestCleanup
{
    // Sous Windows, les objets Git sont en lecture seule et SQLite garde ses fichiers ouverts
    // tant que le pool de connexions n'est pas vidé.
    public static void DeleteDirectory(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        SqliteConnection.ClearAllPools();
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        // Windows peut garder un verrou quelques instants après la fermeture des fenêtres ou connexions.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (IOException) when (attempt < 8)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Thread.Sleep(250 * attempt);
            }
        }
    }
}

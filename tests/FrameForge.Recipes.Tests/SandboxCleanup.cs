namespace FrameForge.Recipes.Tests;

internal static class SandboxCleanup
{
    // Nettoyage au mieux : sous Windows, des fichiers générés ou des dossiers système (ex. Content.IE5)
    // peuvent rester verrouillés ; un échec de suppression ne doit pas invalider la validation de la recette.
    public static void DeleteBestEffort(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true
        };
        foreach (var file in Directory.EnumerateFiles(path, "*", options))
        {
            try
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(300 * attempt);
            }
        }
    }
}

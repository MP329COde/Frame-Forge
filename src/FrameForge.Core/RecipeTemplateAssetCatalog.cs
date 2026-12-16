using System.Text;

namespace FrameForge.Core;

public static class RecipeTemplateAssetCatalog
{
    private const string ResourcePrefix = "FrameForge.Core.catalog.recipe-templates.";
    private const int MaximumTemplateBytes = 1_048_576;

    public static string ReadEmbedded(string recipeId, string templateId, string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipeId);
        ArgumentException.ThrowIfNullOrWhiteSpace(templateId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        var expectedName = $"{ResourcePrefix}{recipeId}/{templateId}/{sourcePath}";
        var assembly = typeof(RecipeTemplateAssetCatalog).Assembly;
        var resourceNames = assembly.GetManifestResourceNames()
            .Where(name => string.Equals(
                name.Replace('\\', '/'),
                expectedName,
                StringComparison.Ordinal))
            .ToArray();
        if (resourceNames.Length != 1)
        {
            throw new InvalidOperationException(
                $"La ressource de gabarit « {recipeId}/{templateId}/{sourcePath} » est absente ou ambiguë.");
        }

        using var stream = assembly.GetManifestResourceStream(resourceNames[0])
            ?? throw new InvalidOperationException(
                $"La ressource de gabarit « {recipeId}/{templateId}/{sourcePath} » est introuvable.");
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > MaximumTemplateBytes)
            {
                throw new InvalidOperationException(
                    $"Le gabarit « {recipeId}/{templateId}/{sourcePath} » dépasse la taille maximale autorisée.");
            }

            buffer.Write(chunk, 0, read);
        }

        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(buffer.ToArray());
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidOperationException(
                $"Le gabarit « {recipeId}/{templateId}/{sourcePath} » n'est pas un fichier UTF-8 valide.",
                exception);
        }
    }
}

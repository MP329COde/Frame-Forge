namespace FrameForge.Desktop.Design;

/// <summary>Glyphe de marque 24×24 (Simple Icons, voir design/brand-icons/NOTICE.md).</summary>
internal sealed record BrandIcon(string Title, string Hex, string PathData);

internal static partial class BrandIconData
{
    internal static BrandIcon? Find(string? key) =>
        key is not null && Icons.TryGetValue(key, out var icon) ? icon : null;

    /// <summary>Clé d'icône d'un outil local à partir du nom affiché par le diagnostic.</summary>
    internal static string? ToolKey(string? displayName) => displayName switch
    {
        ".NET SDK 10" or "Modèle Avalonia" => "tool-dotnet",
        "Node.js" => "tool-node",
        "npm" => "tool-npm",
        "Yarn" => "tool-yarn",
        "pnpm" => "tool-pnpm",
        "Corepack" => "tool-corepack",
        "Bun" => "tool-bun",
        "Deno" => "tool-deno",
        "Homebrew" => "tool-homebrew",
        "pip" => "tool-pip",
        "Python" => "tool-python",
        "Git" => "tool-git",
        "Docker" => "tool-docker",
        "Podman" => "tool-podman",
        "Go" => "tool-go",
        "Java" => "tool-java",
        "Composer" => "tool-composer",
        "fnm" => "tool-fnm",
        "nvm" => "tool-node",
        "uv" => "tool-uv",
        "rustup" => "tool-rustup",
        "Cargo" => "tool-cargo",
        "PHP" => "tool-php",
        "Ruby" => "tool-ruby",
        _ => null
    };
}

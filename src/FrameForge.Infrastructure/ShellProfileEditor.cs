using System.Security.Cryptography;
using System.Text;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record ShellProfilePreview(
    string ProfilePath,
    bool ProfileExists,
    bool AlreadyPresent,
    string AddedText,
    string DiffText,
    string CurrentSha256,
    string BackupPath);

public sealed record ShellProfileEditResult(bool Changed, string Message, string? BackupPath);

/// <summary>
/// Ajoute un bloc délimité à la fin d'un profil shell, uniquement après acceptation explicite : aperçu du diff exact,
/// sauvegarde horodatée sans écrasement, refus si le fichier a changé depuis l'aperçu ou s'il s'agit d'un lien symbolique.
/// </summary>
public static class ShellProfileEditor
{
    public static string? DetectProfilePath(string? shellPath, string homeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(homeDirectory);
        var shell = Path.GetFileName(shellPath ?? string.Empty);
        return shell switch
        {
            "zsh" => Path.Combine(homeDirectory, ".zshrc"),
            "bash" => OperatingSystem.IsMacOS()
                ? Path.Combine(homeDirectory, ".bash_profile")
                : Path.Combine(homeDirectory, ".bashrc"),
            _ => null
        };
    }

    public static ShellProfilePreview Preview(string profilePath, string toolId, ToolchainProfileBlock block, DateTimeOffset? now = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolId);
        ArgumentNullException.ThrowIfNull(block);
        if (!Path.IsPathFullyQualified(profilePath))
        {
            throw new ArgumentException("Le profil doit être un chemin absolu.", nameof(profilePath));
        }

        var info = new FileInfo(profilePath);
        if (info.LinkTarget is not null || (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint)))
        {
            throw new InvalidOperationException("Le profil est un lien symbolique : modification refusée.");
        }

        var existing = info.Exists ? File.ReadAllText(profilePath, Encoding.UTF8) : string.Empty;
        var begin = BeginMarker(toolId);
        var already = existing.Contains(begin, StringComparison.Ordinal);
        var added = BuildBlock(toolId, block, existing);
        var diff = string.Join('\n', added.TrimEnd('\n').Split('\n').Select(line => "+ " + line));
        var stamp = (now ?? DateTimeOffset.Now).ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture);
        return new ShellProfilePreview(
            profilePath,
            info.Exists,
            already,
            added,
            $"--- {profilePath}\n+++ {profilePath}\n@@ ajout en fin de fichier @@\n{diff}".TrimEnd(),
            Sha(existing),
            $"{profilePath}.frameforge-backup-{stamp}");
    }

    public static ShellProfileEditResult Apply(ShellProfilePreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (preview.AlreadyPresent)
        {
            return new ShellProfileEditResult(false, "Le bloc FrameForge est déjà présent dans ce profil : rien n'a été modifié.", null);
        }

        var info = new FileInfo(preview.ProfilePath);
        if (info.LinkTarget is not null)
        {
            throw new InvalidOperationException("Le profil est un lien symbolique : modification refusée.");
        }

        var existing = info.Exists ? File.ReadAllText(preview.ProfilePath, Encoding.UTF8) : string.Empty;
        if (!string.Equals(Sha(existing), preview.CurrentSha256, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Le profil a changé depuis l'aperçu : relancez l'aperçu avant d'accepter.");
        }

        string? backup = null;
        if (info.Exists)
        {
            using (var source = new FileStream(preview.ProfilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var target = new FileStream(preview.BackupPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                source.CopyTo(target);
            }

            backup = preview.BackupPath;
        }

        var temporary = preview.ProfilePath + ".frameforge-tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, existing + preview.AddedText, new UTF8Encoding(false));
            if (info.Exists && !OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(preview.ProfilePath));
            }

            File.Move(temporary, preview.ProfilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        return new ShellProfileEditResult(true, $"Profil mis à jour : {preview.ProfilePath}.", backup);
    }

    internal static string BeginMarker(string toolId) => $"# >>> FrameForge : {toolId} >>>";

    private static string BuildBlock(string toolId, ToolchainProfileBlock block, string existing)
    {
        var builder = new StringBuilder();
        if (existing.Length > 0 && !existing.EndsWith('\n'))
        {
            builder.Append('\n');
        }

        builder.Append('\n').Append(BeginMarker(toolId)).Append('\n');
        foreach (var line in block.Lines)
        {
            builder.Append(line).Append('\n');
        }

        builder.Append($"# <<< FrameForge : {toolId} <<<").Append('\n');
        return builder.ToString();
    }

    private static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

using System.Text;
using System.Text.Json;

namespace FrameForge.Infrastructure;

/// <summary>Choix locaux de l'assistant : outils ignorés (refusés) et fin du premier lancement. Aucune donnée n'est envoyée.</summary>
public sealed record ToolSetupChoices(bool WizardCompleted, IReadOnlySet<string> SkippedToolIds)
{
    public static ToolSetupChoices Empty { get; } = new(false, new HashSet<string>(StringComparer.Ordinal));
}

public sealed class ToolSetupChoiceStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string filePath;

    public ToolSetupChoiceStore(string? filePath = null)
    {
        this.filePath = Path.GetFullPath(filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FrameForge", "setup-choices.json"));
    }

    public ToolSetupChoices Load()
    {
        if (!File.Exists(filePath))
        {
            return ToolSetupChoices.Empty;
        }

        try
        {
            var info = new FileInfo(filePath);
            if (info.Length > 64 * 1024 || info.LinkTarget is not null)
            {
                return ToolSetupChoices.Empty;
            }

            var raw = JsonSerializer.Deserialize<Raw>(File.ReadAllText(filePath, Encoding.UTF8), Options);
            var skipped = (raw?.SkippedToolIds ?? [])
                .Where(id => id is { Length: > 0 and <= 64 } && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
                .ToHashSet(StringComparer.Ordinal);
            return new ToolSetupChoices(raw?.WizardCompleted == true, skipped);
        }
        catch (JsonException)
        {
            return ToolSetupChoices.Empty;
        }
    }

    public ToolSetupChoices Skip(string toolId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(toolId);
        var current = Load();
        return Save(current with { SkippedToolIds = new HashSet<string>(current.SkippedToolIds, StringComparer.Ordinal) { toolId } });
    }

    public ToolSetupChoices Unskip(string toolId)
    {
        var current = Load();
        var next = new HashSet<string>(current.SkippedToolIds, StringComparer.Ordinal);
        next.Remove(toolId);
        return Save(current with { SkippedToolIds = next });
    }

    public ToolSetupChoices MarkWizardCompleted() => Save(Load() with { WizardCompleted = true });

    /// <summary>Efface tous les refus et rejoue l'assistant au prochain lancement.</summary>
    public ToolSetupChoices Reset()
    {
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }

        return ToolSetupChoices.Empty;
    }

    private ToolSetupChoices Save(ToolSetupChoices choices)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        var temporary = filePath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(
                new Raw { WizardCompleted = choices.WizardCompleted, SkippedToolIds = choices.SkippedToolIds.Order(StringComparer.Ordinal).ToList() }, Options),
                new UTF8Encoding(false));
            File.Move(temporary, filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        return choices;
    }

    private sealed class Raw
    {
        public bool WizardCompleted { get; set; }

        public List<string>? SkippedToolIds { get; set; }
    }
}

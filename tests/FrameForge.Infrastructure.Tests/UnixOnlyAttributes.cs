namespace FrameForge.Infrastructure.Tests;

/// <summary>Test réservé aux systèmes Unix ; ignoré avec un motif explicite sous Windows.</summary>
public sealed class UnixOnlyFactAttribute : FactAttribute
{
    public UnixOnlyFactAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Logique XDG/LaunchAgent à chemins POSIX ; la variante Windows (registre) est testée séparément.";
        }
    }
}

/// <summary>Théorie réservée aux systèmes Unix ; ignorée avec un motif explicite sous Windows.</summary>
public sealed class UnixOnlyTheoryAttribute : TheoryAttribute
{
    public UnixOnlyTheoryAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Logique XDG/LaunchAgent à chemins POSIX ; la variante Windows (registre) est testée séparément.";
        }
    }
}

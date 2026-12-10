namespace FrameForge.Core;

public static class ProjectNameValidator
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "AUX",
        "CON",
        "NUL",
        "PRN",
        "COM1",
        "COM2",
        "COM3",
        "COM4",
        "COM5",
        "COM6",
        "COM7",
        "COM8",
        "COM9",
        "LPT1",
        "LPT2",
        "LPT3",
        "LPT4",
        "LPT5",
        "LPT6",
        "LPT7",
        "LPT8",
        "LPT9"
    };

    public static string? GetValidationError(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Le nom du projet est obligatoire.";
        }

        if (name.Length > 64)
        {
            return "Le nom du projet ne peut pas dépasser 64 caractères.";
        }

        if (name[0] is not (>= 'A' and <= 'Z') and not (>= 'a' and <= 'z'))
        {
            return "Le nom du projet doit commencer par une lettre.";
        }

        if (name.Any(character =>
                character is not (>= 'A' and <= 'Z')
                    and not (>= 'a' and <= 'z')
                    and not (>= '0' and <= '9')
                    and not '.' and not '_' and not '-'))
        {
            return "Le nom du projet ne peut contenir que des lettres ASCII, des chiffres, des points, des tirets et des traits de soulignement.";
        }

        if (name[^1] == '.')
        {
            return "Le nom du projet ne peut pas se terminer par un point.";
        }

        var deviceName = name.Split('.')[0];
        if (ReservedNames.Contains(deviceName))
        {
            return "Ce nom est réservé par certains systèmes d'exploitation.";
        }

        return null;
    }
}

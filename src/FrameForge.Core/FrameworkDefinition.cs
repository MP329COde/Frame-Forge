namespace FrameForge.Core;

public sealed class FrameworkDefinition
{
    private FrameworkDefinition(
        string id,
        string name,
        string language,
        string category,
        string description,
        IReadOnlyList<string> useCases,
        IReadOnlyList<string> strengths,
        IReadOnlyList<string> limitations,
        Uri documentationUri,
        FrameworkCommand officialCommand,
        FrameworkSupportLevel supportLevel)
    {
        Id = id;
        Name = name;
        Language = language;
        Category = category;
        Description = description;
        UseCases = useCases;
        Strengths = strengths;
        Limitations = limitations;
        DocumentationUri = documentationUri;
        OfficialCommand = officialCommand;
        SupportLevel = supportLevel;
    }

    public string Id { get; }

    public string Name { get; }

    public string Language { get; }

    public string Category { get; }

    public string Description { get; }

    public IReadOnlyList<string> UseCases { get; }

    public IReadOnlyList<string> Strengths { get; }

    public IReadOnlyList<string> Limitations { get; }

    public Uri DocumentationUri { get; }

    public FrameworkCommand OfficialCommand { get; }

    public FrameworkSupportLevel SupportLevel { get; }

    public static FrameworkDefinition Create(
        string id,
        string name,
        string language,
        string category,
        string description,
        IEnumerable<string> useCases,
        IEnumerable<string> strengths,
        IEnumerable<string> limitations,
        Uri documentationUri,
        FrameworkCommand officialCommand,
        FrameworkSupportLevel supportLevel = FrameworkSupportLevel.Reference)
    {
        ValidateId(id);
        ValidateRequiredText(name, nameof(name));
        ValidateRequiredText(language, nameof(language));
        ValidateRequiredText(category, nameof(category));
        ValidateRequiredText(description, nameof(description));

        ArgumentNullException.ThrowIfNull(documentationUri);
        if (!documentationUri.IsAbsoluteUri || documentationUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("La documentation officielle doit utiliser une URL HTTPS absolue.", nameof(documentationUri));
        }

        ArgumentNullException.ThrowIfNull(officialCommand);
        if (!Enum.IsDefined(supportLevel))
        {
            throw new ArgumentOutOfRangeException(nameof(supportLevel));
        }

        return new FrameworkDefinition(
            id,
            name,
            language,
            category,
            description,
            CopyRequiredText(useCases, nameof(useCases)),
            CopyRequiredText(strengths, nameof(strengths)),
            CopyRequiredText(limitations, nameof(limitations)),
            documentationUri,
            officialCommand,
            supportLevel);
    }

    private static void ValidateId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        if (id[0] == '-' || id[^1] == '-' ||
            id.Any(character =>
                !(character is >= 'a' and <= 'z' || char.IsAsciiDigit(character) || character == '-')))
        {
            throw new ArgumentException("L'identifiant doit être un slug ASCII en minuscules.", nameof(id));
        }

        var previousWasHyphen = false;
        foreach (var character in id)
        {
            if (character == '-' && previousWasHyphen)
            {
                throw new ArgumentException("L'identifiant ne peut pas contenir de tirets consécutifs.", nameof(id));
            }

            previousWasHyphen = character == '-';
        }
    }

    private static IReadOnlyList<string> CopyRequiredText(IEnumerable<string> values, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(values, parameterName);

        var copy = values.ToArray();
        if (copy.Length == 0 || copy.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("La liste doit contenir au moins une valeur non vide.", parameterName);
        }

        return Array.AsReadOnly(copy);
    }

    private static void ValidateRequiredText(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
    }
}

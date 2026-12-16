namespace FrameForge.Infrastructure;

public static class SensitiveOutputRedactor
{
    private const string RedactionMarker = "[masqué]";

    public static string Redact(string output, IEnumerable<string> sensitiveValues)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(sensitiveValues);

        var valuesToRedact = sensitiveValues
            .Where(value => !string.IsNullOrEmpty(value))
            .SelectMany(value => value.Split(
                ['\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries))
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(value => value.Length);

        foreach (var value in valuesToRedact)
        {
            output = output.Replace(value, RedactionMarker, StringComparison.Ordinal);
        }

        return output;
    }
}

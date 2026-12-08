namespace FrameForge.Core;

public sealed class FrameworkCommand
{
    private FrameworkCommand(string executable, IReadOnlyList<string> arguments)
    {
        Executable = executable;
        Arguments = arguments;
    }

    public string Executable { get; }

    public IReadOnlyList<string> Arguments { get; }

    public static FrameworkCommand Create(string executable, IEnumerable<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentNullException.ThrowIfNull(arguments);

        if (!char.IsAsciiLetterOrDigit(executable[0]) ||
            executable.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '_' and not '-'))
        {
            throw new ArgumentException("L'exécutable doit être un nom simple, sans chemin.", nameof(executable));
        }

        var argumentList = arguments.ToArray();
        if (argumentList.Any(argument => argument is null))
        {
            throw new ArgumentException("Les arguments ne peuvent pas être nuls.", nameof(arguments));
        }

        return new FrameworkCommand(executable, Array.AsReadOnly(argumentList));
    }
}

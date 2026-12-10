using System.Text;
using System.Text.RegularExpressions;
using Tomlyn;
using Tomlyn.Model;

namespace FrameForge.Infrastructure;

public enum PythonAnalysisStatus { Success, Missing, Ambiguous, Invalid, Unsupported, Unavailable }
public enum PythonDependencyType { Dependency, OptionalDependency }
public enum PythonLockStatus { Missing, Available }
public enum PythonResolutionStatus { Missing, Resolved, Unsupported }

public sealed record PythonResolvedVersion(string Version, string Target, string SourceFile);

public sealed record PythonPackageDependency(
    string Name,
    string DeclaredRequirement,
    PythonDependencyType Type,
    string? Extra,
    string DeclarationFile,
    int? LineNumber,
    PythonResolutionStatus ResolutionStatus,
    PythonResolvedVersion? ResolvedVersion);

public sealed record PythonAnalysisResult(
    PythonAnalysisStatus Status,
    string? ManifestFile,
    PythonLockStatus? LockStatus,
    IReadOnlyList<PythonPackageDependency> Dependencies,
    IReadOnlyList<string> Notices);

public static partial class LocalPythonDependencyAnalyzer
{
    private const int ManifestLimit = 1_048_576;
    private const int LockLimit = 8_388_608;
    private const int ItemLimit = 10_000;
    private const int LineLimit = 10_000;
    private const int MaximumLineLength = 4096;

    public static PythonAnalysisResult Analyze(string projectPath)
    {
        try
        {
            Require(!string.IsNullOrWhiteSpace(projectPath) && Path.IsPathFullyQualified(projectPath)
                && !projectPath.StartsWith(@"\\", StringComparison.Ordinal)
                && !projectPath.StartsWith("//", StringComparison.Ordinal));
            var path = Path.GetFullPath(projectPath);
            if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            {
                throw new AnalysisException(PythonAnalysisStatus.Unavailable);
            }

            CheckAncestors(path);
            string manifest;
            if (Directory.Exists(path))
            {
                var candidates = new[] { Path.Combine(path, "requirements.txt"), Path.Combine(path, "pyproject.toml") }
                    .Where(Exists).ToArray();
                if (candidates.Length != 1)
                {
                    throw new AnalysisException(candidates.Length == 0
                        ? PythonAnalysisStatus.Missing
                        : PythonAnalysisStatus.Ambiguous);
                }

                manifest = candidates[0];
            }
            else
            {
                if (!Exists(path))
                {
                    throw new AnalysisException(PythonAnalysisStatus.Missing);
                }

                var fileName = Path.GetFileName(path);
                if (fileName is not ("requirements.txt" or "pyproject.toml"))
                {
                    throw new AnalysisException(PythonAnalysisStatus.Unsupported);
                }

                manifest = path;
            }

            var dependencies = Path.GetFileName(manifest) == "requirements.txt"
                ? ReadRequirements(manifest)
                : ReadPyproject(manifest);
            RejectDuplicates(dependencies);

            var lockPath = Path.Combine(Path.GetDirectoryName(manifest)!, "uv.lock");
            var lockStatus = PythonLockStatus.Missing;
            if (Exists(lockPath))
            {
                lockStatus = PythonLockStatus.Available;
                var resolutions = ReadUvLock(lockPath, dependencies);
                dependencies = dependencies.Select(dependency =>
                    resolutions.TryGetValue(NormalizeName(dependency.Name), out var resolution)
                        ? dependency with { ResolutionStatus = resolution.Status, ResolvedVersion = resolution.Version }
                        : dependency).ToList();
            }

            return new(PythonAnalysisStatus.Success, manifest, lockStatus, dependencies,
            [
                "Inventaire déclaratif local uniquement ; aucun interpréteur ni gestionnaire de paquets exécuté.",
                "Les résolutions locales peuvent être périmées ; aucune recherche de version récente ou d’alerte de sécurité.",
                "Les inclusions, sources directes et métadonnées dynamiques ne sont pas suivies ni évaluées."
            ]);
        }
        catch (AnalysisException exception)
        {
            return Failure(exception.Status);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Security.SecurityException)
        {
            return Failure(PythonAnalysisStatus.Unavailable);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException
            or DecoderFallbackException)
        {
            return Failure(PythonAnalysisStatus.Invalid);
        }
        catch (Exception exception) when (exception is TomlException or InvalidDataException)
        {
            return Failure(PythonAnalysisStatus.Invalid);
        }
    }

    private static List<PythonPackageDependency> ReadRequirements(string path)
    {
        var text = ReadText(path, ManifestLimit);
        var lines = text.Split('\n');
        Require(lines.Length <= LineLimit);
        var dependencies = new List<PythonPackageDependency>();
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r').Trim();
            Require(line.Length <= MaximumLineLength);
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            Require(!line.EndsWith('\\'), PythonAnalysisStatus.Unsupported);
            Require(!line.StartsWith('-') && !line.StartsWith("--", StringComparison.Ordinal),
                PythonAnalysisStatus.Unsupported);
            var comment = line.IndexOf(" #", StringComparison.Ordinal);
            if (comment >= 0)
            {
                line = line[..comment].TrimEnd();
            }

            var match = RequirementPattern().Match(line);
            Require(match.Success, IsUnsupportedSource(line)
                ? PythonAnalysisStatus.Unsupported
                : PythonAnalysisStatus.Invalid);
            var name = match.Groups["name"].Value;
            Require(IsValidName(name));
            var extras = match.Groups["extras"].Success ? match.Groups["extras"].Value : null;
            if (extras is not null)
            {
                var names = extras.Split(',');
                Require(names.Length > 0 && names.All(IsValidName));
                Require(names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Length);
            }

            var specifier = match.Groups["specifier"].Value.Trim();
            Require(IsValidSpecifier(specifier));
            var marker = match.Groups["marker"].Value.Trim();
            Require(marker.Length <= 1024 && (marker.Length == 0 || IsValidMarker(marker)));
            var normalized = name + (extras is null ? "" : $"[{string.Join(',', extras.Split(',').Select(value => value.Trim()))}]")
                + specifier + (marker.Length == 0 ? "" : $"; {marker}");
            dependencies.Add(new(name, normalized, PythonDependencyType.Dependency, null, path, index + 1,
                PythonResolutionStatus.Missing, null));
            Require(dependencies.Count <= ItemLimit);
        }

        return dependencies;
    }

    private static List<PythonPackageDependency> ReadPyproject(string path)
    {
        var text = ReadText(path, ManifestLimit);
        Require(ValidateTomlDepth(text));
        var root = TomlSerializer.Deserialize<TomlTable>(text)
            ?? throw new AnalysisException(PythonAnalysisStatus.Invalid);
        var itemCount = 0;
        ValidateTomlItems(root, ref itemCount);
        var dependencies = new List<PythonPackageDependency>();
        if (!root.TryGetValue("project", out var projectValue))
        {
            throw new AnalysisException(PythonAnalysisStatus.Unsupported);
        }

        Require(projectValue is TomlTable);
        var project = (TomlTable)projectValue!;
        if (project.TryGetValue("dynamic", out var dynamicValue))
        {
            Require(dynamicValue is TomlArray, PythonAnalysisStatus.Invalid);
            var dynamicFields = (TomlArray)dynamicValue!;
            Require(dynamicFields.Count <= ItemLimit);
            Require(dynamicFields.All(value => value is string), PythonAnalysisStatus.Invalid);
            Require(dynamicFields.Count == 0, PythonAnalysisStatus.Unsupported);
        }

        if (project.TryGetValue("dependencies", out var requiredValue))
        {
            AddPyprojectRequirements(requiredValue, dependencies, path, PythonDependencyType.Dependency, null);
        }

        if (project.TryGetValue("optional-dependencies", out var optionalValue))
        {
            Require(optionalValue is TomlTable);
            var optional = (TomlTable)optionalValue!;
            Require(optional.Count <= ItemLimit);
            foreach (var (extra, value) in optional)
            {
                Require(IsValidName(extra));
                AddPyprojectRequirements(value, dependencies, path, PythonDependencyType.OptionalDependency, extra);
            }
        }

        return dependencies;
    }

    private static void AddPyprojectRequirements(object? value, List<PythonPackageDependency> dependencies,
        string path, PythonDependencyType type, string? extra)
    {
        Require(value is TomlArray);
        var requirements = (TomlArray)value!;
        Require(requirements.Count <= ItemLimit && dependencies.Count + requirements.Count <= ItemLimit);
        foreach (var requirement in requirements)
        {
            Require(requirement is string, PythonAnalysisStatus.Invalid);
            var declaration = ((string)requirement!).Trim();
            Require(declaration.Length is > 0 and <= MaximumLineLength);
            var match = RequirementPattern().Match(declaration);
            Require(match.Success, IsUnsupportedSource(declaration)
                ? PythonAnalysisStatus.Unsupported
                : PythonAnalysisStatus.Invalid);
            var name = match.Groups["name"].Value;
            Require(IsValidName(name));
            var extras = match.Groups["extras"].Success ? match.Groups["extras"].Value : null;
            if (extras is not null)
            {
                var names = extras.Split(',');
                Require(names.All(IsValidName) && names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Length);
            }

            Require(IsValidSpecifier(match.Groups["specifier"].Value.Trim()));
            var marker = match.Groups["marker"].Value.Trim();
            Require(marker.Length <= 1024 && (marker.Length == 0 || IsValidMarker(marker)));
            dependencies.Add(new(name, declaration, type, extra, path, null, PythonResolutionStatus.Missing, null));
        }
    }

    private static Dictionary<string, (PythonResolutionStatus Status, PythonResolvedVersion? Version)> ReadUvLock(
        string path, IReadOnlyList<PythonPackageDependency> dependencies)
    {
        var text = ReadText(path, LockLimit);
        Require(ValidateTomlDepth(text));
        var root = TomlSerializer.Deserialize<TomlTable>(text)
            ?? throw new AnalysisException(PythonAnalysisStatus.Invalid);
        var itemCount = 0;
        ValidateTomlItems(root, ref itemCount);
        Require(root.TryGetValue("version", out var version) && IsInteger(version, 1),
            PythonAnalysisStatus.Unsupported);
        Require(root.TryGetValue("revision", out var revision) && IsSupportedRevision(revision),
            PythonAnalysisStatus.Unsupported);
        Require(root.TryGetValue("package", out var packagesValue) && packagesValue is TomlTableArray);
        var packages = (TomlTableArray)packagesValue!;
        Require(packages.Count <= ItemLimit);
        var indexed = new Dictionary<string, List<(string Version, bool Registry)>>(StringComparer.Ordinal);
        var seenEntries = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in packages)
        {
            Require(item is TomlTable);
            var package = (TomlTable)item!;
            Require(package.TryGetValue("name", out var nameValue) && nameValue is string
                && IsValidName((string)nameValue!));
            Require(package.TryGetValue("version", out var packageVersion) && packageVersion is string
                && IsResolvedVersion((string)packageVersion!));
            var name = (string)nameValue!;
            var normalized = NormalizeName(name);
            var versionText = (string)packageVersion!;
            Require(package.TryGetValue("source", out var sourceValue) && IsSupportedSourceShape(sourceValue));
            var sourceIsRegistry = IsRegistrySource(sourceValue);
            Require(seenEntries.Add(normalized + "\0" + versionText + "\0" + sourceIsRegistry),
                PythonAnalysisStatus.Ambiguous);
            if (!indexed.TryGetValue(normalized, out var versions))
            {
                versions = [];
                indexed.Add(normalized, versions);
            }

            versions.Add((versionText, sourceIsRegistry));
        }

        var result = new Dictionary<string, (PythonResolutionStatus, PythonResolvedVersion?)>(StringComparer.Ordinal);
        foreach (var name in dependencies.Select(dependency => NormalizeName(dependency.Name)).Distinct(StringComparer.Ordinal))
        {
            if (!indexed.TryGetValue(name, out var matches))
            {
                continue;
            }

            if (matches.Count == 1 && matches[0].Registry)
            {
                result.Add(name, (PythonResolutionStatus.Resolved,
                    new PythonResolvedVersion(matches[0].Version, "uv.lock package", path)));
            }
            else
            {
                result.Add(name, (PythonResolutionStatus.Unsupported, null));
            }
        }

        return result;
    }

    private static bool IsRegistrySource(object? value)
    {
        if (value is not TomlTable source || source.Count != 1
            || !source.TryGetValue("registry", out var registry) || registry is not string uri)
        {
            return false;
        }

        return Uri.TryCreate(uri, UriKind.Absolute, out var parsed)
            && parsed.Scheme == Uri.UriSchemeHttps && parsed.Host.Length > 0;
    }

    private static bool IsSupportedSourceShape(object? value)
    {
        if (value is not TomlTable source || source.Count is < 1 or > 8)
        {
            return false;
        }

        var supportedKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "registry", "git", "url", "path", "editable", "virtual", "directory", "archive", "rev",
            "tag", "branch", "subdirectory"
        };
        return source.All(pair => supportedKeys.Contains(pair.Key) && pair.Value is string);
    }

    private static bool IsInteger(object? value, long expected) =>
        value is long longValue && longValue == expected || value is int intValue && intValue == expected;

    private static bool IsSupportedRevision(object? value) =>
        value is long longValue && longValue is >= 1 and <= 3
        || value is int intValue && intValue is >= 1 and <= 3;

    private static void ValidateTomlItems(object? value, ref int count)
    {
        Require(++count <= ItemLimit);
        if (value is TomlTable table)
        {
            foreach (var pair in table)
            {
                ValidateTomlItems(pair.Value, ref count);
            }
        }
        else if (value is TomlArray array)
        {
            foreach (var item in array)
            {
                ValidateTomlItems(item, ref count);
            }
        }
        else if (value is TomlTableArray tableArray)
        {
            foreach (var item in tableArray)
            {
                ValidateTomlItems(item, ref count);
            }
        }
    }

    private static bool IsUnsupportedSource(string value) =>
        value.StartsWith("-e", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("--", StringComparison.Ordinal)
        || value.Contains("://", StringComparison.Ordinal)
        || value.Contains("git+", StringComparison.OrdinalIgnoreCase)
        || value.Contains("hg+", StringComparison.OrdinalIgnoreCase)
        || value.Contains("svn+", StringComparison.OrdinalIgnoreCase)
        || value.Contains("bzr+", StringComparison.OrdinalIgnoreCase)
        || value.Contains(" @ ", StringComparison.Ordinal)
        || value.StartsWith("file:", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidName(string value) =>
        value.Length is > 0 and <= 200 && char.IsAsciiLetterOrDigit(value[0])
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    private static bool IsValidSpecifier(string value)
    {
        if (value.Length == 0)
        {
            return true;
        }

        foreach (var part in value.Split(','))
        {
            var match = SpecifierPattern().Match(part.Trim());
            if (!match.Success)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidMarker(string value)
    {
        var tokens = new List<string>();
        for (var index = 0; index < value.Length;)
        {
            if (char.IsWhiteSpace(value[index]))
            {
                index++;
                continue;
            }

            var start = index;
            if (value[index] is '\'' or '"')
            {
                var quote = value[index++];
                var escaped = false;
                while (index < value.Length)
                {
                    var character = value[index++];
                    if (escaped)
                    {
                        escaped = false;
                    }
                    else if (character == '\\')
                    {
                        escaped = true;
                    }
                    else if (character == quote)
                    {
                        break;
                    }
                }

                if (value[index - 1] != quote || escaped)
                {
                    return false;
                }

                tokens.Add(value[start..index]);
            }
            else if (value[index] is '(' or ')')
            {
                tokens.Add(value[index++].ToString());
            }
            else if (char.IsAsciiLetter(value[index]) || value[index] == '_')
            {
                index++;
                while (index < value.Length && (char.IsAsciiLetterOrDigit(value[index])
                    || value[index] is '_' or '.'))
                {
                    index++;
                }

                tokens.Add(value[start..index]);
            }
            else
            {
                var operation = new[] { "===", "~=", "==", "!=", "<=", ">=", "<", ">" }
                    .FirstOrDefault(candidate => value.AsSpan(index).StartsWith(candidate, StringComparison.Ordinal));
                if (operation is null)
                {
                    return false;
                }

                tokens.Add(operation);
                index += operation.Length;
            }
        }

        var parser = new MarkerParser(tokens);
        return parser.Parse();
    }

    private sealed class MarkerParser(IReadOnlyList<string> tokens)
    {
        private int index;
        private int depth;

        public bool Parse() => ParseOr() && index == tokens.Count;

        private bool ParseOr()
        {
            if (!ParseAnd())
            {
                return false;
            }

            while (Take("or"))
            {
                if (!ParseAnd())
                {
                    return false;
                }
            }

            return true;
        }

        private bool ParseAnd()
        {
            if (!ParseComparison())
            {
                return false;
            }

            while (Take("and"))
            {
                if (!ParseComparison())
                {
                    return false;
                }
            }

            return true;
        }

        private bool ParseComparison()
        {
            if (!ParseOperand())
            {
                return false;
            }

            if (Take("not"))
            {
                if (!Take("in"))
                {
                    return false;
                }
            }
            else if (!Take("in") && !Take("===") && !Take("~=") && !Take("==") && !Take("!=")
                && !Take("<=") && !Take(">=") && !Take("<") && !Take(">"))
            {
                return false;
            }

            return ParseOperand();
        }

        private bool ParseOperand()
        {
            if (Take("("))
            {
                if (++depth > 32 || !ParseOr() || !Take(")"))
                {
                    return false;
                }

                depth--;
                return true;
            }

            if (index >= tokens.Count)
            {
                return false;
            }

            var token = tokens[index];
            if (token.Length >= 2 && token[0] is '\'' or '"')
            {
                index++;
                return true;
            }

            if (char.IsAsciiLetter(token[0]) || token[0] == '_')
            {
                index++;
                return true;
            }

            return false;
        }

        private bool Take(string expected)
        {
            if (index >= tokens.Count || !string.Equals(tokens[index], expected, StringComparison.Ordinal))
            {
                return false;
            }

            index++;
            return true;
        }
    }

    private static bool ValidateTomlDepth(string text)
    {
        var stack = new Stack<char>();
        var quote = '\0';
        var multiline = false;
        var comment = false;
        var escaped = false;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (comment)
            {
                if (character == '\n')
                {
                    comment = false;
                }

                continue;
            }

            if (quote != '\0')
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (quote == '"' && character == '\\')
                {
                    escaped = true;
                }
                else if (multiline && character == quote && index + 2 < text.Length
                    && text[index + 1] == quote && text[index + 2] == quote)
                {
                    quote = '\0';
                    multiline = false;
                    index += 2;
                }
                else if (!multiline && character == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            if (character == '#')
            {
                comment = true;
            }
            else if (character is '\'' or '"')
            {
                quote = character;
                multiline = index + 2 < text.Length && text[index + 1] == character && text[index + 2] == character;
                if (multiline)
                {
                    index += 2;
                }
            }
            else if (character is '[' or '{')
            {
                stack.Push(character);
                if (stack.Count > 64)
                {
                    return false;
                }
            }
            else if (character is ']' or '}')
            {
                if (stack.Count == 0 || (character == ']' && stack.Pop() != '[')
                    || (character == '}' && stack.Pop() != '{'))
                {
                    return false;
                }
            }
        }

        return quote == '\0' && !escaped && stack.Count == 0;
    }

    private static string NormalizeName(string value) =>
        Regex.Replace(value.ToLowerInvariant(), @"[-_.]+", "-", RegexOptions.CultureInvariant);

    [GeneratedRegex(@"^(?<name>[A-Za-z0-9](?:[A-Za-z0-9._-]*[A-Za-z0-9])?)(?:\[(?<extras>[A-Za-z0-9._-]+(?:\s*,\s*[A-Za-z0-9._-]+)*)\])?(?<specifier>\s*(?:(?:===|~=|==|!=|<=|>=|<|>)\s*[^;\s,]+(?:\s*,\s*(?:===|~=|==|!=|<=|>=|<|>)\s*[^;\s,]+)*)?)?(?:\s*;\s*(?<marker>.+))?$", RegexOptions.CultureInvariant)]
    private static partial Regex RequirementPattern();

    [GeneratedRegex(@"^(?:===|~=|==|!=|<=|>=|<|>)\s*[A-Za-z0-9][A-Za-z0-9.!+_*_-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex SpecifierPattern();

    [GeneratedRegex(@"^(?:[0-9]+!)?[0-9]+(?:\.[0-9]+)*(?:(?:a|b|rc)[0-9]*)?(?:\.post[0-9]+)?(?:\.dev[0-9]+)?(?:\+[a-z0-9]+(?:[._-][a-z0-9]+)*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ResolvedVersionPattern();

    private static bool IsResolvedVersion(string value) =>
        value.Length <= 256 && ResolvedVersionPattern().IsMatch(value);

    private static string ReadText(string path, int maximum)
    {
        Require(Exists(path), PythonAnalysisStatus.Missing);
        using var stream = SafeLocalFile.OpenRead(path);
        Require(stream.CanSeek && stream.Length <= maximum);
        using var buffer = new MemoryStream();
        var bytes = new byte[8192];
        int read;
        while ((read = stream.Read(bytes, 0, (int)Math.Min(bytes.Length, maximum + 1 - buffer.Length))) > 0)
        {
            buffer.Write(bytes, 0, read);
            Require(buffer.Length <= maximum);
        }

        return new UTF8Encoding(false, true).GetString(buffer.ToArray());
    }

    private static bool Exists(string path)
    {
        CheckAncestors(Path.GetDirectoryName(path)!);
        try
        {
            var attributes = File.GetAttributes(path);
            Require((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) == 0,
                PythonAnalysisStatus.Unavailable);
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static void CheckAncestors(string path)
    {
        var count = 0;
        for (var entry = new DirectoryInfo(path); entry is not null; entry = entry.Parent)
        {
            Require(++count <= 128);
            if (entry.Exists || File.Exists(entry.FullName))
            {
                Require((File.GetAttributes(entry.FullName) & FileAttributes.ReparsePoint) == 0,
                    PythonAnalysisStatus.Unavailable);
            }
        }
    }

    private static void RejectDuplicates(IReadOnlyList<PythonPackageDependency> dependencies)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dependency in dependencies)
        {
            Require(names.Add(NormalizeName(dependency.Name)), PythonAnalysisStatus.Ambiguous);
        }
    }

    private static PythonAnalysisResult Failure(PythonAnalysisStatus status) => new(status, null, null, [], []);

    private static void Require(bool valid, PythonAnalysisStatus status = PythonAnalysisStatus.Invalid)
    {
        if (!valid)
        {
            throw new AnalysisException(status);
        }
    }

    private sealed class AnalysisException(PythonAnalysisStatus status) : Exception
    {
        public PythonAnalysisStatus Status { get; } = status;
    }
}

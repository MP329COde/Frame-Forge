using System.Text.Json;
using System.Text.RegularExpressions;

namespace FrameForge.Infrastructure;

public enum NpmAnalysisStatus { Success, Missing, Ambiguous, Invalid, Unsupported, Unavailable }
public enum NpmDependencyType { Dependency, DevDependency, OptionalDependency, PeerDependency }
public enum NpmLockStatus { Missing, Available }
public enum NpmResolutionStatus { Missing, Resolved, Unsupported }

public sealed record NpmResolvedVersion(string Version, string Target, string SourceFile);

public sealed record NpmPackageDependency(
    string Name,
    string DeclaredVersion,
    NpmDependencyType Type,
    string DeclarationFile,
    NpmResolutionStatus ResolutionStatus,
    NpmResolvedVersion? ResolvedVersion);

public sealed record NpmAnalysisResult(
    NpmAnalysisStatus Status,
    string? ManifestFile,
    NpmLockStatus? LockStatus,
    IReadOnlyList<NpmPackageDependency> Dependencies,
    IReadOnlyList<string> Notices);

public static partial class LocalNpmDependencyAnalyzer
{
    private const int ManifestLimit = 1_048_576;
    private const int LockLimit = 8_388_608;
    private const int ItemLimit = 100_000;

    public static NpmAnalysisResult Analyze(string projectPath)
    {
        try
        {
            Require(!string.IsNullOrWhiteSpace(projectPath) && Path.IsPathFullyQualified(projectPath)
                && !projectPath.StartsWith(@"\\", StringComparison.Ordinal)
                && !projectPath.StartsWith("//", StringComparison.Ordinal));
            var path = Path.GetFullPath(projectPath);
            if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            {
                throw new AnalysisException(NpmAnalysisStatus.Unavailable);
            }

            CheckAncestors(path);
            var manifest = Directory.Exists(path) ? Path.Combine(path, "package.json") : path;
            if (!Exists(manifest))
            {
                throw new AnalysisException(NpmAnalysisStatus.Missing);
            }

            Require(string.Equals(Path.GetFileName(manifest), "package.json",
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal),
                NpmAnalysisStatus.Unsupported);

            using var document = ReadJson(manifest, ManifestLimit);
            Require(document.RootElement.ValueKind == JsonValueKind.Object);
            var dependencies = new List<NpmPackageDependency>();
            foreach (var (section, type) in Sections)
            {
                if (!document.RootElement.TryGetProperty(section, out var value))
                {
                    continue;
                }

                Require(value.ValueKind == JsonValueKind.Object);
                foreach (var property in value.EnumerateObject())
                {
                    Require(IsPackageName(property.Name) && property.Value.ValueKind == JsonValueKind.String);
                    var spec = property.Value.GetString();
                    Require(!string.IsNullOrWhiteSpace(spec) && spec.Length <= 4096);
                    dependencies.Add(new(property.Name, spec!, type, manifest, NpmResolutionStatus.Missing, null));
                    Require(dependencies.Count <= 10_000);
                }
            }

            var directory = Path.GetDirectoryName(manifest)!;
            // npm gives shrinkwrap precedence; never silently use a different lock.
            if (Exists(Path.Combine(directory, "npm-shrinkwrap.json")))
            {
                throw new AnalysisException(NpmAnalysisStatus.Unsupported);
            }

            var lockPath = Path.Combine(directory, "package-lock.json");
            var lockStatus = NpmLockStatus.Missing;
            if (Exists(lockPath))
            {
                lockStatus = NpmLockStatus.Available;
                using var lockDocument = ReadJson(lockPath, LockLimit);
                var resolutions = ReadLock(lockDocument.RootElement, lockPath, dependencies);
                dependencies = dependencies.Select(dependency =>
                    resolutions.TryGetValue(dependency.Name, out var resolution)
                        ? dependency with { ResolutionStatus = resolution.Status, ResolvedVersion = resolution.Version }
                        : dependency).ToList();
            }

            return new(NpmAnalysisStatus.Success, manifest, lockStatus, dependencies,
            [
                "Inventaire déclaratif uniquement ; aucun script ni gestionnaire de paquets exécuté.",
                "Les résolutions locales peuvent être périmées ; aucune recherche de version récente ou d’alerte de sécurité.",
                "Seul le package-lock.json du dossier du manifeste est consulté ; les verrous des espaces de travail parents ne sont pas recherchés."
            ]);
        }
        catch (AnalysisException exception)
        {
            return Failure(exception.Status);
        }
        catch (JsonException)
        {
            return Failure(NpmAnalysisStatus.Invalid);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return Failure(NpmAnalysisStatus.Unavailable);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return Failure(NpmAnalysisStatus.Invalid);
        }
    }

    private static readonly (string Section, NpmDependencyType Type)[] Sections =
    [
        ("dependencies", NpmDependencyType.Dependency),
        ("devDependencies", NpmDependencyType.DevDependency),
        ("optionalDependencies", NpmDependencyType.OptionalDependency),
        ("peerDependencies", NpmDependencyType.PeerDependency)
    ];

    private static Dictionary<string, (NpmResolutionStatus Status, NpmResolvedVersion? Version)> ReadLock(
        JsonElement root, string path, List<NpmPackageDependency> dependencies)
    {
        Require(root.ValueKind == JsonValueKind.Object && root.TryGetProperty("lockfileVersion", out _));
        var version = root.GetProperty("lockfileVersion");
        Require(version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out _));
        var number = version.GetInt32();
        Require(number is 1 or 2 or 3, NpmAnalysisStatus.Unsupported);
        var propertyName = number == 1 ? "dependencies" : "packages";
        if (!root.TryGetProperty(propertyName, out _) && number == 1)
        {
            return new(StringComparer.Ordinal);
        }

        Require(root.TryGetProperty(propertyName, out _));
        var entries = root.GetProperty(propertyName);
        Require(entries.ValueKind == JsonValueKind.Object);

        // Validate every entry, including transitives, but only resolve root-level direct declarations.
        foreach (var entry in entries.EnumerateObject())
        {
            ValidateLockEntry(entry.Value, number);
        }

        var result = new Dictionary<string, (NpmResolutionStatus, NpmResolvedVersion?)>(StringComparer.Ordinal);
        foreach (var name in dependencies.Select(dependency => dependency.Name).Distinct(StringComparer.Ordinal))
        {
            var target = "node_modules/" + name;
            if (!entries.TryGetProperty(number == 1 ? name : target, out var entry))
            {
                continue;
            }

            if (entry.TryGetProperty("link", out var link) && link.GetBoolean())
            {
                result.Add(name, (NpmResolutionStatus.Unsupported, null));
            }
            else if (entry.TryGetProperty("version", out var value))
            {
                var text = value.GetString()!;
                result.Add(name, IsResolvedVersion(text)
                    ? (NpmResolutionStatus.Resolved, new NpmResolvedVersion(text, target, path))
                    : (NpmResolutionStatus.Unsupported, null));
            }
        }

        return result;
    }

    private static void ValidateLockEntry(JsonElement entry, int version)
    {
        Require(entry.ValueKind == JsonValueKind.Object);
        if (entry.TryGetProperty("version", out var entryVersion))
        {
            Require(entryVersion.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(entryVersion.GetString())
                && entryVersion.GetString()!.Length <= 4096);
        }

        if (entry.TryGetProperty("link", out var link))
        {
            Require(link.ValueKind is JsonValueKind.True or JsonValueKind.False);
        }

        foreach (var (section, _) in Sections)
        {
            if (!entry.TryGetProperty(section, out var value))
            {
                continue;
            }

            Require(value.ValueKind == JsonValueKind.Object);
            foreach (var property in value.EnumerateObject())
            {
                if (version == 1 && section == "dependencies")
                {
                    ValidateLockEntry(property.Value, version);
                }
                else
                {
                    Require(property.Value.ValueKind == JsonValueKind.String
                        && !string.IsNullOrWhiteSpace(property.Value.GetString()));
                }
            }
        }
    }

    [GeneratedRegex(@"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex ResolvedVersionPattern();

    private static bool IsResolvedVersion(string value) => value.Length <= 256 && ResolvedVersionPattern().IsMatch(value);

    private static bool IsPackageName(string name)
    {
        if (name.Length is 0 or > 214)
        {
            return false;
        }

        var parts = name.Split('/');
        if (parts.Length == 2 && parts[0].StartsWith('@'))
        {
            parts[0] = parts[0][1..];
        }
        else if (parts.Length != 1)
        {
            return false;
        }

        return parts.All(part => part.Length > 0 && part[0] is not '.' and not '_'
            && part.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' or '~'));
    }

    private static NpmAnalysisResult Failure(NpmAnalysisStatus status) => new(status, null, null, [], []);

    private static void Require(bool valid, NpmAnalysisStatus status = NpmAnalysisStatus.Invalid)
    {
        if (!valid)
        {
            throw new AnalysisException(status);
        }
    }

    private sealed class AnalysisException(NpmAnalysisStatus status) : Exception
    {
        public NpmAnalysisStatus Status { get; } = status;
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
                    NpmAnalysisStatus.Unavailable);
            }
        }
    }

    private static bool Exists(string path)
    {
        CheckAncestors(Path.GetDirectoryName(path)!);
        try
        {
            var attributes = File.GetAttributes(path);
            Require((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) == 0,
                NpmAnalysisStatus.Unavailable);
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static JsonDocument ReadJson(string path, int maximum)
    {
        Require(Exists(path), NpmAnalysisStatus.Missing);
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

        var document = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 64 });
        try
        {
            var count = 0;
            ValidateJson(document.RootElement, ref count);
            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    private static void ValidateJson(JsonElement element, ref int count)
    {
        Require(++count <= ItemLimit);
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                Require(names.Add(property.Name));
                ValidateJson(property.Value, ref count);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                ValidateJson(item, ref count);
            }
        }
    }
}

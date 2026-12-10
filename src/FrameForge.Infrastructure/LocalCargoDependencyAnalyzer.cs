using System.Text;
using System.Text.RegularExpressions;
using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Parsing;

namespace FrameForge.Infrastructure;

public enum CargoAnalysisStatus { Success, Missing, Ambiguous, Invalid, Unsupported, Unavailable }
public enum CargoDependencyType { Dependency, DevDependency, BuildDependency }
public enum CargoLockStatus { Missing, Available }
public enum CargoResolutionStatus { Missing, Resolved, Unsupported }
public enum CargoDependencySource { CratesIo, Workspace, Path, Git, Registry }

public sealed record CargoResolvedVersion(string Version, string SourceFile);

public sealed record CargoPackageDependency(
    string Name,
    string DeclaredName,
    string? DeclaredVersion,
    CargoDependencyType Type,
    string? Target,
    bool Optional,
    CargoDependencySource Source,
    string DeclarationFile,
    CargoResolutionStatus ResolutionStatus,
    CargoResolvedVersion? ResolvedVersion);

public sealed record CargoAnalysisResult(
    CargoAnalysisStatus Status,
    string? ManifestFile,
    CargoLockStatus? LockStatus,
    IReadOnlyList<CargoPackageDependency> Dependencies,
    IReadOnlyList<string> Notices);

public static partial class LocalCargoDependencyAnalyzer
{
    private const int ManifestLimit = 1_048_576;
    private const int LockLimit = 8_388_608;
    private const int ItemLimit = 10_000;
    private const int DepthLimit = 64;

    private static readonly (string Section, CargoDependencyType Type)[] Sections =
    [
        ("dependencies", CargoDependencyType.Dependency),
        ("dev-dependencies", CargoDependencyType.DevDependency),
        ("build-dependencies", CargoDependencyType.BuildDependency)
    ];

    public static CargoAnalysisResult Analyze(string projectPath)
    {
        try
        {
            Require(!string.IsNullOrWhiteSpace(projectPath) && Path.IsPathFullyQualified(projectPath)
                && !projectPath.StartsWith(@"\\", StringComparison.Ordinal)
                && !projectPath.StartsWith("//", StringComparison.Ordinal));
            var path = Path.GetFullPath(projectPath);
            if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            {
                throw new AnalysisException(CargoAnalysisStatus.Unavailable);
            }

            CheckAncestors(path);
            var manifest = Directory.Exists(path) ? Path.Combine(path, "Cargo.toml") : path;
            Require(Exists(manifest), CargoAnalysisStatus.Missing);
            Require(Path.GetFileName(manifest) == "Cargo.toml", CargoAnalysisStatus.Unsupported);

            var root = ReadToml(manifest, ManifestLimit);
            RejectWorkspace(root);
            Require(root.TryGetValue("package", out var packageValue) && packageValue is TomlTable,
                CargoAnalysisStatus.Unsupported);
            var package = (TomlTable)packageValue!;
            Require(package.TryGetValue("name", out var name) && name is string && IsPackageName((string)name));
            if (package.TryGetValue("workspace", out var workspace))
            {
                Require(workspace is string workspacePath && !string.IsNullOrWhiteSpace(workspacePath));
                throw new AnalysisException(CargoAnalysisStatus.Ambiguous);
            }

            Require(!root.ContainsKey("patch") && !root.ContainsKey("replace"), CargoAnalysisStatus.Unsupported);
            RejectParentWorkspaces(Path.GetDirectoryName(manifest)!);

            var dependencies = new List<CargoPackageDependency>();
            AddSections(root, manifest, null, dependencies);
            if (root.TryGetValue("target", out var targetsValue))
            {
                Require(targetsValue is TomlTable);
                foreach (var (target, value) in (TomlTable)targetsValue!)
                {
                    Require(target.Length is > 0 and <= 4096 && !target.Any(char.IsControl) && value is TomlTable);
                    AddSections((TomlTable)value!, manifest, target, dependencies);
                }
            }

            var lockPath = Path.Combine(Path.GetDirectoryName(manifest)!, "Cargo.lock");
            var lockStatus = CargoLockStatus.Missing;
            if (Exists(lockPath))
            {
                lockStatus = CargoLockStatus.Available;
                var packages = ReadLock(lockPath);
                dependencies = dependencies.Select(dependency =>
                {
                    if (dependency.ResolutionStatus == CargoResolutionStatus.Unsupported
                        || !packages.TryGetValue(dependency.Name, out var matches))
                    {
                        return dependency;
                    }

                    return matches.Count == 1 && matches[0].Registry
                        ? dependency with
                        {
                            ResolutionStatus = CargoResolutionStatus.Resolved,
                            ResolvedVersion = new(matches[0].Version, lockPath)
                        }
                        : dependency with { ResolutionStatus = CargoResolutionStatus.Unsupported };
                }).ToList();
            }

            var notices = new List<string>
            {
                "Inventaire local déclaratif ; aucun accès réseau, cargo, rustc ou script de compilation exécuté.",
                "Les résolutions locales peuvent être périmées ; aucune recherche de version récente ou d’alerte de sécurité.",
                "Les cibles, fonctionnalités et plages de versions ne sont pas évaluées ; seule une entrée crates.io unique par nom est associée.",
                "Les dépendances héritées du workspace et les sources autres que crates.io ne sont pas résolues."
            };
            foreach (var dependency in dependencies.Where(value => value.ResolutionStatus == CargoResolutionStatus.Unsupported))
            {
                notices.Add($"Résolution non prise en charge : {dependency.DeclaredName} [source : {dependency.Source}]"
                    + (dependency.Target is null ? "." : $" ({dependency.Target})."));
            }

            return new(CargoAnalysisStatus.Success, manifest, lockStatus, dependencies, notices);
        }
        catch (AnalysisException exception)
        {
            return Failure(exception.Status);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Security.SecurityException)
        {
            return Failure(CargoAnalysisStatus.Unavailable);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException
            or DecoderFallbackException or TomlException or InvalidDataException)
        {
            return Failure(CargoAnalysisStatus.Invalid);
        }
    }

    private static void AddSections(TomlTable root, string path, string? target,
        List<CargoPackageDependency> dependencies)
    {
        Require(!root.ContainsKey("dev_dependencies") && !root.ContainsKey("build_dependencies"),
            CargoAnalysisStatus.Unsupported);
        foreach (var (section, type) in Sections)
        {
            if (!root.TryGetValue(section, out var value))
            {
                continue;
            }

            Require(value is TomlTable);
            foreach (var (alias, declaration) in (TomlTable)value!)
            {
                Require(IsPackageName(alias));
                var name = alias;
                string? version;
                var optional = false;
                var unsupported = false;
                var source = CargoDependencySource.CratesIo;
                if (declaration is string text)
                {
                    version = text;
                }
                else
                {
                    Require(declaration is TomlTable);
                    var table = (TomlTable)declaration!;
                    var knownKeys = new HashSet<string>(StringComparer.Ordinal)
                    {
                        "version", "package", "optional", "default-features", "features", "workspace",
                        "path", "git", "branch", "tag", "rev", "registry", "registry-index", "artifact",
                        "lib", "target", "public"
                    };
                    Require(table.Keys.All(knownKeys.Contains), CargoAnalysisStatus.Unsupported);
                    foreach (var (key, property) in table)
                    {
                        if (key is "optional" or "default-features" or "lib" or "public")
                        {
                            Require(property is bool);
                        }
                        else if (key == "workspace")
                        {
                            Require(property is true);
                        }
                        else if (key == "features")
                        {
                            Require(property is TomlArray features && features.All(item => item is string feature
                                && feature.Length is > 0 and <= 4096 && !feature.Any(char.IsControl)));
                        }
                        else if (key == "artifact" && property is TomlArray artifacts)
                        {
                            Require(artifacts.Count > 0 && artifacts.All(item => item is string textValue
                                && textValue.Length is > 0 and <= 4096 && !textValue.Any(char.IsControl)));
                        }
                        else
                        {
                            Require(property is string stringValue && stringValue.Length is > 0 and <= 4096
                                && !stringValue.Any(char.IsControl));
                        }
                    }

                    var workspace = table.ContainsKey("workspace");
                    if (workspace)
                    {
                        Require(table.Keys.All(key => key is "workspace" or "features" or "optional" or "default-features"));
                    }

                    var sourceCount = new[] { "path", "git", "registry", "registry-index" }.Count(table.ContainsKey);
                    Require(sourceCount <= 1);
                    var gitSelectors = new[] { "branch", "tag", "rev" }.Count(table.ContainsKey);
                    Require(gitSelectors <= 1 && (gitSelectors == 0 || table.ContainsKey("git")));
                    if (table.TryGetValue("package", out var actualName))
                    {
                        name = (string)actualName!;
                        Require(IsPackageName(name));
                    }

                    version = table.TryGetValue("version", out var versionValue) ? (string)versionValue! : null;
                    optional = table.TryGetValue("optional", out var optionalValue) && (bool)optionalValue!;
                    unsupported = workspace || sourceCount > 0
                        || table.Keys.Any(key => key is "artifact" or "lib" or "target" or "public");
                    source = workspace ? CargoDependencySource.Workspace
                        : table.ContainsKey("path") ? CargoDependencySource.Path
                        : table.ContainsKey("git") ? CargoDependencySource.Git
                        : sourceCount > 0 ? CargoDependencySource.Registry : CargoDependencySource.CratesIo;
                    Require(version is not null || workspace || table.ContainsKey("path") || table.ContainsKey("git"));
                }

                Require(version is null || IsRequirement(version));
                dependencies.Add(new(name, alias, version, type, target, optional, source, path,
                    unsupported ? CargoResolutionStatus.Unsupported : CargoResolutionStatus.Missing, null));
                Require(dependencies.Count <= ItemLimit);
            }
        }
    }

    private static Dictionary<string, List<(string Version, bool Registry)>> ReadLock(string path)
    {
        var root = ReadToml(path, LockLimit);
        Require(root.TryGetValue("version", out var format) && format is long formatVersion
            && formatVersion is >= 1 and <= 4, CargoAnalysisStatus.Unsupported);
        Require(root.TryGetValue("package", out var value) && value is TomlTableArray);
        var packages = (TomlTableArray)value!;
        var result = new Dictionary<string, List<(string, bool)>>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var package in packages)
        {
            Require(package.TryGetValue("name", out var nameValue) && nameValue is string name && IsPackageName(name));
            Require(package.TryGetValue("version", out var versionValue) && versionValue is string version
                && version.Length <= 256 && ResolvedVersionPattern().IsMatch(version));
            var packageName = (string)nameValue!;
            var packageVersion = (string)versionValue!;
            var source = "";
            if (package.TryGetValue("source", out var sourceValue))
            {
                Require(sourceValue is string text && text.Length is > 0 and <= 4096 && !text.Any(char.IsControl));
                source = (string)sourceValue!;
            }

            if (package.TryGetValue("dependencies", out var dependencies))
            {
                Require(dependencies is TomlArray array && array.All(item => item is string dependency
                    && dependency.Length is > 0 and <= 4096 && !dependency.Any(char.IsControl)));
            }

            if (package.TryGetValue("checksum", out var checksum))
            {
                Require(checksum is string checksumText && checksumText.Length == 64
                    && checksumText.All(char.IsAsciiHexDigit));
            }

            Require(seen.Add(packageName + "\0" + packageVersion + "\0" + source), CargoAnalysisStatus.Ambiguous);
            if (!result.TryGetValue(packageName, out var versions))
            {
                versions = [];
                result.Add(packageName, versions);
            }

            versions.Add((packageVersion, source == "registry+https://github.com/rust-lang/crates.io-index"));
        }

        return result;
    }

    private static void RejectWorkspace(TomlTable root)
    {
        if (root.TryGetValue("workspace", out var value))
        {
            Require(value is TomlTable);
            throw new AnalysisException(CargoAnalysisStatus.Ambiguous);
        }
    }

    private static void RejectParentWorkspaces(string directory)
    {
        var count = 0;
        var totalBytes = 0L;
        for (var parent = Directory.GetParent(directory); parent is not null; parent = parent.Parent)
        {
            Require(++count <= 128);
            var candidate = Path.Combine(parent.FullName, "Cargo.toml");
            if (Exists(candidate))
            {
                totalBytes += new FileInfo(candidate).Length;
                Require(totalBytes <= LockLimit);
                RejectWorkspace(ReadToml(candidate, ManifestLimit));
            }
        }
    }

    private static TomlTable ReadToml(string path, int maximum)
    {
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

        var text = new UTF8Encoding(false, true).GetString(buffer.ToArray());
        var options = new TomlSerializerOptions
        {
            MaxDepth = DepthLimit,
            DuplicateKeyHandling = TomlDuplicateKeyHandling.Error
        };
        // Stop large collections before constructing the syntax tree and object model.
        var parser = TomlParser.Create(text, options);
        var eventCount = 0;
        while (parser.MoveNext())
        {
            Require(++eventCount <= ItemLimit * 4);
        }

        SyntaxParser.ParseStrict(text, options, validate: true);
        var root = TomlSerializer.Deserialize<TomlTable>(text, options)
            ?? throw new AnalysisException(CargoAnalysisStatus.Invalid);
        var count = 0;
        ValidateItems(root, 0, ref count);
        return root;
    }

    private static void ValidateItems(object? value, int depth, ref int count)
    {
        Require(depth <= DepthLimit && ++count <= ItemLimit);
        if (value is TomlTable table)
        {
            foreach (var pair in table)
            {
                Require(pair.Key.Length <= 4096);
                ValidateItems(pair.Value, depth + 1, ref count);
            }
        }
        else if (value is TomlArray array)
        {
            foreach (var item in array)
            {
                ValidateItems(item, depth + 1, ref count);
            }
        }
        else if (value is TomlTableArray tables)
        {
            foreach (var item in tables)
            {
                ValidateItems(item, depth + 1, ref count);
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
                CargoAnalysisStatus.Unavailable);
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
                    CargoAnalysisStatus.Unavailable);
            }
        }
    }

    private static bool IsPackageName(string value) =>
        value.Length is > 0 and <= 64 && char.IsAsciiLetterOrDigit(value[0])
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');

    private static bool IsRequirement(string value) =>
        value.Length is > 0 and <= 4096 && value.Split(',').All(part =>
            RequirementPattern().IsMatch(part.Trim()) || WildcardPattern().IsMatch(part.Trim()));

    [GeneratedRegex(@"^(?:(?:\^|~|=|>=|<=|>|<)\s*)?(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){0,2}(?:-(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex RequirementPattern();

    [GeneratedRegex(@"^(?:[xX*]|(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*))?\.[xX*]|(?:0|[1-9][0-9]*)\.[xX*]\.[xX*])$", RegexOptions.CultureInvariant)]
    private static partial Regex WildcardPattern();

    [GeneratedRegex(@"^(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*)?(?:\+[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex ResolvedVersionPattern();

    private static CargoAnalysisResult Failure(CargoAnalysisStatus status) => new(status, null, null, [],
    [
        status switch
        {
            CargoAnalysisStatus.Ambiguous => "Entrées ambiguës ou workspace non pris en charge ; aucun membre ni verrou parent sélectionné.",
            CargoAnalysisStatus.Unsupported => "Format, source ou propriété Cargo non pris en charge.",
            CargoAnalysisStatus.Unavailable => "Lecture locale indisponible ; les liens symboliques sont refusés.",
            CargoAnalysisStatus.Missing => "Manifeste Cargo.toml introuvable.",
            _ => "Entrée Cargo invalide ou limites de lecture dépassées."
        }
    ]);

    private static void Require(bool valid, CargoAnalysisStatus status = CargoAnalysisStatus.Invalid)
    {
        if (!valid)
        {
            throw new AnalysisException(status);
        }
    }

    private sealed class AnalysisException(CargoAnalysisStatus status) : Exception
    {
        public CargoAnalysisStatus Status { get; } = status;
    }
}

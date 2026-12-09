using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace FrameForge.Infrastructure;

public enum NuGetAnalysisStatus
{
    Success,
    Missing,
    Ambiguous,
    Invalid,
    Unsupported,
    Unavailable
}

public enum NuGetVersionSource
{
    PackageReference,
    CentralPackageVersion,
    VersionOverride
}

public sealed record NuGetResolvedVersion(string Version, string Target, string SourceFile);

public sealed record NuGetPackageDependency(
    string Id,
    string DeclaredVersion,
    NuGetVersionSource VersionSource,
    string DeclarationFile,
    string? Condition,
    IReadOnlyList<NuGetResolvedVersion> ResolvedVersions);

public sealed record NuGetAnalysisResult(
    NuGetAnalysisStatus Status,
    string? ProjectFile,
    IReadOnlyList<NuGetPackageDependency> Dependencies,
    IReadOnlyList<string> Notices);

public static class LocalNuGetDependencyAnalyzer
{
    private const int MaximumXmlBytes = 1_048_576;
    private const int MaximumJsonBytes = 8_388_608;
    private const int MaximumItems = 10_000;

    public static NuGetAnalysisResult Analyze(string projectPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(projectPath) || !Path.IsPathFullyQualified(projectPath)
                || projectPath.StartsWith(@"\\", StringComparison.Ordinal) || projectPath.StartsWith("//", StringComparison.Ordinal))
            {
                return Failure(NuGetAnalysisStatus.Invalid);
            }

            var path = Path.GetFullPath(projectPath);
            if (OperatingSystem.IsWindows() && new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            {
                return Failure(NuGetAnalysisStatus.Unavailable);
            }

            CheckAncestors(path);
            string project;
            if (Directory.Exists(path))
            {
                var candidates = new List<string>();
                var count = 0;
                foreach (var entry in Directory.EnumerateFileSystemEntries(path))
                {
                    Require(++count <= 256);
                    if (IsProject(entry))
                    {
                        candidates.Add(entry);
                    }
                }

                if (candidates.Count != 1)
                {
                    return Failure(candidates.Count == 0 ? NuGetAnalysisStatus.Missing : NuGetAnalysisStatus.Ambiguous);
                }

                project = candidates[0];
            }
            else
            {
                if (!File.Exists(path))
                {
                    return Failure(NuGetAnalysisStatus.Missing);
                }

                if (!IsProject(path))
                {
                    return Failure(NuGetAnalysisStatus.Unsupported);
                }

                project = path;
            }

            var document = ReadXml(project);
            Require(!document.Descendants().Any(element => element.Name.LocalName is "Import" or "ImportGroup"),
                NuGetAnalysisStatus.Unsupported);
            var references = document.Descendants().Where(element => element.Name.LocalName == "PackageReference").ToArray();
            Require(references.Length <= MaximumItems);
            // MSBuild evaluation is deliberately not performed, including imports and property expansion.
            var notices = new List<string>
            {
                "Inventaire déclaratif uniquement : SDK, conditions et expressions MSBuild non évalués ; imports refusés.",
                "Les résolutions locales peuvent être périmées ; aucune recherche de version récente ou d’alerte de sécurité."
            };
            if (references.Any(reference => reference.Parent?.Name.LocalName != "ItemGroup"
                || reference.Ancestors().Any(ancestor => ancestor.Name.LocalName is "Target" or "Choose")))
            {
                throw new AnalysisException(NuGetAnalysisStatus.Unsupported);
            }

            var centralPath = FindCentralFile(Path.GetDirectoryName(project)!);
            var central = centralPath is null ? null : ReadXml(centralPath);
            var management = Property(document, "ManagePackageVersionsCentrally")
                ?? (central is null ? null : Property(central, "ManagePackageVersionsCentrally"));
            Require(management is null or "true" or "false", NuGetAnalysisStatus.Unsupported);
            var centralEnabled = management == "true";
            if (centralEnabled && central is not null)
            {
                Require(!central.Descendants().Any(element => element.Name.LocalName is "Import" or "ImportGroup"
                    || (element.Name.LocalName == "PackageVersion"
                        && (element.Attribute("Update") is not null || element.Attribute("Remove") is not null))),
                    NuGetAnalysisStatus.Unsupported);
            }
            var overridePolicy = Property(document, "CentralPackageVersionOverrideEnabled")
                ?? (central is null ? null : Property(central, "CentralPackageVersionOverrideEnabled"));
            Require(overridePolicy is null or "true" or "false", NuGetAnalysisStatus.Unsupported);

            var packages = new List<NuGetPackageDependency>();
            foreach (var reference in references)
            {
                Require(reference.Attribute("Update") is null && reference.Attribute("Remove") is null,
                    NuGetAnalysisStatus.Unsupported);
                var id = reference.Attribute("Include")?.Value.Trim();
                Require(IsPackageId(id), NuGetAnalysisStatus.Unsupported);
                var version = Metadata(reference, "Version");
                var versionOverride = Metadata(reference, "VersionOverride");
                var source = NuGetVersionSource.PackageReference;
                var declarationFile = project;
                Require(!centralEnabled || version is null);
                if (versionOverride is not null)
                {
                    Require(centralEnabled && overridePolicy != "false", NuGetAnalysisStatus.Unsupported);
                    version = versionOverride;
                    source = NuGetVersionSource.VersionOverride;
                }
                else if (centralEnabled)
                {
                    var matches = central?.Descendants()
                        .Where(element => element.Name.LocalName == "PackageVersion"
                            && string.Equals(element.Attribute("Include")?.Value.Trim(), id, StringComparison.OrdinalIgnoreCase))
                        .ToArray() ?? [];
                    Require(matches.Length == 1, matches.Length > 1 ? NuGetAnalysisStatus.Ambiguous : NuGetAnalysisStatus.Unsupported);
                    Require(Condition(matches[0]) is null, NuGetAnalysisStatus.Unsupported);
                    Require(!matches[0].Ancestors().Any(element => element.Name.LocalName is "Choose" or "Target"),
                        NuGetAnalysisStatus.Unsupported);
                    version = Metadata(matches[0], "Version");
                    source = NuGetVersionSource.CentralPackageVersion;
                    declarationFile = centralPath!;
                }

                Require(!string.IsNullOrWhiteSpace(version), NuGetAnalysisStatus.Unsupported);
                packages.Add(new(id!, version!, source, declarationFile, Condition(reference), []));
            }

            var resolutions = new Dictionary<string, List<NuGetResolvedVersion>>(StringComparer.OrdinalIgnoreCase);
            var root = Path.GetDirectoryName(project)!;
            var assets = Path.Combine(root, "obj", "project.assets.json");
            if (Exists(assets))
            {
                ReadAssets(assets, project, resolutions);
            }

            var lockFile = Path.Combine(root, "packages.lock.json");
            if (Exists(lockFile))
            {
                ReadLock(lockFile, resolutions);
            }

            return new(NuGetAnalysisStatus.Success, project,
                packages.Select(package => package with
                {
                    ResolvedVersions = resolutions.TryGetValue(package.Id, out var versions) ? versions.ToArray() : []
                }).ToArray(), notices);
        }
        catch (AnalysisException exception)
        {
            return Failure(exception.Status);
        }
        catch (Exception exception) when (exception is XmlException or JsonException)
        {
            return Failure(NuGetAnalysisStatus.Invalid);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Security.SecurityException)
        {
            return Failure(NuGetAnalysisStatus.Unavailable);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return Failure(NuGetAnalysisStatus.Invalid);
        }
    }

    private static bool IsProject(string path) =>
        new[] { ".csproj", ".fsproj", ".vbproj" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static bool IsPackageId(string? value) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= 100 && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');

    private static NuGetAnalysisResult Failure(NuGetAnalysisStatus status) => new(status, null, [], []);

    private static void Require(bool valid, NuGetAnalysisStatus status = NuGetAnalysisStatus.Invalid)
    {
        if (!valid)
        {
            throw new AnalysisException(status);
        }
    }

    private sealed class AnalysisException(NuGetAnalysisStatus status) : Exception
    {
        public NuGetAnalysisStatus Status { get; } = status;
    }

    private static string? Condition(XElement element)
    {
        var conditions = element.AncestorsAndSelf().Attributes("Condition").Select(attribute => attribute.Value).ToArray();
        return conditions.Length == 0 ? null : string.Join(" And ", conditions.Select(value => $"({value})"));
    }

    private static string? Metadata(XElement element, string name)
    {
        var children = element.Elements().Where(child => child.Name.LocalName == name).ToArray();
        Require(children.Length <= 1 && !(children.Length == 1 && element.Attribute(name) is not null));
        Require(children.All(child => child.Attribute("Condition") is null), NuGetAnalysisStatus.Unsupported);
        return (element.Attribute(name)?.Value ?? children.SingleOrDefault()?.Value)?.Trim();
    }

    private static string? Property(XDocument document, string name)
    {
        var values = document.Descendants().Where(element => element.Name.LocalName == name).ToArray();
        Require(values.Length <= 1, NuGetAnalysisStatus.Unsupported);
        if (values.Length == 0)
        {
            return null;
        }

        Require(Condition(values[0]) is null, NuGetAnalysisStatus.Unsupported);
        return values[0].Value.Trim().ToLowerInvariant();
    }

    private static string? FindCentralFile(string root)
    {
        var count = 0;
        for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
        {
            Require(++count <= 128);
            var candidate = Path.Combine(directory.FullName, "Directory.Packages.props");
            if (Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool Exists(string path)
    {
        CheckAncestors(Path.GetDirectoryName(path)!);
        try
        {
            var attributes = File.GetAttributes(path);
            Require((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) == 0,
                NuGetAnalysisStatus.Unavailable);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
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
                    NuGetAnalysisStatus.Unavailable);
            }
        }
    }

    private static XDocument ReadXml(string path)
    {
        using var stream = new MemoryStream(ReadBytes(path, MaximumXmlBytes));
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumXmlBytes,
            MaxCharactersFromEntities = 1
        });
        while (reader.Read())
        {
            Require(reader.Depth <= 64);
        }

        stream.Position = 0;
        using var secondReader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumXmlBytes
        });
        var document = XDocument.Load(secondReader);
        Require(document.Root?.Name.LocalName == "Project");
        return document;
    }

    private static JsonDocument ReadJson(string path)
    {
        var document = JsonDocument.Parse(ReadBytes(path, MaximumJsonBytes), new JsonDocumentOptions { MaxDepth = 64 });
        try
        {
            ValidateJson(document.RootElement);
            return document;
        }
        catch
        {
            document.Dispose();
            throw;
        }
    }

    private static void ValidateJson(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                Require(names.Add(property.Name));
                ValidateJson(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                ValidateJson(item);
            }
        }
    }

    private static JsonElement Object(JsonElement element, string name)
    {
        Require(element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out _));
        var value = element.GetProperty(name);
        Require(value.ValueKind == JsonValueKind.Object);
        return value;
    }

    private static string Text(JsonElement element, string name)
    {
        Require(element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out _));
        var value = element.GetProperty(name);
        Require(value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()));
        return value.GetString()!;
    }

    private static void ReadAssets(string path, string project, Dictionary<string, List<NuGetResolvedVersion>> resolutions)
    {
        using var document = ReadJson(path);
        var root = document.RootElement;
        Require(root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out var version)
            && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var number) && number == 3);
        _ = Object(root, "libraries");
        if (root.TryGetProperty("project", out var metadata))
        {
            var restore = Object(metadata, "restore");
            var restoredProject = Text(restore, "projectPath");
            Require(string.Equals(Path.GetFullPath(restoredProject), project,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
        }

        var count = 0;
        foreach (var target in Object(root, "targets").EnumerateObject())
        {
            Require(target.Value.ValueKind == JsonValueKind.Object);
            foreach (var package in target.Value.EnumerateObject())
            {
                Require(++count <= MaximumItems);
                var type = Text(package.Value, "type");
                Require(type is "package" or "project");
                if (type != "package")
                {
                    continue;
                }

                var separator = package.Name.LastIndexOf('/');
                Require(separator > 0 && separator < package.Name.Length - 1);
                AddResolution(resolutions, package.Name[..separator], package.Name[(separator + 1)..], target.Name, path);
            }
        }
    }

    private static void ReadLock(string path, Dictionary<string, List<NuGetResolvedVersion>> resolutions)
    {
        using var document = ReadJson(path);
        var root = document.RootElement;
        Require(root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out var version)
            && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var number) && number is 1 or 2);
        var count = 0;
        foreach (var target in Object(root, "dependencies").EnumerateObject())
        {
            Require(target.Value.ValueKind == JsonValueKind.Object);
            foreach (var package in target.Value.EnumerateObject())
            {
                Require(++count <= MaximumItems);
                var type = Text(package.Value, "type");
                Require(type is "Direct" or "Transitive" or "Project" or "CentralTransitive");
                if (type == "Direct")
                {
                    AddResolution(resolutions, package.Name, Text(package.Value, "resolved"), target.Name, path);
                }
            }
        }
    }

    private static void AddResolution(Dictionary<string, List<NuGetResolvedVersion>> resolutions,
        string id, string version, string target, string path)
    {
        Require(IsPackageId(id) && IsResolvedVersion(version) && !string.IsNullOrWhiteSpace(target));
        if (!resolutions.TryGetValue(id, out var values))
        {
            values = [];
            resolutions.Add(id, values);
        }

        Require(!values.Any(value => value.Target == target && value.SourceFile == path));
        values.Add(new(version, target, path));
    }

    private static bool IsResolvedVersion(string version)
    {
        if (version.Length is 0 or > 256)
        {
            return false;
        }

        var metadata = version.Split('+');
        if (metadata.Length > 2 || (metadata.Length == 2 && !IsVersionLabel(metadata[1])))
        {
            return false;
        }

        var release = metadata[0].Split('-', 2);
        var numbers = release[0].Split('.');
        return numbers.Length is >= 1 and <= 4
            && numbers.All(number => number.Length > 0 && number.All(char.IsAsciiDigit))
            && (release.Length == 1 || IsVersionLabel(release[1]));
    }

    private static bool IsVersionLabel(string value) => value.Split('.').All(part => part.Length > 0
        && part.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'));

    private static byte[] ReadBytes(string path, int maximum)
    {
        Require(Exists(path), NuGetAnalysisStatus.Missing);
        using var stream = OpenRead(path);
        Require(stream.CanSeek && stream.Length <= maximum);
        using var buffer = new MemoryStream();
        var bytes = new byte[8192];
        int read;
        while ((read = stream.Read(bytes, 0, (int)Math.Min(bytes.Length, maximum + 1 - buffer.Length))) > 0)
        {
            buffer.Write(bytes, 0, read);
            Require(buffer.Length <= maximum);
        }

        return buffer.ToArray();
    }

    private static FileStream OpenRead(string path)
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return File.OpenRead(path);
        }

        // Directory handles prevent following an ancestor replaced with a link during the read.
        var noFollow = OperatingSystem.IsMacOS() ? 0x100 : 0x20000;
        var directoryOnly = OperatingSystem.IsMacOS() ? 0x100000 : 0x10000;
        var nonBlocking = OperatingSystem.IsMacOS() ? 0x4 : 0x800;
        var root = Path.GetPathRoot(path)!;
        var descriptor = Open(root, noFollow | directoryOnly);
        Require(descriptor >= 0, NuGetAnalysisStatus.Unavailable);
        var handle = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
        try
        {
            var parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
            for (var index = 0; index < parts.Length; index++)
            {
                var last = index == parts.Length - 1;
                descriptor = OpenAt(handle, parts[index], noFollow | (last ? nonBlocking : directoryOnly));
                Require(descriptor >= 0, NuGetAnalysisStatus.Unavailable);
                var next = new SafeFileHandle((IntPtr)descriptor, ownsHandle: true);
                handle.Dispose();
                handle = next;
            }

            return new FileStream(handle, FileAccess.Read);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    [DllImport("libc", EntryPoint = "open", ExactSpelling = true)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "openat", ExactSpelling = true)]
    private static extern int OpenAt(SafeFileHandle directory, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
}

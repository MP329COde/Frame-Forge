namespace FrameForge.Core;

public sealed class ModuleCatalog
{
    private const string ModuleResourcePrefix = "FrameForge.Core.catalog.modules.";

    private readonly IReadOnlyList<ModuleDefinition> modules;

    private ModuleCatalog(IReadOnlyList<ModuleDefinition> modules)
    {
        this.modules = modules;
    }

    public IReadOnlyList<ModuleDefinition> Modules => modules;

    public static ModuleCatalog LoadEmbedded()
    {
        var assembly = typeof(ModuleCatalog).Assembly;
        using var frameworkStream = assembly.GetManifestResourceStream("FrameForge.Core.catalog.frameworks.json")
            ?? throw new InvalidDataException("Le catalogue de frameworks intégré est introuvable.");
        var frameworkCatalog = FrameworkCatalog.Load(frameworkStream);
        var resourceNames = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ModuleResourcePrefix, StringComparison.Ordinal)
                && name.EndsWith(".json", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (resourceNames.Length == 0)
        {
            throw new InvalidDataException("L’assembly ne contient aucun module intégré.");
        }

        var loadedModules = new List<ModuleDefinition>(resourceNames.Length);
        foreach (var resourceName in resourceNames)
        {
            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidDataException($"La ressource de module est introuvable : {resourceName}.");
            loadedModules.Add(ModuleLoader.Load(stream));
        }

        return Create(loadedModules, frameworkCatalog);
    }

    public static ModuleCatalog LoadDirectory(string directoryPath, FrameworkCatalog frameworkCatalog)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        ArgumentNullException.ThrowIfNull(frameworkCatalog);

        var fullDirectoryPath = Path.GetFullPath(directoryPath);
        if (!Directory.Exists(fullDirectoryPath))
        {
            throw new DirectoryNotFoundException($"The module directory was not found: {fullDirectoryPath}");
        }

        var files = Directory.EnumerateFiles(fullDirectoryPath, "*.json", SearchOption.TopDirectoryOnly)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (files.Length == 0)
        {
            throw new InvalidDataException("The module directory contains no JSON definitions.");
        }

        var loadedModules = new List<ModuleDefinition>(files.Length);
        foreach (var file in files)
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException($"A module definition cannot be a symbolic link: {Path.GetFileName(file)}.");
            }

            using var stream = File.OpenRead(file);
            loadedModules.Add(ModuleLoader.Load(stream));
        }

        return Create(loadedModules, frameworkCatalog);
    }

    public ModuleDefinition? FindById(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return modules.FirstOrDefault(module => string.Equals(module.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    private static ModuleCatalog Create(
        IEnumerable<ModuleDefinition> loadedModules,
        FrameworkCatalog frameworkCatalog)
    {
        var modules = loadedModules.ToArray();
        var definitions = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var module in modules)
        {
            if (!definitions.TryAdd(module.Id, module))
            {
                throw new InvalidDataException($"Duplicate module identifier: '{module.Id}'.");
            }

            foreach (var frameworkId in module.SupportedFrameworkIds)
            {
                if (frameworkCatalog.FindById(frameworkId) is null)
                {
                    throw new InvalidDataException(
                        $"Module '{module.Id}' references an unknown framework: '{frameworkId}'.");
                }
            }
        }

        foreach (var module in modules)
        {
            foreach (var reference in module.Dependencies.Concat(module.ConflictsWith))
            {
                if (!definitions.ContainsKey(reference))
                {
                    throw new InvalidDataException(
                        $"Module '{module.Id}' references an unknown module: '{reference}'.");
                }
            }
        }

        return new ModuleCatalog(Array.AsReadOnly(modules));
    }
}

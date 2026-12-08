namespace FrameForge.Core;

public enum ModuleResolutionIssueKind
{
    UnknownModule,
    UnsupportedFramework,
    Conflict,
    DependencyCycle
}

public sealed record ModuleResolutionIssue(
    ModuleResolutionIssueKind Kind,
    IReadOnlyList<string> ModuleIds,
    string Message);

public sealed record ModuleResolutionResult(
    IReadOnlyList<string> Modules,
    IReadOnlyList<ModuleResolutionIssue> Issues)
{
    public bool Succeeded => Issues.Count == 0;
}

public static class ModuleDependencyResolver
{
    public static ModuleResolutionResult Resolve(
        IEnumerable<ModuleDefinition> modules,
        string frameworkId,
        IEnumerable<string> requestedModuleIds)
    {
        ArgumentNullException.ThrowIfNull(modules);
        ArgumentException.ThrowIfNullOrWhiteSpace(frameworkId);
        ArgumentNullException.ThrowIfNull(requestedModuleIds);

        var definitions = new Dictionary<string, ModuleDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var module in modules)
        {
            ArgumentNullException.ThrowIfNull(module);
            ValidateModule(module);
            if (!definitions.TryAdd(module.Id, module))
            {
                throw new ArgumentException($"Duplicate module identifier: '{module.Id}'.", nameof(modules));
            }
        }

        var issues = new List<ModuleResolutionIssue>();
        var orderedModules = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var traversal = new List<string>();
        var issueKeys = new HashSet<string>(StringComparer.Ordinal);

        void AddIssue(ModuleResolutionIssueKind kind, IEnumerable<string> moduleIds, string message)
        {
            var ids = moduleIds.ToArray();
            var key = $"{kind}:{string.Join("|", ids)}";
            if (issueKeys.Add(key))
            {
                issues.Add(new ModuleResolutionIssue(kind, Array.AsReadOnly(ids), message));
            }
        }

        void Visit(string moduleId, string? dependencyOf = null)
        {
            if (!definitions.TryGetValue(moduleId, out var module))
            {
                string[] ids = dependencyOf is null ? [moduleId] : [dependencyOf, moduleId];
                AddIssue(
                    ModuleResolutionIssueKind.UnknownModule,
                    ids,
                    dependencyOf is null
                        ? $"Requested module '{moduleId}' is unknown."
                        : $"Module '{dependencyOf}' depends on unknown module '{moduleId}'.");
                return;
            }

            if (visiting.Contains(module.Id))
            {
                var cycleStart = traversal.FindIndex(id => string.Equals(id, module.Id, StringComparison.OrdinalIgnoreCase));
                var cycle = traversal.Skip(cycleStart).Append(module.Id).ToArray();
                AddIssue(
                    ModuleResolutionIssueKind.DependencyCycle,
                    cycle,
                    $"Module dependency cycle: {string.Join(" -> ", cycle)}.");
                return;
            }

            if (visited.Contains(module.Id))
            {
                return;
            }

            if (!module.SupportedFrameworkIds.Contains(frameworkId, StringComparer.OrdinalIgnoreCase))
            {
                AddIssue(
                    ModuleResolutionIssueKind.UnsupportedFramework,
                    [module.Id],
                    $"Module '{module.Id}' does not support framework '{frameworkId}'.");
            }

            visiting.Add(module.Id);
            traversal.Add(module.Id);
            foreach (var dependency in SortIds(module.Dependencies))
            {
                Visit(dependency, module.Id);
            }

            traversal.RemoveAt(traversal.Count - 1);
            visiting.Remove(module.Id);
            visited.Add(module.Id);
            orderedModules.Add(module.Id);
        }

        foreach (var requestedModuleId in SortIds(requestedModuleIds))
        {
            if (string.IsNullOrWhiteSpace(requestedModuleId))
            {
                AddIssue(
                    ModuleResolutionIssueKind.UnknownModule,
                    [requestedModuleId],
                    "A requested module identifier is empty.");
                continue;
            }

            Visit(requestedModuleId);
        }

        var includedModules = orderedModules
            .Select(id => definitions[id])
            .ToArray();
        var includedIds = new HashSet<string>(orderedModules, StringComparer.OrdinalIgnoreCase);
        var reportedConflicts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var module in includedModules)
        {
            foreach (var conflictId in SortIds(module.ConflictsWith))
            {
                if (!definitions.TryGetValue(conflictId, out var conflict))
                {
                    AddIssue(
                        ModuleResolutionIssueKind.UnknownModule,
                        [module.Id, conflictId],
                        $"Module '{module.Id}' conflicts with unknown module '{conflictId}'.");
                    continue;
                }

                if (!includedIds.Contains(conflict.Id))
                {
                    continue;
                }

                var pair = SortIds([module.Id, conflict.Id]).ToArray();
                var pairKey = $"{pair[0]}|{pair[1]}";
                if (reportedConflicts.Add(pairKey))
                {
                    AddIssue(
                        ModuleResolutionIssueKind.Conflict,
                        pair,
                        $"Module '{module.Id}' conflicts with included module '{conflict.Id}'.");
                }
            }
        }

        return new ModuleResolutionResult(
            Array.AsReadOnly(orderedModules.ToArray()),
            Array.AsReadOnly(issues.ToArray()));
    }

    private static IEnumerable<string> SortIds(IEnumerable<string> ids) =>
        ids.OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
            .ThenBy(id => id, StringComparer.Ordinal);

    private static void ValidateModule(ModuleDefinition module)
    {
        if (!IsValidIdentifier(module.Id))
        {
            throw new ArgumentException($"Invalid module identifier: '{module.Id}'.", nameof(module));
        }

        if (string.IsNullOrWhiteSpace(module.Name))
        {
            throw new ArgumentException($"Module '{module.Id}' must have a name.", nameof(module));
        }

        if (string.IsNullOrWhiteSpace(module.Description))
        {
            throw new ArgumentException($"Module '{module.Id}' must have a description.", nameof(module));
        }

        ArgumentNullException.ThrowIfNull(module.SupportedFrameworkIds);
        ArgumentNullException.ThrowIfNull(module.Dependencies);
        ArgumentNullException.ThrowIfNull(module.ConflictsWith);
        ArgumentNullException.ThrowIfNull(module.Operations);

        if (module.Dependencies.Any(dependency => !IsValidIdentifier(dependency))
            || module.ConflictsWith.Any(conflict => !IsValidIdentifier(conflict)))
        {
            throw new ArgumentException($"Module '{module.Id}' contains an invalid dependency or conflict identifier.", nameof(module));
        }

        if (module.Operations.Any(operation =>
                operation is null
                || !Enum.IsDefined(operation.Kind)
                || string.IsNullOrWhiteSpace(operation.Target)
                || string.IsNullOrWhiteSpace(operation.Value)))
        {
            throw new ArgumentException(
                $"Module '{module.Id}' contains an invalid operation; each operation requires a supported kind, target, and value.",
                nameof(module));
        }
    }

    private static bool IsValidIdentifier(string? id) =>
        !string.IsNullOrWhiteSpace(id)
        && id.All(character =>
            character is (>= 'a' and <= 'z')
                or (>= '0' and <= '9')
                or '-')
        && !id.StartsWith('-')
        && !id.EndsWith('-')
        && !id.Contains("--", StringComparison.Ordinal);
}

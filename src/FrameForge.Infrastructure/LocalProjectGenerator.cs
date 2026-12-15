using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using FrameForge.Core;
using Tomlyn;
using Tomlyn.Model;
using YamlDotNet.RepresentationModel;

namespace FrameForge.Infrastructure;

public sealed record ProjectGenerationResult(string ProjectPath, string StandardOutput, string StandardError);

public sealed class LocalProjectGenerator
{
    private static readonly TimeSpan LocalProcessTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan NetworkProcessTimeout = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions ManifestOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly string sdkConfigurationPath;

    public LocalProjectGenerator(string sdkConfigurationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sdkConfigurationPath);
        this.sdkConfigurationPath = Path.GetFullPath(sdkConfigurationPath);
        ValidateSdkConfiguration(this.sdkConfigurationPath);
    }

    public async Task<ProjectGenerationResult> GenerateAsync(
        ProjectGenerationPlan plan,
        bool allowNetwork = false,
        CancellationToken cancellationToken = default,
        IProgress<ProjectGenerationOutput>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        cancellationToken.ThrowIfCancellationRequested();
        if (plan.Tools.Any(tool => tool.Status == PlannedToolStatus.NotChecked))
        {
            var toolChecks = await RecipeToolAvailabilityProbe.CheckAsync(plan.Tools, cancellationToken);
            plan = plan.WithToolChecks(toolChecks);
        }

        var blockers = plan.BlockingIssues;
        if (blockers.Count > 0)
        {
            throw new InvalidOperationException(
                $"Le plan ne peut pas être exécuté : {string.Join(" ", blockers.Select(blocker => blocker.Message))}");
        }

        ValidatePlan(plan);
        if (plan.RequiresNetwork && !allowNetwork)
        {
            throw new InvalidOperationException(
                "Cette recette nécessite un accès réseau ; passez --allow-network après avoir vérifié le plan.");
        }

        var sensitiveValues = plan.Variables
            .Where(variable => variable.Definition.Secret)
            .Select(variable => variable.Value)
            .OfType<string>()
            .ToArray();
        var parentDirectory = Path.GetDirectoryName(plan.TargetPath);
        if (parentDirectory is null)
        {
            throw new ArgumentException("La destination n'est pas valide.", nameof(plan));
        }

        if (!Directory.Exists(parentDirectory))
        {
            throw new DirectoryNotFoundException($"Le dossier de sortie n'existe pas : {parentDirectory}");
        }

        if (EntryExists(plan.TargetPath))
        {
            throw new IOException($"La destination existe déjà ; aucun fichier ne sera écrasé : {plan.TargetPath}");
        }

        if (EntryExists(plan.StagingPath))
        {
            throw new IOException($"Le dossier temporaire existe déjà : {plan.StagingPath}");
        }

        try
        {
            Directory.CreateDirectory(plan.StagingPath);
            GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
            if (string.Equals(plan.Executable, "dotnet", StringComparison.Ordinal))
            {
                foreach (var file in ProjectGenerationPlanner.DotnetIsolationFiles)
                {
                    if (!plan.Files.Any(planned => planned.Path == file.Path))
                    {
                        throw new InvalidOperationException("Le plan ne contient pas l’isolation MSBuild requise.");
                    }
                    await using var stream = new FileStream(
                        Path.Combine(plan.StagingPath, file.Path), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(file.Content!), cancellationToken);
                }
                File.Copy(
                    sdkConfigurationPath,
                    Path.Combine(plan.StagingPath, "global.json"),
                    overwrite: false);
            }

            var (standardOutput, standardError) = plan.Recipe.Generator is DeclarativeFilesGenerator
                ? (string.Empty, string.Empty)
                : await RunTemplateAsync(plan, sensitiveValues, progress, cancellationToken);
            GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
            foreach (var packageStep in plan.RecipeSteps.OfType<AddPackageReferenceRecipeStep>())
            {
                GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
                var command = RecipePackageManagerCommandBuilder.Build(packageStep, plan.ProjectName);
                var packageOutput = await RunDeclaredCommandAsync(
                    command.Executable,
                    command.Arguments,
                    plan.StagingPath,
                    packageStep.Manager == RecipePackageManager.Npm,
                    sensitiveValues,
                    progress,
                    cancellationToken);
                standardOutput += packageOutput.StandardOutput;
                standardError += packageOutput.StandardError;
                GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
            }

            var packageManager = string.Equals(plan.Executable, "dotnet", StringComparison.Ordinal)
                ? RecipePackageManager.Dotnet
                : RecipePackageManager.Npm;
            var requestedPackages = plan.Modules
                .SelectMany(module => module.Definition.Operations
                    .Where(ProjectGenerationPlanner.IsPackageOperation)
                    .Select(operation => (
                        Id: operation.Target,
                        Version: operation.Value,
                        IsDevelopment: operation.Kind == ModuleOperationKind.AddDevPackageReference)))
                .Concat((plan.Options.Packages ?? [])
                    .Select(package => (package.Id, package.Version, package.IsDevelopment)))
                .ToArray();
            await EnsureUserPackagesNotAlreadyDeclaredAsync(plan, packageManager, cancellationToken);
            foreach (var package in requestedPackages)
            {
                var command = RecipePackageManagerCommandBuilder.Build(
                    new AddPackageReferenceRecipeStep(packageManager, package.Id, package.Version),
                    plan.ProjectName,
                    package.IsDevelopment);
                var packageOutput = await RunDeclaredCommandAsync(
                    command.Executable,
                    command.Arguments,
                    plan.StagingPath,
                    packageManager == RecipePackageManager.Npm,
                    sensitiveValues,
                    progress,
                    cancellationToken);
                standardOutput += packageOutput.StandardOutput;
                standardError += packageOutput.StandardError;
                GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
            }

            if (string.Equals(plan.Executable, "dotnet", StringComparison.Ordinal))
            {
                File.Delete(Path.Combine(plan.StagingPath, "global.json"));
                foreach (var file in ProjectGenerationPlanner.DotnetIsolationFiles)
                {
                    File.Delete(Path.Combine(plan.StagingPath, file.Path));
                }
            }

            var missingFiles = plan.ExpectedFiles
                .Where(file => !File.Exists(GenerationPathGuard.ResolveContainedPath(plan.StagingPath, file)))
                .ToArray();
            if (missingFiles.Length > 0)
            {
                throw new ProjectGenerationException(
                    $"Le modèle n'a pas produit les fichiers attendus : {string.Join(", ", missingFiles)}.",
                    null,
                    standardOutput,
                    standardError);
            }

            var expectedFileSet = plan.Files
                .Select(file => file.Path.Replace(Path.DirectorySeparatorChar, '/'))
                .ToHashSet(StringComparer.Ordinal);
            var unplannedFiles = Directory.EnumerateFiles(plan.StagingPath, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(plan.StagingPath, path)
                    .Replace(Path.DirectorySeparatorChar, '/'))
                .Where(file => !expectedFileSet.Contains(file))
                .Order(StringComparer.Ordinal)
                .ToArray();
            if (unplannedFiles.Length > 0)
            {
                throw new ProjectGenerationException(
                    $"Le générateur a créé des fichiers absents du plan : {string.Join(", ", unplannedFiles)}.",
                    null,
                    standardOutput,
                    standardError);
            }

            if (plan.Recipe.Generator is CreateViteGenerator)
            {
                await SetReactPackageNameAsync(plan, cancellationToken);
            }

            await CopyTemplateFilesAsync(plan, cancellationToken);
            await ApplyStructuredJsonStepsAsync(plan, cancellationToken);
            await ApplyStructuredXmlStepsAsync(plan, cancellationToken);
            await ApplyStructuredYamlStepsAsync(plan, cancellationToken);
            await ApplyStructuredTomlStepsAsync(plan, cancellationToken);
            GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
            var manifestPath = GenerationPathGuard.ResolveContainedPath(plan.StagingPath, "frameforge.json");
            if (EntryExists(manifestPath))
            {
                throw new IOException($"Le manifeste existe déjà et ne sera pas écrasé : {manifestPath}");
            }

            await WriteManifestAsync(plan, cancellationToken);
            foreach (var _ in plan.RecipeSteps.OfType<InitializeGitRecipeStep>())
            {
                GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
                await RunDeclaredCommandAsync(
                    "git",
                    ["init", "--template="],
                    plan.StagingPath,
                    requiresNetwork: false,
                    sensitiveValues,
                    progress,
                    cancellationToken);
                GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
            }

            GenerationPathGuard.EnsureNoSymbolicLinks(plan.StagingPath);
            ValidateFinalFileInventory(plan, standardOutput, standardError);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(plan.StagingPath, plan.TargetPath);

            return new ProjectGenerationResult(plan.TargetPath, standardOutput, standardError);
        }
        catch (Exception generationException)
        {
            if (Directory.Exists(plan.StagingPath))
            {
                try
                {
                    Directory.Delete(plan.StagingPath, recursive: true);
                }
                catch (Exception cleanupException) when (cleanupException is IOException or UnauthorizedAccessException)
                {
                    throw new ProjectGenerationException(
                        $"La génération a échoué et le dossier temporaire n'a pas pu être supprimé : {plan.StagingPath}",
                        new AggregateException(generationException, cleanupException));
                }
            }

            throw;
        }
    }

    // Refuse un paquet déjà déclaré par le modèle du générateur : il ne serait pas « ajouté » mais réécrit en silence.
    private static async Task EnsureUserPackagesNotAlreadyDeclaredAsync(
        ProjectGenerationPlan plan,
        RecipePackageManager manager,
        CancellationToken cancellationToken)
    {
        var requested = plan.Options.Packages;
        if (requested is null || requested.Count == 0)
        {
            return;
        }

        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (manager == RecipePackageManager.Npm)
        {
            var path = Path.Combine(plan.StagingPath, "package.json");
            if (File.Exists(path)
                && JsonNode.Parse(await File.ReadAllTextAsync(path, cancellationToken)) is JsonObject root)
            {
                foreach (var section in new[] { "dependencies", "devDependencies", "peerDependencies", "optionalDependencies" })
                {
                    if (root[section] is JsonObject dependencies)
                    {
                        declared.UnionWith(dependencies.Select(item => item.Key));
                    }
                }
            }
        }
        else
        {
            var path = Path.Combine(plan.StagingPath, $"{plan.ProjectName}.csproj");
            if (File.Exists(path))
            {
                var document = XDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));
                declared.UnionWith(document.Descendants("PackageReference")
                    .Select(element => (string?)element.Attribute("Include"))
                    .OfType<string>());
            }
        }

        var conflict = requested.FirstOrDefault(package => declared.Contains(package.Id));
        if (conflict is not null)
        {
            throw new ProjectGenerationException(
                $"Le paquet « {conflict.Id} » est déjà déclaré par le modèle du générateur ; il ne sera pas remplacé.",
                null,
                string.Empty,
                string.Empty);
        }
    }

    private static async Task<(string StandardOutput, string StandardError)> RunTemplateAsync(
        ProjectGenerationPlan plan,
        IReadOnlyList<string> sensitiveValues,
        IProgress<ProjectGenerationOutput>? progress,
        CancellationToken cancellationToken)
    {
        var command = ProcessCommandResolver.Resolve(plan.Executable, plan.Arguments);
        var startInfo = new ProcessStartInfo
        {
            FileName = command.Executable,
            WorkingDirectory = plan.StagingPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        ChildProcessEnvironment.Apply(startInfo);
        foreach (var argument in command.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new ProjectGenerationException(
                $"Le processus {plan.Executable} n'a pas pu démarrer.",
                null,
                "",
                "");
        }

        var standardOutputTask = ReadProcessOutputAsync(
            process.StandardOutput,
            ProjectGenerationOutputStream.StandardOutput,
            sensitiveValues,
            progress);
        var standardErrorTask = ReadProcessOutputAsync(
            process.StandardError,
            ProjectGenerationOutputStream.StandardError,
            sensitiveValues,
            progress);
        var processTimeout = plan.RequiresNetwork ? NetworkProcessTimeout : LocalProcessTimeout;
        using var timeoutSource = new CancellationTokenSource(processTimeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);

        try
        {
            await process.WaitForExitAsync(linkedSource.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(standardOutputTask, standardErrorTask);

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new TimeoutException($"La commande {plan.Executable} a dépassé le délai de {processTimeout.TotalMinutes:0} minutes.");
        }

        var standardOutput = await standardOutputTask;
        var standardError = await standardErrorTask;

        if (process.ExitCode != 0)
        {
            throw new ProjectGenerationException(
                $"La commande {plan.Executable} a échoué avec le code {process.ExitCode}.",
                process.ExitCode,
                standardOutput,
                standardError);
        }

        return (standardOutput, standardError);
    }

    private static async Task<(string StandardOutput, string StandardError)> RunDeclaredCommandAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        bool requiresNetwork,
        IReadOnlyList<string> sensitiveValues,
        IProgress<ProjectGenerationOutput>? progress,
        CancellationToken cancellationToken)
    {
        var resolvedCommand = ProcessCommandResolver.Resolve(executable, arguments);
        var startInfo = new ProcessStartInfo
        {
            FileName = resolvedCommand.Executable,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        ChildProcessEnvironment.Apply(startInfo);
        if (executable == "git")
        {
            foreach (var key in startInfo.Environment.Keys
                .Where(key => key.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                startInfo.Environment.Remove(key);
            }
        }
        foreach (var argument in resolvedCommand.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new ProjectGenerationException(
                $"L'exécutable {executable} n'a pas pu démarrer.",
                null,
                "",
                "");
        }

        var standardOutputTask = ReadProcessOutputAsync(
            process.StandardOutput,
            ProjectGenerationOutputStream.StandardOutput,
            sensitiveValues,
            progress);
        var standardErrorTask = ReadProcessOutputAsync(
            process.StandardError,
            ProjectGenerationOutputStream.StandardError,
            sensitiveValues,
            progress);
        using var timeoutSource = new CancellationTokenSource(
            requiresNetwork ? NetworkProcessTimeout : LocalProcessTimeout);
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);

        try
        {
            await process.WaitForExitAsync(linkedSource.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(standardOutputTask, standardErrorTask);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new ProjectGenerationException(
                $"L'exécutable {executable} a dépassé le délai autorisé.",
                null,
                "",
                "");
        }

        var standardOutput = await standardOutputTask;
        var standardError = await standardErrorTask;
        if (process.ExitCode != 0)
        {
            throw new ProjectGenerationException(
                $"L'exécutable {executable} a échoué avec le code {process.ExitCode}.",
                process.ExitCode,
                standardOutput,
                standardError);
        }

        return (standardOutput, standardError);
    }

    private static async Task<string> ReadProcessOutputAsync(
        StreamReader reader,
        ProjectGenerationOutputStream outputStream,
        IReadOnlyList<string> sensitiveValues,
        IProgress<ProjectGenerationOutput>? progress)
    {
        var output = new StringBuilder();
        var firstLine = true;
        string? line;

        while ((line = await reader.ReadLineAsync()) is not null)
        {
            var safeLine = SensitiveOutputRedactor.Redact(line, sensitiveValues);
            if (!firstLine)
            {
                output.AppendLine();
            }

            output.Append(safeLine);
            progress?.Report(new ProjectGenerationOutput(outputStream, safeLine));
            firstLine = false;
        }

        if (!firstLine)
        {
            output.AppendLine();
        }

        return output.ToString();
    }

    private static async Task WriteManifestAsync(ProjectGenerationPlan plan, CancellationToken cancellationToken)
    {
        var manifest = new FrameForgeProjectManifest(
            SchemaVersion: 1,
            TemplateId: plan.TemplateId,
            RecipeVersion: plan.RecipeVersion,
            Modules: plan.Modules.Select(module => module.Definition.Id).ToArray(),
            Variables: plan.Variables
                .Where(variable =>
                    !variable.Definition.Secret
                    && variable.IsProvided
                    && variable.Value is not null)
                .ToDictionary(
                    variable => variable.Definition.Id,
                    variable => variable.Value
                        ?? throw new InvalidOperationException(
                            $"La variable « {variable.Definition.Id} » n'a pas de valeur fournie."),
                    StringComparer.Ordinal),
            Options: plan.Options);
        var manifestPath = Path.Combine(plan.StagingPath, "frameforge.json");

        await using var stream = new FileStream(
            manifestPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None);
        await JsonSerializer.SerializeAsync(stream, manifest, ManifestOptions, cancellationToken);
    }

    private static async Task CopyTemplateFilesAsync(
        ProjectGenerationPlan plan,
        CancellationToken cancellationToken)
    {
        foreach (var file in plan.Files.Where(file => file.Content is not null))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destinationPath = ResolveStagingPath(plan.StagingPath, file.Path);
            EnsureSafeParentDirectories(plan.StagingPath, destinationPath);
            if (EntryExists(destinationPath))
            {
                throw new IOException(
                    $"Le fichier du gabarit existe déjà et ne sera pas écrasé : {file.Path}");
            }

            await using var stream = new FileStream(
                destinationPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None);
            await using var writer = new StreamWriter(
                stream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                bufferSize: 1024,
                leaveOpen: true);
            await writer.WriteAsync(file.Content.AsMemory(), cancellationToken);
        }
    }

    private static async Task ApplyStructuredJsonStepsAsync(
        ProjectGenerationPlan plan,
        CancellationToken cancellationToken)
    {
        var steps = plan.RecipeSteps
            .OfType<SetStructuredValueRecipeStep>()
            .Where(step => step.Format == RecipeFileFormat.Json)
            .Select(step => (Step: step, IsModuleConfiguration: false))
            .Concat(plan.Modules.SelectMany(module => module.Definition.Operations
                .Where(operation => operation.Kind == ModuleOperationKind.SetConfigurationValue)
                .Select(operation => (
                    Step: new SetStructuredValueRecipeStep(
                        string.Equals(plan.Executable, "dotnet", StringComparison.Ordinal)
                            ? "appsettings.json"
                            : "package.json",
                        RecipeFileFormat.Json,
                        operation.Target,
                        operation.Value),
                    IsModuleConfiguration: true))));
        foreach (var (step, isModuleConfiguration) in steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filePath = ResolveStagingPath(plan.StagingPath, step.FilePath);
            EnsureSafeParentDirectories(plan.StagingPath, filePath);
            if (!File.Exists(filePath))
            {
                throw new IOException(
                    $"Le fichier JSON à modifier n'existe pas dans le dossier généré : {step.FilePath}");
            }

            var attributes = File.GetAttributes(filePath);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            {
                throw new IOException(
                    $"Le fichier JSON à modifier n'est pas un fichier ordinaire : {step.FilePath}");
            }

            var jsonContent = await File.ReadAllTextAsync(
                filePath,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                cancellationToken);
            if (JsonNode.Parse(jsonContent) is not JsonObject jsonObject)
            {
                throw new JsonException(
                    $"Le fichier JSON à modifier doit contenir un objet à sa racine : {step.FilePath}");
            }

            var value = RecipeVariableSubstitutor.Substitute(step.Value, plan.Variables);
            if (isModuleConfiguration)
            {
                SetNestedJsonValue(jsonObject, step.Key, JsonValue.Create(value));
            }
            else
            {
                jsonObject[step.Key] = JsonValue.Create(value);
            }

            var updatedJson = jsonObject.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true
            }) + Environment.NewLine;

            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Write,
                FileShare.None);
            stream.SetLength(0);
            await stream.WriteAsync(
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(updatedJson),
                cancellationToken);
        }
    }

    private static void SetNestedJsonValue(JsonObject root, string path, JsonNode? value)
    {
        var segments = path.Split(':');
        var current = root;
        for (var index = 0; index < segments.Length - 1; index++)
        {
            if (current.TryGetPropertyValue(segments[index], out var child))
            {
                current = child as JsonObject
                    ?? throw new InvalidDataException(
                        $"La clé de configuration « {segments[index]} » n'est pas un objet JSON.");
            }
            else
            {
                var childObject = new JsonObject();
                current[segments[index]] = childObject;
                current = childObject;
            }
        }

        current[segments[^1]] = value;
    }

    private static async Task ApplyStructuredXmlStepsAsync(
        ProjectGenerationPlan plan,
        CancellationToken cancellationToken)
    {
        foreach (var step in plan.RecipeSteps
            .OfType<SetStructuredValueRecipeStep>()
            .Where(step => step.Format == RecipeFileFormat.Xml))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filePath = ResolveStagingPath(plan.StagingPath, step.FilePath);
            EnsureSafeParentDirectories(plan.StagingPath, filePath);
            if (!File.Exists(filePath))
            {
                throw new IOException(
                    $"Le fichier XML à modifier n'existe pas dans le dossier généré : {step.FilePath}");
            }

            var attributes = File.GetAttributes(filePath);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            {
                throw new IOException(
                    $"Le fichier XML à modifier n'est pas un fichier ordinaire : {step.FilePath}");
            }

            var xmlSettings = new XmlReaderSettings
            {
                Async = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            };
            XDocument document;
            await using (var input = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read))
            using (var reader = XmlReader.Create(input, xmlSettings))
            {
                document = await XDocument.LoadAsync(
                    reader,
                    LoadOptions.PreserveWhitespace,
                    cancellationToken);
            }

            var root = document.Root
                ?? throw new XmlException($"Le fichier XML ne contient pas d'élément racine : {step.FilePath}");
            var localName = XmlConvert.VerifyNCName(step.Key);
            var elementName = XName.Get(localName, root.Name.NamespaceName);
            var matches = root.Elements(elementName).Take(2).ToArray();
            if (matches.Length > 1)
            {
                throw new XmlException(
                    $"Le fichier XML contient plusieurs éléments « {step.Key} » à la racine.");
            }

            var value = RecipeVariableSubstitutor.Substitute(step.Value, plan.Variables);
            if (matches.Length == 0)
            {
                root.Add(new XElement(elementName, value));
            }
            else
            {
                matches[0].Value = value;
            }

            await using var output = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Write,
                FileShare.None);
            output.SetLength(0);
            await document.SaveAsync(output, SaveOptions.None, cancellationToken);
        }
    }

    private static async Task ApplyStructuredYamlStepsAsync(
        ProjectGenerationPlan plan,
        CancellationToken cancellationToken)
    {
        foreach (var step in plan.RecipeSteps
            .OfType<SetStructuredValueRecipeStep>()
            .Where(step => step.Format == RecipeFileFormat.Yaml))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filePath = ResolveStagingPath(plan.StagingPath, step.FilePath);
            EnsureSafeParentDirectories(plan.StagingPath, filePath);
            if (!File.Exists(filePath))
            {
                throw new IOException(
                    $"Le fichier YAML à modifier n'existe pas dans le dossier généré : {step.FilePath}");
            }

            var attributes = File.GetAttributes(filePath);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            {
                throw new IOException(
                    $"Le fichier YAML à modifier n'est pas un fichier ordinaire : {step.FilePath}");
            }

            var yamlContent = await File.ReadAllTextAsync(
                filePath,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                cancellationToken);
            var yamlStream = new YamlStream();
            using (var input = new StringReader(yamlContent))
            {
                yamlStream.Load(input);
            }

            if (yamlStream.Documents.Count != 1
                || yamlStream.Documents[0].RootNode is not YamlMappingNode root)
            {
                throw new InvalidDataException(
                    $"Le fichier YAML doit contenir un document dont la racine est une correspondance : {step.FilePath}");
            }

            var matchingKeys = root.Children.Keys
                .OfType<YamlScalarNode>()
                .Where(key => string.Equals(key.Value, step.Key, StringComparison.Ordinal))
                .ToArray();
            if (matchingKeys.Length > 1)
            {
                throw new InvalidDataException(
                    $"Le fichier YAML contient plusieurs clés « {step.Key} » à la racine.");
            }

            var value = RecipeVariableSubstitutor.Substitute(step.Value, plan.Variables);
            if (matchingKeys.Length == 0)
            {
                root.Add(new YamlScalarNode(step.Key), new YamlScalarNode(value));
            }
            else
            {
                root.Children[matchingKeys[0]] = new YamlScalarNode(value);
            }

            using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            yamlStream.Save(output);
            var updatedYaml = output.ToString();
            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Write,
                FileShare.None);
            stream.SetLength(0);
            await stream.WriteAsync(
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(updatedYaml),
                cancellationToken);
        }
    }

    private static async Task ApplyStructuredTomlStepsAsync(
        ProjectGenerationPlan plan,
        CancellationToken cancellationToken)
    {
        foreach (var step in plan.RecipeSteps
            .OfType<SetStructuredValueRecipeStep>()
            .Where(step => step.Format == RecipeFileFormat.Toml))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filePath = ResolveStagingPath(plan.StagingPath, step.FilePath);
            EnsureSafeParentDirectories(plan.StagingPath, filePath);
            if (!File.Exists(filePath))
            {
                throw new IOException(
                    $"Le fichier TOML à modifier n'existe pas dans le dossier généré : {step.FilePath}");
            }

            var attributes = File.GetAttributes(filePath);
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            {
                throw new IOException(
                    $"Le fichier TOML à modifier n'est pas un fichier ordinaire : {step.FilePath}");
            }

            var tomlContent = await File.ReadAllTextAsync(
                filePath,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                cancellationToken);
            var table = TomlSerializer.Deserialize<TomlTable>(tomlContent);
            if (table is null)
            {
                throw new InvalidDataException(
                    $"Le fichier TOML doit contenir une table à sa racine : {step.FilePath}");
            }

            table[step.Key] = RecipeVariableSubstitutor.Substitute(step.Value, plan.Variables);
            var updatedToml = TomlSerializer.Serialize(table);
            await using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Write,
                FileShare.None);
            stream.SetLength(0);
            await stream.WriteAsync(
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(updatedToml),
                cancellationToken);
        }
    }

    private static string ResolveStagingPath(string stagingPath, string relativePath)
    {
        var root = Path.GetFullPath(stagingPath);
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        var prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!fullPath.StartsWith(prefix, comparison))
        {
            throw new InvalidOperationException(
                $"Le chemin du gabarit sort du dossier temporaire autorisé : {relativePath}");
        }

        return fullPath;
    }

    private static void EnsureSafeParentDirectories(string stagingPath, string destinationPath)
    {
        var root = Path.GetFullPath(stagingPath);
        var rootAttributes = File.GetAttributes(root);
        if ((rootAttributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("Le dossier temporaire ne peut pas être un lien symbolique.");
        }

        var parentPath = Path.GetDirectoryName(destinationPath)
            ?? throw new InvalidOperationException("Le chemin du gabarit ne possède pas de dossier parent.");
        var relativeParent = Path.GetRelativePath(root, parentPath);
        var currentPath = root;
        foreach (var segment in relativeParent.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries))
        {
            currentPath = Path.Combine(currentPath, segment);
            if (!Directory.Exists(currentPath))
            {
                if (EntryExists(currentPath))
                {
                    throw new IOException($"Un élément non répertoire bloque le chemin du gabarit : {currentPath}");
                }

                Directory.CreateDirectory(currentPath);
            }

            if ((File.GetAttributes(currentPath) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException($"Le chemin du gabarit contient un lien symbolique : {currentPath}");
            }
        }
    }

    private static void ValidateFinalFileInventory(
        ProjectGenerationPlan plan,
        string standardOutput,
        string standardError)
    {
        var initializesGit = plan.RecipeSteps.Any(step => step is InitializeGitRecipeStep);
        if (initializesGit)
        {
            var gitDirectory = Path.Combine(plan.StagingPath, ".git");
            if (!Directory.Exists(gitDirectory)
                || (File.GetAttributes(gitDirectory) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException("L'étape Git n'a pas créé un dossier .git local valide.");
            }
        }

        var expectedFiles = plan.Files
            .Select(file => NormalizeRelativePath(file.Path))
            .ToHashSet(StringComparer.Ordinal);
        var actualFiles = Directory.EnumerateFiles(plan.StagingPath, "*", SearchOption.AllDirectories)
            .Select(path => NormalizeRelativePath(Path.GetRelativePath(plan.StagingPath, path)))
            .Where(path => !initializesGit || !path.StartsWith(".git/", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var missingFiles = expectedFiles.Except(actualFiles, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var unplannedFiles = actualFiles.Except(expectedFiles, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (missingFiles.Length > 0 || unplannedFiles.Length > 0)
        {
            var details = new List<string>();
            if (missingFiles.Length > 0)
            {
                details.Add($"fichiers absents : {string.Join(", ", missingFiles)}");
            }

            if (unplannedFiles.Length > 0)
            {
                details.Add($"fichiers non planifiés : {string.Join(", ", unplannedFiles)}");
            }

            throw new ProjectGenerationException(
                $"La sortie ne correspond pas au plan : {string.Join("; ", details)}.",
                null,
                standardOutput,
                standardError);
        }
    }

    private static string NormalizeRelativePath(string path) =>
        path.Replace(Path.DirectorySeparatorChar, '/');

    private static async Task SetReactPackageNameAsync(
        ProjectGenerationPlan plan,
        CancellationToken cancellationToken)
    {
        var packagePath = Path.Combine(plan.StagingPath, "package.json");
        var packageDocument = JsonNode.Parse(await File.ReadAllTextAsync(packagePath, cancellationToken)) as JsonObject
            ?? throw new InvalidDataException("Le modèle React a produit un package.json invalide.");
        var packageName = plan.ProjectName
            .ToLowerInvariant()
            .Replace('.', '-')
            .Replace('_', '-');

        while (packageName.Contains("--", StringComparison.Ordinal))
        {
            packageName = packageName.Replace("--", "-", StringComparison.Ordinal);
        }

        packageDocument["name"] = packageName.Trim('-');
        await File.WriteAllTextAsync(
            packagePath,
            packageDocument.ToJsonString(ManifestOptions),
            cancellationToken);
    }

    private static bool EntryExists(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
        {
            return true;
        }

        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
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

    private static void ValidatePlan(ProjectGenerationPlan plan)
    {
        var nameError = ProjectNameValidator.GetValidationError(plan.ProjectName);
        if (nameError is not null)
        {
            throw new ArgumentException(nameError, nameof(plan));
        }

        if (plan.Arguments is null || plan.ExpectedFiles is null)
        {
            throw new ArgumentException("Le plan de génération est incomplet.", nameof(plan));
        }

        var parentDirectory = Path.GetDirectoryName(Path.GetFullPath(plan.TargetPath));
        if (parentDirectory is null)
        {
            throw new ArgumentException("La destination n'est pas valide.", nameof(plan));
        }

        var expectedTarget = Path.GetFullPath(Path.Combine(parentDirectory, plan.ProjectName));
        var expectedPlan = ProjectGenerationPlanner.CreatePlan(
            plan.Recipe,
            plan.ProjectName,
            parentDirectory,
            variableValues: plan.Variables.Where(variable => variable.IsProvided && variable.Value is not null)
                .ToDictionary(variable => variable.Definition.Id, variable => variable.Value!, StringComparer.Ordinal),
            options: plan.Options);
        var pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!string.Equals(expectedTarget, Path.GetFullPath(plan.TargetPath), pathComparison)
            || !string.Equals(expectedPlan.TargetPath, Path.GetFullPath(plan.TargetPath), pathComparison)
            || !string.Equals(Path.GetDirectoryName(Path.GetFullPath(plan.StagingPath)), parentDirectory, pathComparison))
        {
            throw new ArgumentException("Le plan sort du dossier de destination autorisé.", nameof(plan));
        }

        var expectedStagingPrefix = $".{plan.ProjectName}.frameforge-";
        var stagingName = Path.GetFileName(plan.StagingPath);
        if (!stagingName.StartsWith(expectedStagingPrefix, StringComparison.Ordinal)
            || !stagingName.EndsWith(".tmp", StringComparison.Ordinal)
            || !Guid.TryParseExact(stagingName[expectedStagingPrefix.Length..^4], "N", out _))
        {
            throw new ArgumentException("Le dossier temporaire du plan n'est pas valide.", nameof(plan));
        }

        var expectedArguments = expectedPlan.Arguments
            .Select(argument => string.Equals(argument, expectedPlan.StagingPath, StringComparison.Ordinal)
                ? plan.StagingPath
                : argument);

        if (!string.Equals(plan.Executable, expectedPlan.Executable, StringComparison.Ordinal)
            || plan.RequiresNetwork != expectedPlan.RequiresNetwork
            || !plan.ExpectedFiles.SequenceEqual(expectedPlan.ExpectedFiles, StringComparer.Ordinal)
            || !plan.Arguments.SequenceEqual(expectedArguments, StringComparer.Ordinal))
        {
            throw new ArgumentException("Le plan contient des opérations qui ne sont pas autorisées pour cette recette.", nameof(plan));
        }
    }

    private static void ValidateSdkConfiguration(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (!document.RootElement.TryGetProperty("sdk", out var sdk)
            || !sdk.TryGetProperty("version", out var versionElement)
            || versionElement.ValueKind != JsonValueKind.String
            || !Version.TryParse(versionElement.GetString(), out var version)
            || version.Major != 10)
        {
            throw new InvalidDataException("Le générateur exige un fichier global.json qui épingle le SDK .NET 10.");
        }
    }
}

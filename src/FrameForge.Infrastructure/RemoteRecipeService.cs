using System.Text;
using System.Text.Json;
using FrameForge.Core;

namespace FrameForge.Infrastructure;

public sealed record RemoteRecipePreview(
    string Operation,
    RemoteRecipeSource Source,
    string CacheSha256,
    long CacheCursor,
    string Pin,
    string RecipeSha256,
    string ProjectName,
    string TargetPath,
    IReadOnlyList<PlannedFile> Files,
    IReadOnlyList<string> LocalWrites,
    IReadOnlyList<PlannedCommand> Commands,
    IReadOnlyList<PlannedTool> Tools,
    IReadOnlyList<PlannedModule> Modules,
    IReadOnlyList<PlannedPackage> Packages,
    IReadOnlyList<PlannedVariable> Variables,
    IReadOnlyList<string> NetworkAccesses,
    IReadOnlyList<PlannedRisk> Risks,
    string ConfirmationSha256);

public sealed class RemoteRecipeService
{
    private readonly InstanceClient instance;
    private readonly LocalFrameworkRecipeStore store;
    private readonly string sdkConfigurationPath;

    public RemoteRecipeService(InstanceClient instance, LocalFrameworkRecipeStore store, string sdkConfigurationPath)
    {
        this.instance = instance;
        this.store = store;
        this.sdkConfigurationPath = sdkConfigurationPath;
    }

    public static RemoteRecipeService CreateDefault() => new(InstanceClient.CreateDefault(),
        new LocalFrameworkRecipeStore(), Path.Combine(AppContext.BaseDirectory, "global.json"));

    public Task<RemoteRecipePreview> PlanImportAsync(
        string id, string version, string projectName, string outputDirectory, CancellationToken cancellationToken = default) =>
        instance.WithRecipeCacheAsync(cache =>
        {
            var (pin, recipe) = Resolve(cache, id, version);
            return Task.FromResult(Describe("import", cache, pin, recipe, projectName, outputDirectory));
        }, cancellationToken);

    public Task<RemoteRecipePreview> PlanGenerationAsync(
        string pinId, string projectName, string outputDirectory, CancellationToken cancellationToken = default) =>
        instance.WithRecipeCacheAsync(cache =>
        {
            var (pin, recipe) = ReadAndVerifyPin(cache, pinId);
            return Task.FromResult(Describe("generate", cache, pin, recipe, projectName, outputDirectory));
        }, cancellationToken);

    public Task<string> ImportAsync(RemoteRecipePreview preview, bool confirmed, string expectedSha256,
        CancellationToken cancellationToken = default) =>
        instance.WithRecipeCacheAsync(cache =>
        {
            RequireConfirmation(preview, confirmed, expectedSha256, "import");
            var (pin, recipe) = Resolve(cache, preview.Source.Id, preview.Source.Version);
            var current = Describe("import", cache, pin, recipe, preview.ProjectName, Parent(preview));
            RequireUnchanged(preview, current);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(store.SaveRemotePin(pin, recipe));
        }, cancellationToken);

    public Task<ProjectGenerationResult> GenerateAsync(RemoteRecipePreview preview, bool confirmed, string expectedSha256,
        CancellationToken cancellationToken = default) =>
        instance.WithRecipeCacheAsync(async cache =>
        {
            RequireConfirmation(preview, confirmed, expectedSha256, "generate");
            var (pin, recipe) = ReadAndVerifyPin(cache, preview.Pin);
            var current = Describe("generate", cache, pin, recipe, preview.ProjectName, Parent(preview));
            RequireUnchanged(preview, current);
            var plan = RemoteRecipePolicy.CreatePlan(recipe, current.ProjectName, Parent(current));
            // The instance lease stays held through the transaction: sync/login/logout cannot replace the source.
            return await new LocalProjectGenerator(sdkConfigurationPath).GenerateAsync(plan, cancellationToken: cancellationToken);
        }, cancellationToken);

    private static string Parent(RemoteRecipePreview preview) =>
        Path.GetDirectoryName(preview.TargetPath) ?? throw new InvalidDataException("Destination invalide.");

    private (RemoteRecipePin Pin, RecipeDefinition Recipe) ReadAndVerifyPin(RemoteRecipeCache cache, string id)
    {
        var local = store.ReadRemotePin(id);
        var current = Resolve(cache, local.Pin.Source.Id, local.Pin.Source.Version);
        if (local.Pin != current.Pin)
            throw new InvalidOperationException("La source ne correspond plus à la version épinglée ; aucun remplacement automatique. Réimportez après une nouvelle confirmation.");
        return local;
    }

    private static (RemoteRecipePin Pin, RecipeDefinition Recipe) Resolve(RemoteRecipeCache cache, string id, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        var document = cache.Documents.SingleOrDefault(item =>
            item.Kind == "recipes" && item.Id == id && item.Version == version)
            ?? throw new InvalidOperationException("Cette version exacte est absente du cache de l’instance configurée.");
        var json = document.Document.GetRawText();
        var recipe = RemoteRecipePolicy.LoadInline(json);
        if (recipe.Id != document.Id || recipe.Version != document.Version)
            throw new InvalidDataException("L’identité du document ne correspond pas à celle du cache.");
        var source = new RemoteRecipeSource(cache.Origin, id, version, document.Revision,
            RemoteRecipePolicy.Hash(Encoding.UTF8.GetBytes(json)));
        return (new RemoteRecipePin(source, RemoteRecipePolicy.Hash(RecipeLoader.Serialize(recipe))), recipe);
    }

    private RemoteRecipePreview Describe(string operation, RemoteRecipeCache cache, RemoteRecipePin pin,
        RecipeDefinition recipe, string projectName, string outputDirectory)
    {
        var plan = RemoteRecipePolicy.CreatePlan(recipe, projectName, outputDirectory);
        ValidateDestination(plan);
        var preview = new RemoteRecipePreview(operation, pin.Source, cache.Sha256, cache.Cursor, pin.Id, pin.RecipeSha256,
            plan.ProjectName, plan.TargetPath, RemoteRecipePolicy.CompleteFiles(plan),
            operation == "import" ? store.DescribeRemotePinPaths(pin) : plan.Files.Select(file => Path.Combine(plan.TargetPath, file.Path)).ToArray(),
            plan.Commands, plan.Tools, plan.Modules, plan.Packages, plan.Variables, plan.NetworkAccesses,
            plan.Risks.Concat([new PlannedRisk(
                "Contenu distant non fiable : SHA-256 identifie les données, sans garantir leur innocuité. Aucun processus ni accès réseau pendant la génération ; ne lancez pas ensuite ces fichiers sans revue.")]).ToArray(),
            "");
        return preview with
        {
            ConfirmationSha256 = RemoteRecipePolicy.Hash(JsonSerializer.SerializeToUtf8Bytes(preview))
        };
    }

    private static void ValidateDestination(ProjectGenerationPlan plan)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(plan.TargetPath)!);
        if (!directory.Exists) throw new DirectoryNotFoundException("Le dossier parent doit exister.");
        for (var current = directory; current is not null; current = current.Parent)
        {
            if (current.LinkTarget is not null || (current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("La destination ne peut pas traverser un lien symbolique.");
        }
        try
        {
            _ = File.GetAttributes(plan.TargetPath);
        }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        throw new IOException("La destination existe déjà ; aucun écrasement n’est autorisé.");
    }

    private static void RequireConfirmation(RemoteRecipePreview preview, bool confirmed, string expected, string operation)
    {
        if (!confirmed || preview.Operation != operation || !RemoteRecipePolicy.IsHash(expected)
            || !string.Equals(expected, preview.ConfirmationSha256, StringComparison.Ordinal))
            throw new InvalidOperationException("Confirmation explicite et empreinte attendue du plan obligatoires.");
    }

    private static void RequireUnchanged(RemoteRecipePreview previous, RemoteRecipePreview current)
    {
        if (previous.ConfirmationSha256 != current.ConfirmationSha256)
            throw new InvalidOperationException("Le cache, la source ou le plan a changé ; affichez le nouveau plan et confirmez à nouveau.");
    }
}

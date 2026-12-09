namespace FrameForge.Infrastructure;

public sealed record LocalServicePort(string Name, int ContainerPort, string Protocol);

public sealed class LocalServiceDefinition
{
    internal LocalServiceDefinition(
        string id,
        string name,
        string description,
        string image,
        string imageSource,
        string license,
        string licenseSource,
        string[] knownLinuxArchitectures,
        LocalServicePort[] ports)
    {
        Id = id;
        Name = name;
        Description = description;
        Image = image;
        ImageSource = imageSource;
        License = license;
        LicenseSource = licenseSource;
        KnownLinuxArchitectures = Array.AsReadOnly((string[])knownLinuxArchitectures.Clone());
        Ports = Array.AsReadOnly((LocalServicePort[])ports.Clone());
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public string Image { get; }
    public string ImageSource { get; }
    public string License { get; }
    public string LicenseSource { get; }

    // This is a known subset of published Linux architectures, not an exhaustive compatibility claim.
    public IReadOnlyList<string> KnownLinuxArchitectures { get; }

    // Container ports are informational; no host binding or launch configuration is implied.
    public IReadOnlyList<LocalServicePort> Ports { get; }
}

public static class LocalServiceCatalog
{
    private static readonly IReadOnlyList<LocalServiceDefinition> Services = Array.AsReadOnly(
        new[]
        {
            new LocalServiceDefinition(
                "postgresql",
                "PostgreSQL",
                "Base de données PostgreSQL locale.",
                "postgres:19.0-bookworm@sha256:f8b826440669ad283328d2ac8326682539eddd91867904ad5abf4ec19269d241",
                "https://hub.docker.com/_/postgres/",
                "PostgreSQL License",
                "https://www.postgresql.org/about/licence/",
                ["amd64", "arm64"],
                [new LocalServicePort("PostgreSQL", 5432, "tcp")]),
            new LocalServiceDefinition(
                "redis",
                "Redis",
                "Base de données Redis OSS locale.",
                "redis:7.2.17-bookworm@sha256:8ee762cfc4d740ebe5f1371b108487a129cf5fd68b40156d183fc17f0ae512dc",
                "https://hub.docker.com/v2/repositories/library/redis/tags/7.2.17-bookworm",
                "BSD-3-Clause",
                "https://github.com/redis/redis/blob/83937c51afb53e1c69661c8e1533e0e19b896fe1/COPYING",
                ["amd64", "arm/v7", "arm64/v8", "386", "ppc64le"],
                [new LocalServicePort("Redis", 6379, "tcp")]),
            new LocalServiceDefinition(
                "mailpit",
                "Mailpit",
                "Serveur SMTP de test et interface de consultation des messages.",
                "axllent/mailpit:v1.34.1@sha256:1c0beb8db617aa61841cfcbb166529a6c246f606059038e3b0bf08d609fbfb3d",
                "https://hub.docker.com/r/axllent/mailpit",
                "MIT",
                "https://github.com/axllent/mailpit/blob/develop/LICENSE",
                ["amd64", "arm64", "386"],
                [new LocalServicePort("SMTP", 1025, "tcp"), new LocalServicePort("Interface web", 8025, "tcp")])
        });

    public static IReadOnlyList<LocalServiceDefinition> List() => Services;

    public static LocalServiceDefinition? Find(string? id) =>
        Services.FirstOrDefault(service => string.Equals(service.Id, id, StringComparison.Ordinal));
}

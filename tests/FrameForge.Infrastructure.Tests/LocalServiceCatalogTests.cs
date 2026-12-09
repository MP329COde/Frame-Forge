using FrameForge.Infrastructure;

namespace FrameForge.Infrastructure.Tests;

public sealed class LocalServiceCatalogTests
{
    [Fact]
    public void List_ProvidesOnlyThePinnedServicesAndTheirSources()
    {
        var services = LocalServiceCatalog.List();

        Assert.Equal(["postgresql", "redis", "mailpit"], services.Select(service => service.Id));
        var postgres = Assert.Single(services, service => service.Id == "postgresql");
        Assert.Equal("postgres:19.0-bookworm@sha256:f8b826440669ad283328d2ac8326682539eddd91867904ad5abf4ec19269d241", postgres.Image);
        Assert.Equal("https://hub.docker.com/_/postgres/", postgres.ImageSource);
        Assert.Equal("PostgreSQL License", postgres.License);
        Assert.Equal("https://www.postgresql.org/about/licence/", postgres.LicenseSource);
        Assert.Equal(["amd64", "arm64"], postgres.KnownLinuxArchitectures);
        Assert.Equal(new LocalServicePort("PostgreSQL", 5432, "tcp"), Assert.Single(postgres.Ports));

        var redis = Assert.Single(services, service => service.Id == "redis");
        Assert.Equal("redis:7.2.17-bookworm@sha256:8ee762cfc4d740ebe5f1371b108487a129cf5fd68b40156d183fc17f0ae512dc", redis.Image);
        Assert.Equal("BSD-3-Clause", redis.License);
        Assert.Equal("https://github.com/redis/redis/blob/83937c51afb53e1c69661c8e1533e0e19b896fe1/COPYING", redis.LicenseSource);
        Assert.Equal(["amd64", "arm/v7", "arm64/v8", "386", "ppc64le"], redis.KnownLinuxArchitectures);
        Assert.Equal(new LocalServicePort("Redis", 6379, "tcp"), Assert.Single(redis.Ports));

        var mailpit = Assert.Single(services, service => service.Id == "mailpit");
        Assert.Equal("axllent/mailpit:v1.34.1@sha256:1c0beb8db617aa61841cfcbb166529a6c246f606059038e3b0bf08d609fbfb3d", mailpit.Image);
        Assert.Equal("https://hub.docker.com/r/axllent/mailpit", mailpit.ImageSource);
        Assert.Equal("MIT", mailpit.License);
        Assert.Equal("https://github.com/axllent/mailpit/blob/develop/LICENSE", mailpit.LicenseSource);
        Assert.Equal(["amd64", "arm64", "386"], mailpit.KnownLinuxArchitectures);
        Assert.Equal(
            [new LocalServicePort("SMTP", 1025, "tcp"), new LocalServicePort("Interface web", 8025, "tcp")],
            mailpit.Ports);
    }

    [Fact]
    public void Find_RequiresAnExactKnownId()
    {
        Assert.Same(LocalServiceCatalog.List()[0], LocalServiceCatalog.Find("postgresql"));
        Assert.Same(LocalServiceCatalog.List()[1], LocalServiceCatalog.Find("redis"));
        Assert.Same(LocalServiceCatalog.List()[2], LocalServiceCatalog.Find("mailpit"));
        Assert.Null(LocalServiceCatalog.Find(null));
        Assert.Null(LocalServiceCatalog.Find("PostgreSQL"));
        Assert.Null(LocalServiceCatalog.Find("minio"));
        Assert.Null(LocalServiceCatalog.Find("mailpit\n"));
    }

    [Fact]
    public void CatalogAndNestedCollectionsCannotBeMutated()
    {
        var services = LocalServiceCatalog.List();
        var service = services[0];

        Assert.Throws<NotSupportedException>(() => ((IList<LocalServiceDefinition>)services).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<string>)service.KnownLinuxArchitectures).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<LocalServicePort>)service.Ports).Clear());
        Assert.Same(service, LocalServiceCatalog.Find("postgresql"));
    }

    [Theory]
    [InlineData("docker", "run")]
    [InlineData("docker", "pull")]
    [InlineData("docker", "stop")]
    [InlineData("docker", "rm")]
    [InlineData("podman", "run")]
    [InlineData("podman", "pull")]
    [InlineData("podman", "stop")]
    [InlineData("podman", "rm")]
    public void CatalogDoesNotAuthorizeContainerMutation(string runtime, string action)
    {
        var image = LocalServiceCatalog.List()[0].Image;

        Assert.Throws<ArgumentException>(() => ProcessCommandResolver.Resolve(runtime, [action, image]));
    }
}

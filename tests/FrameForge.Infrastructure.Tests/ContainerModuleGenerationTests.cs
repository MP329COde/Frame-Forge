using FrameForge.Core;
using FrameForge.Infrastructure;
using YamlDotNet.RepresentationModel;

namespace FrameForge.Infrastructure.Tests;

public sealed class ContainerModuleGenerationTests
{
    [Fact]
    public async Task GenerateAsync_DockerWithTestsIncludesBuildConfigurationAndExcludesCommonSecrets()
    {
        var root = Path.Combine(AppContext.BaseDirectory, $"container-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan(
                "asp-net-core", "ContainerApi", root, ["db", "docker", "tests"]);
            Assert.True(plan.ModuleResolutionSucceeded);
            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"))
                .GenerateAsync(plan);
            var dockerfile = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, "Dockerfile"));
            var dockerignore = await File.ReadAllTextAsync(Path.Combine(result.ProjectPath, ".dockerignore"));

            Assert.True(File.Exists(Path.Combine(result.ProjectPath, "Directory.Build.targets")));
            Assert.True(dockerfile.IndexOf("COPY . .", StringComparison.Ordinal)
                < dockerfile.IndexOf("dotnet restore", StringComparison.Ordinal));
            Assert.Contains("dotnet publish \"./ContainerApi.csproj\"", dockerfile, StringComparison.Ordinal);
            Assert.Contains("USER $APP_UID", dockerfile, StringComparison.Ordinal);
            foreach (var pattern in new[] { "**/.env", "**/.env.*", "**/*.pfx", "**/*.key", "**/secrets.json", "**/appsettings.Development.json" })
            {
                Assert.Contains(pattern + "\n", dockerignore, StringComparison.Ordinal);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task GenerateAsync_KubernetesIncludesDockerAndMatchingLocalDeploymentAndService()
    {
        var root = Path.Combine(AppContext.BaseDirectory, $"container-generation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var plan = ProjectGenerationPlanner.CreatePlan("asp-net-core", "ExampleApi", root, ["kubernetes"]);
            Assert.True(plan.ModuleResolutionSucceeded);
            Assert.Contains(plan.Files, file => file.Path == "Dockerfile");
            var result = await new LocalProjectGenerator(Path.Combine(AppContext.BaseDirectory, "global.json"))
                .GenerateAsync(plan);
            var directory = Path.Combine(result.ProjectPath, "kubernetes");
            var deployment = LoadYaml(Path.Combine(directory, "deployment.yaml"));
            var service = LoadYaml(Path.Combine(directory, "service.yaml"));
            var readme = await File.ReadAllTextAsync(Path.Combine(directory, "README.md"));
            var deploymentSpec = Mapping(deployment, "spec");
            var selector = Mapping(Mapping(deploymentSpec, "selector"), "matchLabels");
            var template = Mapping(deploymentSpec, "template");
            var labels = Mapping(Mapping(template, "metadata"), "labels");
            var pod = Mapping(template, "spec");
            var security = Mapping(pod, "securityContext");
            var container = Assert.IsType<YamlMappingNode>(Assert.Single(
                Assert.IsType<YamlSequenceNode>(pod["containers"]).Children));
            var ports = Assert.IsType<YamlSequenceNode>(container["ports"]);
            var containerPort = Assert.IsType<YamlMappingNode>(Assert.Single(ports.Children));
            var serviceSpec = Mapping(service, "spec");
            var servicePort = Assert.IsType<YamlMappingNode>(Assert.Single(
                Assert.IsType<YamlSequenceNode>(serviceSpec["ports"]).Children));
            var image = Scalar(container, "image");

            Assert.Equal("apps/v1", Scalar(deployment, "apiVersion"));
            Assert.Equal("Deployment", Scalar(deployment, "kind"));
            Assert.Equal("v1", Scalar(service, "apiVersion"));
            Assert.Equal("Service", Scalar(service, "kind"));
            Assert.Equal(Scalar(selector, "app"), Scalar(labels, "app"));
            Assert.Equal(Scalar(labels, "app"), Scalar(Mapping(serviceSpec, "selector"), "app"));
            Assert.Equal(Scalar(containerPort, "name"), Scalar(servicePort, "targetPort"));
            Assert.Equal("8080", Scalar(containerPort, "containerPort"));
            Assert.Equal("ClusterIP", Scalar(serviceSpec, "type"));
            Assert.Equal("Never", Scalar(container, "imagePullPolicy"));
            Assert.NotNull(image);
            Assert.EndsWith(":local", image, StringComparison.Ordinal);
            Assert.Contains($"docker build -t {image} .", readme, StringComparison.Ordinal);
            Assert.Equal("true", Scalar(security, "runAsNonRoot"));
            Assert.Equal("1654", Scalar(security, "runAsUser"));
            Assert.Equal("1654", Scalar(security, "runAsGroup"));
            Assert.Equal("true", Scalar(Mapping(container, "securityContext"), "readOnlyRootFilesystem"));
            Assert.Equal("false", Scalar(Mapping(container, "securityContext"), "allowPrivilegeEscalation"));
            Assert.Equal("false", Scalar(pod, "automountServiceAccountToken"));
            Assert.False(pod.Children.ContainsKey(new YamlScalarNode("volumes")));
            Assert.False(pod.Children.ContainsKey(new YamlScalarNode("hostNetwork")));
            Assert.False(containerPort.Children.ContainsKey(new YamlScalarNode("hostPort")));
            Assert.False(container.Children.ContainsKey(new YamlScalarNode("envFrom")));
            Assert.False(container.Children.ContainsKey(new YamlScalarNode("env")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static YamlMappingNode LoadYaml(string path)
    {
        using var reader = File.OpenText(path);
        var stream = new YamlStream();
        stream.Load(reader);
        return Assert.IsType<YamlMappingNode>(Assert.Single(stream.Documents).RootNode);
    }

    private static YamlMappingNode Mapping(YamlMappingNode node, string key) =>
        Assert.IsType<YamlMappingNode>(node[key]);

    private static string? Scalar(YamlMappingNode node, string key) =>
        Assert.IsType<YamlScalarNode>(node[key]).Value;
}

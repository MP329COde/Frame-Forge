using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Services;

public interface IProjectGenerationService
{
    public Task<ProjectGenerationResult> GenerateAsync(
        ProjectGenerationPlan plan,
        bool allowNetwork,
        CancellationToken cancellationToken);
}

public sealed class LocalProjectGenerationService(LocalProjectGenerator generator) : IProjectGenerationService
{
    public Task<ProjectGenerationResult> GenerateAsync(
        ProjectGenerationPlan plan,
        bool allowNetwork,
        CancellationToken cancellationToken) =>
        generator.GenerateAsync(plan, allowNetwork, cancellationToken);
}

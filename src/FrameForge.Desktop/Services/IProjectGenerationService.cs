using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Services;

public interface IProjectGenerationService
{
    public Task<ProjectGenerationResult> GenerateAsync(
        ProjectGenerationPlan plan,
        bool allowNetwork,
        CancellationToken cancellationToken,
        IProgress<ProjectGenerationOutput>? progress = null);
}

public sealed class LocalProjectGenerationService(LocalProjectGenerator generator) : IProjectGenerationService
{
    public Task<ProjectGenerationResult> GenerateAsync(
        ProjectGenerationPlan plan,
        bool allowNetwork,
        CancellationToken cancellationToken,
        IProgress<ProjectGenerationOutput>? progress = null) =>
        generator.GenerateAsync(plan, allowNetwork, cancellationToken, progress);
}

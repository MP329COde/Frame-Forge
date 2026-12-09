using FrameForge.Core;
using FrameForge.Infrastructure;

namespace FrameForge.Desktop.Services;

public sealed class ActivityJournalFailureEventArgs(
    Guid operationId,
    ActivityEventKind eventKind,
    string errorType) : EventArgs
{
    public Guid OperationId { get; } = operationId;

    public ActivityEventKind EventKind { get; } = eventKind;

    public string ErrorType { get; } = errorType;
}

public sealed class AuditedProjectGenerationService(
    IProjectGenerationService inner,
    IActivityStore activityStore) : IProjectGenerationService
{
    private ActivityJournalFailureEventArgs? lastJournalFailure;

    public event EventHandler<ActivityJournalFailureEventArgs>? JournalFailure;

    public ActivityJournalFailureEventArgs? LastJournalFailure =>
        Volatile.Read(ref lastJournalFailure);

    public async Task<ProjectGenerationResult> GenerateAsync(
        ProjectGenerationPlan plan,
        bool allowNetwork,
        CancellationToken cancellationToken,
        IProgress<ProjectGenerationOutput>? progress = null)
    {
        var operationId = Guid.NewGuid();
        await RecordBestEffortAsync(operationId, ActivityEventKind.Started);

        try
        {
            var result = await inner.GenerateAsync(plan, allowNetwork, cancellationToken, progress);
            await RecordBestEffortAsync(operationId, ActivityEventKind.Completed);
            return result;
        }
        catch (OperationCanceledException)
        {
            await RecordBestEffortAsync(operationId, ActivityEventKind.Cancelled);
            throw;
        }
        catch
        {
            await RecordBestEffortAsync(operationId, ActivityEventKind.Failed);
            throw;
        }
    }

    private async Task RecordBestEffortAsync(Guid operationId, ActivityEventKind eventKind)
    {
        try
        {
            await activityStore.RecordAsync(
                new ActivityEvent(operationId, eventKind, DateTimeOffset.UtcNow),
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            var failure = new ActivityJournalFailureEventArgs(
                operationId,
                eventKind,
                exception.GetType().Name);
            Volatile.Write(ref lastJournalFailure, failure);
            var handlers = JournalFailure;
            if (handlers is null)
            {
                return;
            }

            foreach (EventHandler<ActivityJournalFailureEventArgs> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(this, failure);
                }
                catch
                {
                    // Journal diagnostics must never change the generation outcome.
                }
            }
        }
    }
}

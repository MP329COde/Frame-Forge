namespace FrameForge.Core;

public interface ISecretStore
{
    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default);

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}

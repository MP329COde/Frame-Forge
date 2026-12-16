namespace FrameForge.Infrastructure;

public sealed record RemoteRecipeCache(
    string Origin, long Cursor, string Sha256, IReadOnlyList<InstanceDocument> Documents);

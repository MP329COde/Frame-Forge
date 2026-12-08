namespace FrameForge.Server;

internal static class Program
{
    public static async Task Main(string[] args)
    {
        await using var app = ServerApplication.Create(args);
        await app.RunAsync();
    }
}

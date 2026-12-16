namespace FrameForge.Server;

internal static class Program
{
    public static async Task Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "admin", StringComparison.Ordinal))
        {
            Environment.ExitCode = await ServerAdminCommand.ExecuteAsync(args[1..]);
            return;
        }

        await using var app = ServerApplication.Create(args);
        await app.RunAsync();
    }
}

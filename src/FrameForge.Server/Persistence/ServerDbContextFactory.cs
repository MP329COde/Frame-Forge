using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FrameForge.Server.Persistence;

public sealed class ServerDbContextFactory : IDesignTimeDbContextFactory<ServerDbContext>
{
    public ServerDbContext CreateDbContext(string[] args)
    {
        var storage = new ServerStorageOptions(
            Environment.GetEnvironmentVariable("FrameForge__DataDirectory"),
            Directory.GetCurrentDirectory());
        var options = new DbContextOptionsBuilder<ServerDbContext>().UseSqlite(storage.ConnectionString).Options;
        return new ServerDbContext(options);
    }
}

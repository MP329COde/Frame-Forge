using Microsoft.EntityFrameworkCore;

namespace FrameForge.Server.Persistence;

public sealed class ServerDbContext(DbContextOptions<ServerDbContext> options) : DbContext(options)
{
    public DbSet<StoredFramework> Frameworks => Set<StoredFramework>();

    public DbSet<StoredRecipe> Recipes => Set<StoredRecipe>();

    public DbSet<CatalogImport> CatalogImports => Set<CatalogImport>();

    public DbSet<ServerAccessKey> AccessKeys => Set<ServerAccessKey>();

    public DbSet<ServerAuditEntry> AuditEntries => Set<ServerAuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StoredFramework>(entity =>
        {
            entity.HasKey(framework => framework.Id);
            entity.Property(framework => framework.Id).UseCollation("NOCASE");
            entity.Property(framework => framework.Json).IsRequired();
        });
        modelBuilder.Entity<StoredRecipe>(entity =>
        {
            entity.HasKey(recipe => recipe.Id);
            entity.Property(recipe => recipe.Id).UseCollation("NOCASE");
            entity.Property(recipe => recipe.FrameworkId).UseCollation("NOCASE").IsRequired();
            entity.Property(recipe => recipe.Version).IsRequired();
            entity.Property(recipe => recipe.Json).IsRequired();
            entity.HasOne<StoredFramework>().WithMany().HasForeignKey(recipe => recipe.FrameworkId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<CatalogImport>().HasKey(import => import.Source);
        modelBuilder.Entity<ServerAccessKey>(entity =>
        {
            entity.HasKey(key => key.Id);
            entity.Property(key => key.Name).IsRequired();
            entity.Property(key => key.TokenHash).IsRequired();
            entity.Property(key => key.Scopes).IsRequired();
            entity.Property(key => key.CreatedAtUtc).IsRequired();
        });
        modelBuilder.Entity<ServerAuditEntry>(entity =>
        {
            entity.HasKey(entry => entry.Id);
            entity.Property(entry => entry.Action).IsRequired();
            entity.Property(entry => entry.Scope).IsRequired();
            entity.Property(entry => entry.OccurredAtUtc).IsRequired();
        });
    }
}

public sealed class StoredFramework
{
    public required string Id { get; set; }

    public int Position { get; set; }

    public required string Json { get; set; }
}

public sealed class StoredRecipe
{
    public required string Id { get; set; }

    public required string FrameworkId { get; set; }

    public required string Version { get; set; }

    public int Position { get; set; }

    public required string Json { get; set; }
}

public sealed class CatalogImport
{
    public required string Source { get; set; }

    public DateTime ImportedAtUtc { get; set; }
}

public sealed class ServerAccessKey
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public required string TokenHash { get; set; }

    public required string Scopes { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? ExpiresAtUtc { get; set; }

    public DateTime? RevokedAtUtc { get; set; }
}

public sealed class ServerAuditEntry
{
    public long Id { get; set; }

    public string? KeyId { get; set; }

    public required string Action { get; set; }

    public required string Scope { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public bool Succeeded { get; set; }
}

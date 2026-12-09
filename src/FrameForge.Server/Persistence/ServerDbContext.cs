using Microsoft.EntityFrameworkCore;

namespace FrameForge.Server.Persistence;

public sealed class ServerDbContext(DbContextOptions<ServerDbContext> options) : DbContext(options)
{
    public DbSet<StoredFramework> Frameworks => Set<StoredFramework>();

    public DbSet<StoredRecipe> Recipes => Set<StoredRecipe>();

    public DbSet<CatalogImport> CatalogImports => Set<CatalogImport>();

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

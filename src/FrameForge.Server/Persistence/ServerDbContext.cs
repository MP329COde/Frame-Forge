using Microsoft.EntityFrameworkCore;

namespace FrameForge.Server.Persistence;

public sealed class ServerDbContext(DbContextOptions<ServerDbContext> options) : DbContext(options)
{
    public DbSet<StoredFramework> Frameworks => Set<StoredFramework>();

    public DbSet<StoredRecipe> Recipes => Set<StoredRecipe>();

    public DbSet<CatalogImport> CatalogImports => Set<CatalogImport>();

    public DbSet<ServerAccessKey> AccessKeys => Set<ServerAccessKey>();

    public DbSet<ServerAuditEntry> AuditEntries => Set<ServerAuditEntry>();

    public DbSet<SharedDocumentHead> DocumentHeads => Set<SharedDocumentHead>();

    public DbSet<SharedDocumentVersion> DocumentVersions => Set<SharedDocumentVersion>();

    public DbSet<SharedDocumentChange> DocumentChanges => Set<SharedDocumentChange>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StoredFramework>(entity =>
        {
            entity.HasKey(framework => framework.Id);
            if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
            {
                entity.Property(framework => framework.Id).UseCollation("NOCASE");
            }

            entity.Property(framework => framework.Json).IsRequired();
        });
        modelBuilder.Entity<StoredRecipe>(entity =>
        {
            entity.HasKey(recipe => recipe.Id);
            if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
            {
                entity.Property(recipe => recipe.Id).UseCollation("NOCASE");
                entity.Property(recipe => recipe.FrameworkId).UseCollation("NOCASE");
            }

            entity.Property(recipe => recipe.FrameworkId).IsRequired();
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
        modelBuilder.Entity<SharedDocumentHead>(entity =>
        {
            entity.HasKey(document => new { document.Kind, document.Id });
            entity.Property(document => document.Revision).IsConcurrencyToken();
            entity.Property(document => document.Version).IsRequired();
        });
        modelBuilder.Entity<SharedDocumentVersion>(entity =>
        {
            entity.HasKey(document => new { document.Kind, document.Id, document.Version });
            entity.HasIndex(document => new { document.Kind, document.Id, document.Revision }).IsUnique();
            entity.Property(document => document.Json).IsRequired();
        });
        modelBuilder.Entity<SharedDocumentChange>(entity =>
        {
            entity.HasKey(change => change.Sequence);
            entity.Property(change => change.Sequence).ValueGeneratedOnAdd();
            entity.Property(change => change.Kind).IsRequired();
            entity.Property(change => change.Id).IsRequired();
            entity.Property(change => change.Version).IsRequired();
        });
    }
}

public sealed class SharedDocumentHead
{
    public required string Kind { get; set; }
    public required string Id { get; set; }
    public required string Version { get; set; }
    public long Revision { get; set; }
    public bool Deleted { get; set; }
}

public sealed class SharedDocumentVersion
{
    public required string Kind { get; set; }
    public required string Id { get; set; }
    public required string Version { get; set; }
    public long Revision { get; set; }
    public required string Json { get; set; }
}

public sealed class SharedDocumentChange
{
    public long Sequence { get; set; }
    public required string Kind { get; set; }
    public required string Id { get; set; }
    public required string Version { get; set; }
    public long Revision { get; set; }
    public bool Deleted { get; set; }
    public string? Json { get; set; }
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

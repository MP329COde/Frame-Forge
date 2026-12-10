using FrameForge.Server;
using FrameForge.Server.Persistence;
using Microsoft.Data.Sqlite;
using System.Diagnostics;
using FrameForge.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace FrameForge.Server.Tests;

public sealed class ServerDatabaseBackupTests
{
    [Fact]
    public async Task LiveWalBackupAndRestorePreserveAllTablesAndCommittedData()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"backup-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var data = Path.Combine(root, "data");
            await using var app = ServerApplication.Create(["--FrameForge:DataDirectory", data, "--urls", "http://127.0.0.1:0"]);
            await app.StartAsync();
            try
            {
                var original = Path.Combine(data, "frameforge-server.db");
                using var connection = new SqliteConnection($"Data Source={original};Pooling=False");
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "PRAGMA journal_mode=WAL;";
                command.ExecuteScalar();
                command.CommandText = "INSERT INTO AccessKeys (Id,Name,TokenHash,Scopes,CreatedAtUtc) VALUES ('key','local','hash','read','2026-01-01'); INSERT INTO AuditEntries (Action,Scope,OccurredAtUtc,Succeeded) VALUES ('test','read','2026-01-01',1); INSERT INTO DocumentHeads (Kind,Id,Version,Revision,Deleted) VALUES ('test','backup-test','1.0.0',1,0); INSERT INTO DocumentVersions (Kind,Id,Version,Revision,Json) VALUES ('test','backup-test','1.0.0',1,'{}'); INSERT INTO DocumentChanges (Kind,Id,Version,Revision,Deleted,Json) VALUES ('test','backup-test','1.0.0',1,0,'{}');";
                command.ExecuteNonQuery();
                var snapshot = Path.Combine(root, "backup.db");
                command.CommandText = "BEGIN IMMEDIATE; INSERT INTO AuditEntries (Action,Scope,OccurredAtUtc,Succeeded) VALUES ('pending','read','2026-01-01',1);";
                command.ExecuteNonQuery();
                ServerDatabaseBackup.Copy(original, snapshot);
                command.CommandText = "ROLLBACK";
                command.ExecuteNonQuery();
                using (var snapshotConnection = new SqliteConnection($"Data Source={snapshot};Mode=ReadOnly;Pooling=False"))
                {
                    snapshotConnection.Open();
                    using var journalMode = snapshotConnection.CreateCommand();
                    journalMode.CommandText = "PRAGMA journal_mode";
                    Assert.Equal("delete", journalMode.ExecuteScalar());
                }

                var restored = Path.Combine(root, "restored.db");
                ServerDatabaseBackup.Copy(snapshot, restored);
                using var restoredConnection = new SqliteConnection($"Data Source={restored};Mode=ReadOnly;Pooling=False");
                restoredConnection.Open();
                foreach (var table in new[] { "AccessKeys", "AuditEntries", "Frameworks", "Recipes", "CatalogImports", "DocumentHeads", "DocumentVersions", "DocumentChanges", "__EFMigrationsHistory" })
                {
                    command.CommandText = $"SELECT count(*) FROM \"{table}\"";
                    var expected = command.ExecuteScalar();
                    using var restoredCommand = restoredConnection.CreateCommand();
                    restoredCommand.CommandText = command.CommandText;
                    Assert.Equal(expected, restoredCommand.ExecuteScalar());
                    Assert.True(Convert.ToInt64(expected) > 0);
                }

                using var values = restoredConnection.CreateCommand();
                values.CommandText = "SELECT TokenHash FROM AccessKeys WHERE Id='key'";
                Assert.Equal("hash", values.ExecuteScalar());
                values.CommandText = "SELECT Json FROM DocumentVersions WHERE Id='backup-test'";
                Assert.Equal("{}", values.ExecuteScalar());
                values.CommandText = "SELECT Json FROM DocumentChanges WHERE Id='backup-test'";
                Assert.Equal("{}", values.ExecuteScalar());
            }

            finally
            {
                await app.StopAsync();
            }
        }
        finally
        {
            TestCleanup.DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task AdminRejectsSqliteCommandsWithAnotherProvider()
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(typeof(ServerApplication).Assembly.Location);
        foreach (var argument in new[] { "admin", "database", "backup", "--destination", "unused.db" })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["FrameForge__DatabaseProvider"] = "PostgreSql";
        using var process = Process.Start(start)!;
        var error = await process.StandardError.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(2, process.ExitCode);
        Assert.Contains("SQLite", error, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesForeignEfDatabaseAndMissingFundamentalTables()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"backup-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "foreign.db");
            var destination = Path.Combine(root, "backup.db");
            using var connection = new SqliteConnection($"Data Source={source};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT PRIMARY KEY, "ProductVersion" TEXT NOT NULL);
                INSERT INTO "__EFMigrationsHistory" VALUES ('20260101000000_OtherApplication', '10.0.0');
                CREATE TABLE "CatalogImports" ("Id" TEXT);
                CREATE TABLE "Frameworks" ("Id" TEXT);
                CREATE TABLE "Recipes" ("Id" TEXT);
                """;
            command.ExecuteNonQuery();

            Assert.Throws<InvalidDataException>(() => ServerDatabaseBackup.Copy(source, destination));
            Assert.False(File.Exists(destination));

            command.CommandText = """
                INSERT INTO "__EFMigrationsHistory" VALUES ('20261209141319_InitialServerCatalog', '10.0.0');
                DROP TABLE "Recipes";
                """;
            command.ExecuteNonQuery();
            Assert.Throws<InvalidDataException>(() => ServerDatabaseBackup.Copy(source, destination));
            Assert.False(File.Exists(destination));
        }
        finally
        {
            TestCleanup.DeleteDirectory(root);
        }
    }

    [Fact]
    public async Task InitialServerMigrationCanBeBackedUpAndMigratedAfterRestore()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"backup-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "old.db");
            var destination = Path.Combine(root, "restored.db");
            var options = new DbContextOptionsBuilder<ServerDbContext>().UseSqlite($"Data Source={source};Pooling=False").Options;
            await using (var context = new ServerDbContext(options))
            {
                await context.GetService<IMigrator>().MigrateAsync("20261209141319_InitialServerCatalog");
                context.Frameworks.Add(new StoredFramework { Id = "legacy", Position = 0, Json = "{}" });
                await context.SaveChangesAsync();
            }

            ServerDatabaseBackup.Copy(source, destination);
            var restoredOptions = new DbContextOptionsBuilder<ServerDbContext>().UseSqlite($"Data Source={destination};Pooling=False").Options;
            await using var restored = new ServerDbContext(restoredOptions);
            await restored.Database.MigrateAsync();
            Assert.True(await restored.Frameworks.AnyAsync(item => item.Id == "legacy"));
            Assert.Empty(await restored.Database.GetPendingMigrationsAsync());
        }
        finally
        {
            TestCleanup.DeleteDirectory(root);
        }
    }

    [Fact]
    public void RefusesExistingDestinationsSidecarsAndInvalidSources()
    {
        var root = Path.Combine(Directory.GetCurrentDirectory(), $"backup-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "source.db");
            var destination = Path.Combine(root, "destination.db");
            File.WriteAllText(source, "invalid");
            Assert.Throws<IOException>(() => ServerDatabaseBackup.Copy(source, source + "-wal"));
            Assert.False(File.Exists(source + "-wal"));
            File.WriteAllText(destination, "keep");
            Assert.Throws<IOException>(() => ServerDatabaseBackup.Copy(source, destination));
            Assert.Equal("keep", File.ReadAllText(destination));
            File.Delete(destination);
            File.WriteAllText(destination + "-wal", "keep");
            Assert.Throws<IOException>(() => ServerDatabaseBackup.Copy(source, destination));
            Assert.Equal("keep", File.ReadAllText(destination + "-wal"));
            File.Delete(destination + "-wal");
            Assert.ThrowsAny<Exception>(() => ServerDatabaseBackup.Copy(source, destination));
            Assert.False(File.Exists(destination));
            Assert.Equal("invalid", File.ReadAllText(source));
            if (!OperatingSystem.IsWindows())
            {
                File.CreateSymbolicLink(destination, source);
                Assert.Throws<IOException>(() => ServerDatabaseBackup.Copy(source, destination));
                Assert.Equal("invalid", File.ReadAllText(source));
            }
        }
        finally
        {
            TestCleanup.DeleteDirectory(root);
        }
    }
}

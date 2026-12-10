using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FrameForge.Server.Persistence.Migrations;

/// <inheritdoc />
public partial class AddServerAccessControl : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var isPostgreSql = ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL";

        migrationBuilder.CreateTable(
            name: "AccessKeys",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                TokenHash = table.Column<string>(type: "TEXT", nullable: false),
                Scopes = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(
                    type: isPostgreSql ? "timestamp with time zone" : "TEXT", nullable: false),
                ExpiresAtUtc = table.Column<DateTime>(
                    type: isPostgreSql ? "timestamp with time zone" : "TEXT", nullable: true),
                RevokedAtUtc = table.Column<DateTime>(
                    type: isPostgreSql ? "timestamp with time zone" : "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AccessKeys", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AuditEntries",
            columns: table => new
            {
                Id = table.Column<long>(
                    type: isPostgreSql ? "bigint" : "INTEGER",
                    nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", isPostgreSql
                        ? NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        : null),
                KeyId = table.Column<string>(type: "TEXT", nullable: true),
                Action = table.Column<string>(type: "TEXT", nullable: false),
                Scope = table.Column<string>(type: "TEXT", nullable: false),
                OccurredAtUtc = table.Column<DateTime>(
                    type: isPostgreSql ? "timestamp with time zone" : "TEXT", nullable: false),
                Succeeded = table.Column<bool>(
                    type: isPostgreSql ? "boolean" : "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditEntries", x => x.Id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AuditEntries");
        migrationBuilder.DropTable(name: "AccessKeys");
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FrameForge.Server.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialServerCatalog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var isPostgreSql = ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL";

        migrationBuilder.CreateTable(
            name: "CatalogImports",
            columns: table => new
            {
                Source = table.Column<string>(type: "TEXT", nullable: false),
                ImportedAtUtc = table.Column<DateTime>(
                    type: isPostgreSql ? "timestamp with time zone" : "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CatalogImports", x => x.Source);
            });

        migrationBuilder.CreateTable(
            name: "Frameworks",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false,
                    collation: isPostgreSql ? null : "NOCASE"),
                Position = table.Column<int>(type: "INTEGER", nullable: false),
                Json = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Frameworks", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Recipes",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false,
                    collation: isPostgreSql ? null : "NOCASE"),
                FrameworkId = table.Column<string>(type: "TEXT", nullable: false,
                    collation: isPostgreSql ? null : "NOCASE"),
                Version = table.Column<string>(type: "TEXT", nullable: false),
                Position = table.Column<int>(type: "INTEGER", nullable: false),
                Json = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Recipes", x => x.Id);
                table.ForeignKey(
                    name: "FK_Recipes_Frameworks_FrameworkId",
                    column: x => x.FrameworkId,
                    principalTable: "Frameworks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Recipes_FrameworkId",
            table: "Recipes",
            column: "FrameworkId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CatalogImports");

        migrationBuilder.DropTable(
            name: "Recipes");

        migrationBuilder.DropTable(
            name: "Frameworks");
    }
}

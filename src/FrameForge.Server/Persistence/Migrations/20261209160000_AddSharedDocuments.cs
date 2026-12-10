using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace FrameForge.Server.Persistence.Migrations;

[DbContext(typeof(ServerDbContext))]
[Migration("20261209160000_AddSharedDocuments")]
public sealed partial class AddSharedDocuments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var isPostgreSql = ActiveProvider == "Npgsql.EntityFrameworkCore.PostgreSQL";

        migrationBuilder.CreateTable(
            name: "DocumentHeads",
            columns: table => new
            {
                Kind = table.Column<string>(type: "TEXT", nullable: false),
                Id = table.Column<string>(type: "TEXT", nullable: false),
                Version = table.Column<string>(type: "TEXT", nullable: false),
                Revision = table.Column<long>(type: isPostgreSql ? "bigint" : "INTEGER", nullable: false),
                Deleted = table.Column<bool>(
                    type: isPostgreSql ? "boolean" : "INTEGER", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_DocumentHeads", x => new { x.Kind, x.Id }));

        migrationBuilder.CreateTable(
            name: "DocumentVersions",
            columns: table => new
            {
                Kind = table.Column<string>(type: "TEXT", nullable: false),
                Id = table.Column<string>(type: "TEXT", nullable: false),
                Version = table.Column<string>(type: "TEXT", nullable: false),
                Revision = table.Column<long>(type: isPostgreSql ? "bigint" : "INTEGER", nullable: false),
                Json = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_DocumentVersions", x => new { x.Kind, x.Id, x.Version }));
        migrationBuilder.CreateIndex(
            name: "IX_DocumentVersions_Kind_Id_Revision",
            table: "DocumentVersions",
            columns: new[] { "Kind", "Id", "Revision" },
            unique: true);

        migrationBuilder.CreateTable(
            name: "DocumentChanges",
            columns: table => new
            {
                Sequence = table.Column<long>(type: isPostgreSql ? "bigint" : "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", !isPostgreSql)
                    .Annotation("Npgsql:ValueGenerationStrategy", isPostgreSql
                        ? NpgsqlValueGenerationStrategy.IdentityByDefaultColumn
                        : null),
                Kind = table.Column<string>(type: "TEXT", nullable: false),
                Id = table.Column<string>(type: "TEXT", nullable: false),
                Version = table.Column<string>(type: "TEXT", nullable: false),
                Revision = table.Column<long>(type: isPostgreSql ? "bigint" : "INTEGER", nullable: false),
                Deleted = table.Column<bool>(
                    type: isPostgreSql ? "boolean" : "INTEGER", nullable: false),
                Json = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_DocumentChanges", x => x.Sequence));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM \"CatalogImports\" WHERE \"Source\" = 'shared-documents-v1';");
        migrationBuilder.DropTable(name: "DocumentChanges");
        migrationBuilder.DropTable(name: "DocumentVersions");
        migrationBuilder.DropTable(name: "DocumentHeads");
    }
}

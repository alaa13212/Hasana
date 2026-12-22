using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddImportedDependencies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "subject_gid",
            table: "import_report_entries",
            type: "character varying(40)",
            maxLength: 40,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "waits_on",
            table: "import_report_entries",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_joined",
            table: "import_loads",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "join_failures",
            table: "import_loads",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "imported_dependencies",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                load_id = table.Column<long>(type: "bigint", nullable: false),
                source_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                source_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                blocking_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                blocking_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                blocked_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                blocked_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                type = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_imported_dependencies", x => x.id);
                table.ForeignKey(
                    name: "fk_imported_dependencies_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_imported_dependencies_load_id_blocking_gid_blocked_gid",
            table: "imported_dependencies",
            columns: new[] { "load_id", "blocking_gid", "blocked_gid" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "imported_dependencies");

        migrationBuilder.DropColumn(
            name: "subject_gid",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "waits_on",
            table: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "is_joined",
            table: "import_loads");

        migrationBuilder.DropColumn(
            name: "join_failures",
            table: "import_loads");
    }
}

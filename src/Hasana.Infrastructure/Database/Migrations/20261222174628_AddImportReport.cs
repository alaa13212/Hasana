using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddImportReport : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "has_plan",
            table: "raw_items",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "kind",
            table: "project_mappings",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.CreateTable(
            name: "import_report_entries",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                load_id = table.Column<long>(type: "bigint", nullable: false),
                kind = table.Column<int>(type: "integer", nullable: false),
                source_gid = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                source_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                date = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_import_report_entries", x => x.id);
                table.ForeignKey(
                    name: "fk_import_report_entries_import_loads_load_id",
                    column: x => x.load_id,
                    principalTable: "import_loads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_import_report_entries_load_id",
            table: "import_report_entries",
            column: "load_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "import_report_entries");

        migrationBuilder.DropColumn(
            name: "has_plan",
            table: "raw_items");

        migrationBuilder.DropColumn(
            name: "kind",
            table: "project_mappings");
    }
}

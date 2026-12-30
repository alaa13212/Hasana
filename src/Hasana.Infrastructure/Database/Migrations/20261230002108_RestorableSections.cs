using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class RestorableSections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "removed_section_id",
            table: "task_homes",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "removed_sections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false),
                project_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                earlier_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                task_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                folded_by_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                form_ids = table.Column<long[]>(type: "bigint[]", nullable: false),
                form_option_ids = table.Column<long[]>(type: "bigint[]", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_removed_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_removed_sections_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_task_homes_removed_section_id",
            table: "task_homes",
            column: "removed_section_id");

        migrationBuilder.CreateIndex(
            name: "ix_removed_sections_project_id",
            table: "removed_sections",
            column: "project_id");

        migrationBuilder.AddForeignKey(
            name: "fk_task_homes_removed_sections_removed_section_id",
            table: "task_homes",
            column: "removed_section_id",
            principalTable: "removed_sections",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_task_homes_removed_sections_removed_section_id",
            table: "task_homes");

        migrationBuilder.DropTable(
            name: "removed_sections");

        migrationBuilder.DropIndex(
            name: "ix_task_homes_removed_section_id",
            table: "task_homes");

        migrationBuilder.DropColumn(
            name: "removed_section_id",
            table: "task_homes");
    }
}

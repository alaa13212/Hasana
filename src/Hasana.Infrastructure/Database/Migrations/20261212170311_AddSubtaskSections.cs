using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddSubtaskSections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "section_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "subtask_sections",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_subtask_sections", x => x.id);
                table.ForeignKey(
                    name: "fk_subtask_sections_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_section_id",
            table: "tasks",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_subtask_sections_task_id_position",
            table: "subtask_sections",
            columns: new[] { "task_id", "position" });

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_subtask_sections_section_id",
            table: "tasks",
            column: "section_id",
            principalTable: "subtask_sections",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_tasks_subtask_sections_section_id",
            table: "tasks");

        migrationBuilder.DropTable(
            name: "subtask_sections");

        migrationBuilder.DropIndex(
            name: "ix_tasks_section_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "section_id",
            table: "tasks");
    }
}

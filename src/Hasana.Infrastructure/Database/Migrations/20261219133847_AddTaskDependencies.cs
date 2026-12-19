using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddTaskDependencies : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "dependencies",
            columns: table => new
            {
                blocking_task_id = table.Column<long>(type: "bigint", nullable: false),
                blocked_task_id = table.Column<long>(type: "bigint", nullable: false),
                type = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_dependencies", x => new { x.blocking_task_id, x.blocked_task_id });
                table.ForeignKey(
                    name: "fk_dependencies_tasks_blocked_task_id",
                    column: x => x.blocked_task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_dependencies_tasks_blocking_task_id",
                    column: x => x.blocking_task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_dependencies_blocked_task_id",
            table: "dependencies",
            column: "blocked_task_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "dependencies");
    }
}

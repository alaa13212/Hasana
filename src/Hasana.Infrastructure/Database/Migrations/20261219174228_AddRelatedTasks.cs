using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddRelatedTasks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "related_tasks",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                related_id = table.Column<long>(type: "bigint", nullable: false),
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_related_tasks", x => new { x.task_id, x.related_id });
                table.ForeignKey(
                    name: "fk_related_tasks_tasks_related_id",
                    column: x => x.related_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_related_tasks_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_related_tasks_id",
            table: "related_tasks",
            column: "id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_related_tasks_related_id",
            table: "related_tasks",
            column: "related_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "related_tasks");
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddAssignment : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_lead_only",
            table: "teams",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "assignee_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_tasks_assignee_id",
            table: "tasks",
            column: "assignee_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_people_assignee_id",
            table: "tasks",
            column: "assignee_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_assignee_id",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_tasks_assignee_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "is_lead_only",
            table: "teams");

        migrationBuilder.DropColumn(
            name: "assignee_id",
            table: "tasks");
    }
}

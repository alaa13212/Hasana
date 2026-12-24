using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddTaskActivityAssignees : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "assignee_id",
            table: "task_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "assignee_team_id",
            table: "task_activities",
            type: "bigint",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "assignee_id",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "assignee_team_id",
            table: "task_activities");
    }
}

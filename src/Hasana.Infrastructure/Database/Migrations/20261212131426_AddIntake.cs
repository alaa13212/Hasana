using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddIntake : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "assignee_team_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "requester_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "suggested_assignee_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.Sql("UPDATE tasks SET assignee_team_id = projects.team_id FROM projects WHERE projects.id = tasks.project_id AND tasks.assignee_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_assignee_team_id_assignee_id",
            table: "tasks",
            columns: new[] { "assignee_team_id", "assignee_id" });

        migrationBuilder.CreateIndex(
            name: "ix_tasks_requester_id",
            table: "tasks",
            column: "requester_id");

        migrationBuilder.CreateIndex(
            name: "ix_tasks_suggested_assignee_id",
            table: "tasks",
            column: "suggested_assignee_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_people_requester_id",
            table: "tasks",
            column: "requester_id",
            principalTable: "people",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_people_suggested_assignee_id",
            table: "tasks",
            column: "suggested_assignee_id",
            principalTable: "people",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_teams_assignee_team_id",
            table: "tasks",
            column: "assignee_team_id",
            principalTable: "teams",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_requester_id",
            table: "tasks");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_suggested_assignee_id",
            table: "tasks");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_teams_assignee_team_id",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_tasks_assignee_team_id_assignee_id",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_tasks_requester_id",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_tasks_suggested_assignee_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "assignee_team_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "requester_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "suggested_assignee_id",
            table: "tasks");
    }
}

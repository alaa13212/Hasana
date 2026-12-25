using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class KeepDraftsOfUpdatesAndVerdicts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_drafts_author_id_task_id",
            table: "drafts");

        migrationBuilder.AddColumn<bool>(
            name: "is_mentioned_in_answer",
            table: "inbox_items",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<long>(
            name: "task_id",
            table: "drafts",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "deliverable_id",
            table: "drafts",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "goal_id",
            table: "drafts",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "goal_status",
            table: "drafts",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "next_steps",
            table: "drafts",
            type: "character varying(100000)",
            maxLength: 100000,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "drafts",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "status_update_id",
            table: "drafts",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "title",
            table: "drafts",
            type: "character varying(200)",
            maxLength: 200,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<int>(
            name: "value",
            table: "drafts",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_drafts_author_id_task_id_project_id_goal_id_status_update_i",
            table: "drafts",
            columns: new[] { "author_id", "task_id", "project_id", "goal_id", "status_update_id", "deliverable_id" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_drafts_deliverable_id",
            table: "drafts",
            column: "deliverable_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_goal_id",
            table: "drafts",
            column: "goal_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_project_id",
            table: "drafts",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_drafts_status_update_id",
            table: "drafts",
            column: "status_update_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_drafts_one_place",
            table: "drafts",
            sql: "num_nonnulls(task_id, project_id, goal_id, status_update_id, deliverable_id) = 1");

        migrationBuilder.AddForeignKey(
            name: "fk_drafts_deliverables_deliverable_id",
            table: "drafts",
            column: "deliverable_id",
            principalTable: "deliverables",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_drafts_goals_goal_id",
            table: "drafts",
            column: "goal_id",
            principalTable: "goals",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_drafts_projects_project_id",
            table: "drafts",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_drafts_status_updates_status_update_id",
            table: "drafts",
            column: "status_update_id",
            principalTable: "status_updates",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_drafts_deliverables_deliverable_id",
            table: "drafts");

        migrationBuilder.DropForeignKey(
            name: "fk_drafts_goals_goal_id",
            table: "drafts");

        migrationBuilder.DropForeignKey(
            name: "fk_drafts_projects_project_id",
            table: "drafts");

        migrationBuilder.DropForeignKey(
            name: "fk_drafts_status_updates_status_update_id",
            table: "drafts");

        migrationBuilder.DropIndex(
            name: "ix_drafts_author_id_task_id_project_id_goal_id_status_update_i",
            table: "drafts");

        migrationBuilder.DropIndex(
            name: "ix_drafts_deliverable_id",
            table: "drafts");

        migrationBuilder.DropIndex(
            name: "ix_drafts_goal_id",
            table: "drafts");

        migrationBuilder.DropIndex(
            name: "ix_drafts_project_id",
            table: "drafts");

        migrationBuilder.DropIndex(
            name: "ix_drafts_status_update_id",
            table: "drafts");

        migrationBuilder.DropCheckConstraint(
            name: "ck_drafts_one_place",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "is_mentioned_in_answer",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "deliverable_id",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "goal_id",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "goal_status",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "next_steps",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "status_update_id",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "title",
            table: "drafts");

        migrationBuilder.DropColumn(
            name: "value",
            table: "drafts");

        migrationBuilder.AlterColumn<long>(
            name: "task_id",
            table: "drafts",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_drafts_author_id_task_id",
            table: "drafts",
            columns: new[] { "author_id", "task_id" },
            unique: true);
    }
}

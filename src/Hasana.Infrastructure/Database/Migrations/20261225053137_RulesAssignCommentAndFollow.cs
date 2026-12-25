using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class RulesAssignCommentAndFollow : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "cause_id",
            table: "status_changes",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "comment",
            table: "rule_run_actions",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<long[]>(
            name: "follower_ids",
            table: "rule_run_actions",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long>(
            name: "person_id",
            table: "rule_run_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "roles",
            table: "rule_run_actions",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<long>(
            name: "team_id",
            table: "rule_run_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "comment",
            table: "rule_actions",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<long[]>(
            name: "follower_ids",
            table: "rule_actions",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long>(
            name: "person_id",
            table: "rule_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "roles",
            table: "rule_actions",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<long>(
            name: "team_id",
            table: "rule_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "cause_id",
            table: "inbox_items",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "rule_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "cause_id",
            table: "date_changes",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "rule_id",
            table: "comments",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "cause_id",
            table: "assignment_changes",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "stopped_followers",
            columns: table => new
            {
                task_id = table.Column<long>(type: "bigint", nullable: false),
                person_id = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_stopped_followers", x => new { x.task_id, x.person_id });
                table.ForeignKey(
                    name: "fk_stopped_followers_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_stopped_followers_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_person_id",
            table: "rule_run_actions",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_team_id",
            table: "rule_run_actions",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_person_id",
            table: "rule_actions",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_team_id",
            table: "rule_actions",
            column: "team_id");

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_cause_id_task_id",
            table: "inbox_items",
            columns: new[] { "cause_id", "task_id" });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_rule_id",
            table: "inbox_items",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_comments_rule_id",
            table: "comments",
            column: "rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_stopped_followers_person_id",
            table: "stopped_followers",
            column: "person_id");

        migrationBuilder.AddForeignKey(
            name: "fk_comments_rules_rule_id",
            table: "comments",
            column: "rule_id",
            principalTable: "rules",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_inbox_items_rules_rule_id",
            table: "inbox_items",
            column: "rule_id",
            principalTable: "rules",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_people_person_id",
            table: "rule_actions",
            column: "person_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_teams_team_id",
            table: "rule_actions",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_people_person_id",
            table: "rule_run_actions",
            column: "person_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_teams_team_id",
            table: "rule_run_actions",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_comments_rules_rule_id",
            table: "comments");

        migrationBuilder.DropForeignKey(
            name: "fk_inbox_items_rules_rule_id",
            table: "inbox_items");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_people_person_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_teams_team_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_people_person_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_teams_team_id",
            table: "rule_run_actions");

        migrationBuilder.DropTable(
            name: "stopped_followers");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_person_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_team_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_person_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_team_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_cause_id_task_id",
            table: "inbox_items");

        migrationBuilder.DropIndex(
            name: "ix_inbox_items_rule_id",
            table: "inbox_items");

        migrationBuilder.DropIndex(
            name: "ix_comments_rule_id",
            table: "comments");

        migrationBuilder.DropColumn(
            name: "cause_id",
            table: "status_changes");

        migrationBuilder.DropColumn(
            name: "comment",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "follower_ids",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "person_id",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "roles",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "team_id",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "comment",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "follower_ids",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "person_id",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "roles",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "team_id",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "cause_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "rule_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "cause_id",
            table: "date_changes");

        migrationBuilder.DropColumn(
            name: "rule_id",
            table: "comments");

        migrationBuilder.DropColumn(
            name: "cause_id",
            table: "assignment_changes");
    }
}

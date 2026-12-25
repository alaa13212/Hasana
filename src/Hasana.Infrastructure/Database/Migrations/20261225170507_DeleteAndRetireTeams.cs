using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class DeleteAndRetireTeams : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_hand_offs_teams_team_id",
            table: "hand_offs");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_seats_teams_team_id",
            table: "rule_seats");

        migrationBuilder.DropIndex(
            name: "ix_rule_seats_team_id",
            table: "rule_seats");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "retired_at",
            table: "teams",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_team_id",
            table: "task_template_tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "team_id",
            table: "hand_offs",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<long>(
            name: "deleted_team_id",
            table: "forms",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "gone_teams",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false),
                name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_gone_teams", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_task_template_tasks_deleted_team_id",
            table: "task_template_tasks",
            column: "deleted_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_deleted_team_id",
            table: "forms",
            column: "deleted_team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_forms_gone_teams_deleted_team_id",
            table: "forms",
            column: "deleted_team_id",
            principalTable: "gone_teams",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_hand_offs_teams_team_id",
            table: "hand_offs",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_task_template_tasks_gone_teams_deleted_team_id",
            table: "task_template_tasks",
            column: "deleted_team_id",
            principalTable: "gone_teams",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_forms_gone_teams_deleted_team_id",
            table: "forms");

        migrationBuilder.DropForeignKey(
            name: "fk_hand_offs_teams_team_id",
            table: "hand_offs");

        migrationBuilder.DropForeignKey(
            name: "fk_task_template_tasks_gone_teams_deleted_team_id",
            table: "task_template_tasks");

        migrationBuilder.DropTable(
            name: "gone_teams");

        migrationBuilder.DropIndex(
            name: "ix_task_template_tasks_deleted_team_id",
            table: "task_template_tasks");

        migrationBuilder.DropIndex(
            name: "ix_forms_deleted_team_id",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "retired_at",
            table: "teams");

        migrationBuilder.DropColumn(
            name: "deleted_team_id",
            table: "task_template_tasks");

        migrationBuilder.DropColumn(
            name: "deleted_team_id",
            table: "forms");

        migrationBuilder.AlterColumn<long>(
            name: "team_id",
            table: "hand_offs",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_rule_seats_team_id",
            table: "rule_seats",
            column: "team_id");

        migrationBuilder.AddForeignKey(
            name: "fk_hand_offs_teams_team_id",
            table: "hand_offs",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_seats_teams_team_id",
            table: "rule_seats",
            column: "team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }
}

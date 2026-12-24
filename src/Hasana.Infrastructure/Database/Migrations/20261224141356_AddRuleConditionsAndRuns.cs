using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddRuleConditionsAndRuns : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "can_be_set_off_by_rules",
            table: "rules",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "can_run_on_subtasks",
            table: "rules",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "conditions_text",
            table: "rules",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "saved_at",
            table: "rules",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<long>(
            name: "saved_by_id",
            table: "rules",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<int>(
            name: "version",
            table: "rules",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "rule_version",
            table: "rule_progress",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<long>(
            name: "run_id",
            table: "rule_progress",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "rule_runs",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                trigger = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                set_off_by_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                set_off_by_id = table.Column<long>(type: "bigint", nullable: true),
                set_off_by_rule_id = table.Column<long>(type: "bigint", nullable: true),
                cause_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_runs", x => x.id);
                table.ForeignKey(
                    name: "fk_rule_runs_people_set_off_by_id",
                    column: x => x.set_off_by_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_rule_runs_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_runs_rules_set_off_by_rule_id",
                    column: x => x.set_off_by_rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_rule_runs_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "rule_run_actions",
            columns: table => new
            {
                position = table.Column<int>(type: "integer", nullable: false),
                run_id = table.Column<long>(type: "bigint", nullable: false),
                skipped_for = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                section_id = table.Column<long>(type: "bigint", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_run_actions", x => new { x.run_id, x.position });
                table.ForeignKey(
                    name: "fk_rule_run_actions_rule_runs_run_id",
                    column: x => x.run_id,
                    principalTable: "rule_runs",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_run_actions_sections_section_id",
                    column: x => x.section_id,
                    principalTable: "sections",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "ix_rules_saved_by_id",
            table: "rules",
            column: "saved_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_section_id",
            table: "rule_run_actions",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_at",
            table: "rule_runs",
            column: "at");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_cause_id",
            table: "rule_runs",
            column: "cause_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_rule_id_at",
            table: "rule_runs",
            columns: new[] { "rule_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_set_off_by_id",
            table: "rule_runs",
            column: "set_off_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_set_off_by_rule_id",
            table: "rule_runs",
            column: "set_off_by_rule_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_runs_task_id",
            table: "rule_runs",
            column: "task_id");

        migrationBuilder.AddForeignKey(
            name: "fk_rules_people_saved_by_id",
            table: "rules",
            column: "saved_by_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_rules_people_saved_by_id",
            table: "rules");

        migrationBuilder.DropTable(
            name: "rule_run_actions");

        migrationBuilder.DropTable(
            name: "rule_runs");

        migrationBuilder.DropIndex(
            name: "ix_rules_saved_by_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "can_be_set_off_by_rules",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "can_run_on_subtasks",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "conditions_text",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "saved_at",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "saved_by_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "version",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "rule_version",
            table: "rule_progress");

        migrationBuilder.DropColumn(
            name: "run_id",
            table: "rule_progress");
    }
}

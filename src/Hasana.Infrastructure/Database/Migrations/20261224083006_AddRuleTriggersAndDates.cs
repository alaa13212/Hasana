using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddRuleTriggersAndDates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "trigger_date",
            table: "rules",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "trigger_day_offset",
            table: "rules",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "trigger_day_unit",
            table: "rules",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "trigger_field_id",
            table: "rules",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "trigger_option_id",
            table: "rules",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "trigger_person_id",
            table: "rules",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "trigger_tag_id",
            table: "rules",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "trigger_team_id",
            table: "rules",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "waits_since",
            table: "rules",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<DateOnly>(
            name: "rule_dates_checked_for",
            table: "organisations",
            type: "date",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "rule_date_runs",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                date = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                on = table.Column<DateOnly>(type: "date", nullable: false),
                offset = table.Column<int>(type: "integer", nullable: false),
                unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_date_runs", x => new { x.rule_id, x.task_id, x.date, x.on, x.offset, x.unit });
                table.ForeignKey(
                    name: "fk_rule_date_runs_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_date_runs_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_field_id",
            table: "rules",
            column: "trigger_field_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_option_id",
            table: "rules",
            column: "trigger_option_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_person_id",
            table: "rules",
            column: "trigger_person_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_tag_id",
            table: "rules",
            column: "trigger_tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_rules_trigger_team_id",
            table: "rules",
            column: "trigger_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_date_runs_task_id",
            table: "rule_date_runs",
            column: "task_id");

        migrationBuilder.AddForeignKey(
            name: "fk_rules_custom_field_options_trigger_option_id",
            table: "rules",
            column: "trigger_option_id",
            principalTable: "custom_field_options",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_custom_fields_trigger_field_id",
            table: "rules",
            column: "trigger_field_id",
            principalTable: "custom_fields",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_people_trigger_person_id",
            table: "rules",
            column: "trigger_person_id",
            principalTable: "people",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_tags_trigger_tag_id",
            table: "rules",
            column: "trigger_tag_id",
            principalTable: "tags",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rules_teams_trigger_team_id",
            table: "rules",
            column: "trigger_team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_rules_custom_field_options_trigger_option_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_custom_fields_trigger_field_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_people_trigger_person_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_tags_trigger_tag_id",
            table: "rules");

        migrationBuilder.DropForeignKey(
            name: "fk_rules_teams_trigger_team_id",
            table: "rules");

        migrationBuilder.DropTable(
            name: "rule_date_runs");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_field_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_option_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_person_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_tag_id",
            table: "rules");

        migrationBuilder.DropIndex(
            name: "ix_rules_trigger_team_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "trigger_date",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "trigger_day_offset",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "trigger_day_unit",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "trigger_field_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "trigger_option_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "trigger_person_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "trigger_tag_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "trigger_team_id",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "waits_since",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "rule_dates_checked_for",
            table: "organisations");
    }
}

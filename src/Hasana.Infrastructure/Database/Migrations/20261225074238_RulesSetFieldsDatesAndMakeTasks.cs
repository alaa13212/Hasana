using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class RulesSetFieldsDatesAndMakeTasks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "counted_from",
            table: "rule_run_actions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "date",
            table: "rule_run_actions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "day_offset",
            table: "rule_run_actions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "day_unit",
            table: "rule_run_actions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "field_id",
            table: "rule_run_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "field_number",
            table: "rule_run_actions",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "field_text",
            table: "rule_run_actions",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "has_section",
            table: "rule_run_actions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "new_tasks",
            table: "rule_run_actions",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "option_id",
            table: "rule_run_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "rule_run_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "tag_id",
            table: "rule_run_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "counted_from",
            table: "rule_actions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "date",
            table: "rule_actions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "day_offset",
            table: "rule_actions",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "day_unit",
            table: "rule_actions",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "field_id",
            table: "rule_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "field_number",
            table: "rule_actions",
            type: "numeric",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "field_text",
            table: "rule_actions",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "has_section",
            table: "rule_actions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "new_tasks",
            table: "rule_actions",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "option_id",
            table: "rule_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "project_id",
            table: "rule_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "tag_id",
            table: "rule_actions",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "rule_date_causes",
            columns: table => new
            {
                rule_id = table.Column<long>(type: "bigint", nullable: false),
                task_id = table.Column<long>(type: "bigint", nullable: false),
                date = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                on = table.Column<DateOnly>(type: "date", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_rule_date_causes", x => new { x.task_id, x.date, x.on, x.rule_id });
                table.ForeignKey(
                    name: "fk_rule_date_causes_rules_rule_id",
                    column: x => x.rule_id,
                    principalTable: "rules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_rule_date_causes_tasks_task_id",
                    column: x => x.task_id,
                    principalTable: "tasks",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_field_id",
            table: "rule_run_actions",
            column: "field_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_option_id",
            table: "rule_run_actions",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_project_id",
            table: "rule_run_actions",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_run_actions_tag_id",
            table: "rule_run_actions",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_field_id",
            table: "rule_actions",
            column: "field_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_option_id",
            table: "rule_actions",
            column: "option_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_project_id",
            table: "rule_actions",
            column: "project_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_actions_tag_id",
            table: "rule_actions",
            column: "tag_id");

        migrationBuilder.CreateIndex(
            name: "ix_rule_date_causes_rule_id",
            table: "rule_date_causes",
            column: "rule_id");

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_custom_field_options_option_id",
            table: "rule_actions",
            column: "option_id",
            principalTable: "custom_field_options",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_custom_fields_field_id",
            table: "rule_actions",
            column: "field_id",
            principalTable: "custom_fields",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_projects_project_id",
            table: "rule_actions",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_actions_tags_tag_id",
            table: "rule_actions",
            column: "tag_id",
            principalTable: "tags",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_custom_field_options_option_id",
            table: "rule_run_actions",
            column: "option_id",
            principalTable: "custom_field_options",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_custom_fields_field_id",
            table: "rule_run_actions",
            column: "field_id",
            principalTable: "custom_fields",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_projects_project_id",
            table: "rule_run_actions",
            column: "project_id",
            principalTable: "projects",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_rule_run_actions_tags_tag_id",
            table: "rule_run_actions",
            column: "tag_id",
            principalTable: "tags",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_custom_field_options_option_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_custom_fields_field_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_projects_project_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_actions_tags_tag_id",
            table: "rule_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_custom_field_options_option_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_custom_fields_field_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_projects_project_id",
            table: "rule_run_actions");

        migrationBuilder.DropForeignKey(
            name: "fk_rule_run_actions_tags_tag_id",
            table: "rule_run_actions");

        migrationBuilder.DropTable(
            name: "rule_date_causes");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_field_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_option_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_project_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_run_actions_tag_id",
            table: "rule_run_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_field_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_option_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_project_id",
            table: "rule_actions");

        migrationBuilder.DropIndex(
            name: "ix_rule_actions_tag_id",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "counted_from",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "date",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "day_offset",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "day_unit",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "field_id",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "field_number",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "field_text",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "has_section",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "new_tasks",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "option_id",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "tag_id",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "counted_from",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "date",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "day_offset",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "day_unit",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "field_id",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "field_number",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "field_text",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "has_section",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "new_tasks",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "option_id",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "project_id",
            table: "rule_actions");

        migrationBuilder.DropColumn(
            name: "tag_id",
            table: "rule_actions");
    }
}

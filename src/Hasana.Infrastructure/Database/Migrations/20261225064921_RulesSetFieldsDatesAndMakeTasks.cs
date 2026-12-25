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

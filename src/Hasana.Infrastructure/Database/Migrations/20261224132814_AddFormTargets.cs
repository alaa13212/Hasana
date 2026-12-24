using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddFormTargets : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "intake_team_id",
            table: "forms",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_assigning_nobody",
            table: "forms",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "section_id",
            table: "forms",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_section_picker",
            table: "form_questions",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "section_id",
            table: "form_options",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_forms_intake_team_id",
            table: "forms",
            column: "intake_team_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_section_id",
            table: "forms",
            column: "section_id");

        migrationBuilder.CreateIndex(
            name: "ix_form_options_section_id",
            table: "form_options",
            column: "section_id");

        migrationBuilder.AddForeignKey(
            name: "fk_form_options_sections_section_id",
            table: "form_options",
            column: "section_id",
            principalTable: "sections",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_forms_sections_section_id",
            table: "forms",
            column: "section_id",
            principalTable: "sections",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);

        migrationBuilder.AddForeignKey(
            name: "fk_forms_teams_intake_team_id",
            table: "forms",
            column: "intake_team_id",
            principalTable: "teams",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_form_options_sections_section_id",
            table: "form_options");

        migrationBuilder.DropForeignKey(
            name: "fk_forms_sections_section_id",
            table: "forms");

        migrationBuilder.DropForeignKey(
            name: "fk_forms_teams_intake_team_id",
            table: "forms");

        migrationBuilder.DropIndex(
            name: "ix_forms_intake_team_id",
            table: "forms");

        migrationBuilder.DropIndex(
            name: "ix_forms_section_id",
            table: "forms");

        migrationBuilder.DropIndex(
            name: "ix_form_options_section_id",
            table: "form_options");

        migrationBuilder.DropColumn(
            name: "intake_team_id",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "is_assigning_nobody",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "section_id",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "is_section_picker",
            table: "form_questions");

        migrationBuilder.DropColumn(
            name: "section_id",
            table: "form_options");
    }
}

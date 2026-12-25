using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class MarkAgentsOnWizardRounds : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "wizard_asks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_told",
            table: "wizard_asks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "wizard_answers_files",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "wizard_answers",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "wizard_asks");

        migrationBuilder.DropColumn(
            name: "is_told",
            table: "wizard_asks");

        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "wizard_answers_files");

        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "wizard_answers");
    }
}

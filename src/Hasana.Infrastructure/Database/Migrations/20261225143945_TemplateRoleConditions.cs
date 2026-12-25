using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class TemplateRoleConditions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_filled_by_team",
            table: "rule_gone_names");

        migrationBuilder.AddColumn<string>(
            name: "role_filling",
            table: "rule_gone_names",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "role_filling",
            table: "rule_gone_names");

        migrationBuilder.AddColumn<bool>(
            name: "is_filled_by_team",
            table: "rule_gone_names",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }
}

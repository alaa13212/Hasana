using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class BranchRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "branches",
            table: "rules",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "route",
            table: "rule_runs",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "branch_position",
            table: "rule_actions",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "branches",
            table: "rules");

        migrationBuilder.DropColumn(
            name: "route",
            table: "rule_runs");

        migrationBuilder.DropColumn(
            name: "branch_position",
            table: "rule_actions");
    }
}

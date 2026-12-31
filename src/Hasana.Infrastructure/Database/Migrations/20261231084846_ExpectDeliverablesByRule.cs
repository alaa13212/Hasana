using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ExpectDeliverablesByRule : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "expected",
            table: "rule_run_actions",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "expected",
            table: "rule_actions",
            type: "jsonb",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "expected",
            table: "rule_run_actions");

        migrationBuilder.DropColumn(
            name: "expected",
            table: "rule_actions");
    }
}

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class StallAudiences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_stall_told",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "is_stall_told",
            table: "decision_requests");

        migrationBuilder.AddColumn<int>(
            name: "stall_told_to",
            table: "deliverables",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "stall_told_to",
            table: "decision_requests",
            type: "integer",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "stall_told_to",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "stall_told_to",
            table: "decision_requests");

        migrationBuilder.AddColumn<bool>(
            name: "is_stall_told",
            table: "deliverables",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_stall_told",
            table: "decision_requests",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }
}

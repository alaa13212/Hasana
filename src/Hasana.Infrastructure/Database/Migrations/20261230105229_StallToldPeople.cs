using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class StallToldPeople : Migration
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

        migrationBuilder.AddColumn<long[]>(
            name: "stall_told_ids",
            table: "deliverables",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<long[]>(
            name: "stall_told_ids",
            table: "decision_requests",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "stall_told_ids",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "stall_told_ids",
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

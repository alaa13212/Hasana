using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class TellWhoStallsAReview : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "stall_told_of_id",
            table: "deliverables",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "stall_told_of_id",
            table: "decision_requests",
            type: "bigint",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "stall_told_of_id",
            table: "deliverables");

        migrationBuilder.DropColumn(
            name: "stall_told_of_id",
            table: "decision_requests");
    }
}

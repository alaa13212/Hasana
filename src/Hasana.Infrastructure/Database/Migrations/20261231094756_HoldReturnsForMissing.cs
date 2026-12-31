using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class HoldReturnsForMissing : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_return_held",
            table: "work_reviews",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<long>(
            name: "passed_hand_off_id",
            table: "work_reviews",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "missing_expected",
            table: "inbox_items",
            type: "jsonb",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_return_held",
            table: "work_reviews");

        migrationBuilder.DropColumn(
            name: "passed_hand_off_id",
            table: "work_reviews");

        migrationBuilder.DropColumn(
            name: "missing_expected",
            table: "inbox_items");
    }
}

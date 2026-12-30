using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDailyCheckProblems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "daily_check_channel",
            table: "inbox_items",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "daily_check_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_problem_told",
            table: "daily_checks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "problem",
            table: "daily_checks",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_inbox_items_daily_check_id",
            table: "inbox_items",
            column: "daily_check_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_inbox_items_daily_check_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "daily_check_channel",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "daily_check_id",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "is_problem_told",
            table: "daily_checks");

        migrationBuilder.DropColumn(
            name: "problem",
            table: "daily_checks");
    }
}

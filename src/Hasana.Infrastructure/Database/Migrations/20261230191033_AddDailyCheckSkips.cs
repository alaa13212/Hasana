using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDailyCheckSkips : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string[]>(
            name: "leave_emoji",
            table: "daily_checks",
            type: "text[]",
            nullable: false,
            defaultValue: new string[0]);

        migrationBuilder.AddColumn<string>(
            name: "left_out",
            table: "daily_checks",
            type: "jsonb",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly[]>(
            name: "skip_dates",
            table: "daily_checks",
            type: "date[]",
            nullable: false,
            defaultValue: new DateOnly[0]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "leave_emoji",
            table: "daily_checks");

        migrationBuilder.DropColumn(
            name: "left_out",
            table: "daily_checks");

        migrationBuilder.DropColumn(
            name: "skip_dates",
            table: "daily_checks");
    }
}

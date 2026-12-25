using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDailyGoalValues : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<long>(
            name: "person_id",
            table: "goal_values",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<DateOnly>(
            name: "day",
            table: "goal_values",
            type: "date",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_goal_values_goal_id_line_day",
            table: "goal_values",
            columns: new[] { "goal_id", "line", "day" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_goal_values_goal_id_line_day",
            table: "goal_values");

        migrationBuilder.DropColumn(
            name: "day",
            table: "goal_values");

        migrationBuilder.AlterColumn<long>(
            name: "person_id",
            table: "goal_values",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}

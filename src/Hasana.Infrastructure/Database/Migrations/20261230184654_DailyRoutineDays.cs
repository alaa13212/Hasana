using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class DailyRoutineDays : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "daily_routine_audience",
            table: "organisations",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int[]>(
            name: "daily_routine_steps",
            table: "organisations",
            type: "integer[]",
            nullable: false,
            defaultValue: new int[0]);

        migrationBuilder.AddColumn<long[]>(
            name: "daily_routine_team_ids",
            table: "organisations",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);

        migrationBuilder.AddColumn<bool>(
            name: "is_daily_routine_on",
            table: "organisations",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "daily_routine_days",
            columns: table => new
            {
                person_id = table.Column<long>(type: "bigint", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                outcome = table.Column<int>(type: "integer", nullable: false),
                is_done_said = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_daily_routine_days", x => x.person_id);
                table.ForeignKey(
                    name: "fk_daily_routine_days_people_person_id",
                    column: x => x.person_id,
                    principalTable: "people",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "daily_routine_days");

        migrationBuilder.DropColumn(
            name: "daily_routine_audience",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "daily_routine_steps",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "daily_routine_team_ids",
            table: "organisations");

        migrationBuilder.DropColumn(
            name: "is_daily_routine_on",
            table: "organisations");
    }
}

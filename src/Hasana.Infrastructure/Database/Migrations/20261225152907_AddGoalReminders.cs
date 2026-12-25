using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddGoalReminders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "period_reminded_at",
            table: "goals",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "period_reminded_of",
            table: "goals",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "reminders_set_at",
            table: "goals",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<int>(
            name: "status_cadence",
            table: "goals",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "status_cadence_set_at",
            table: "goals",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<DateOnly>(
            name: "update_reminded_for",
            table: "goals",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "from_cadence",
            table: "goal_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "to_cadence",
            table: "goal_activities",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "period_reminded_at",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "period_reminded_of",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "reminders_set_at",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "status_cadence",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "status_cadence_set_at",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "update_reminded_for",
            table: "goals");

        migrationBuilder.DropColumn(
            name: "from_cadence",
            table: "goal_activities");

        migrationBuilder.DropColumn(
            name: "to_cadence",
            table: "goal_activities");
    }
}

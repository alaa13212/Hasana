using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddStatusCadence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "status_cadence",
            table: "projects",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "status_cadence_set_at",
            table: "projects",
            type: "timestamp with time zone",
            nullable: false,
            defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

        migrationBuilder.AddColumn<DateOnly>(
            name: "status_late_carried_for",
            table: "projects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "status_late_told_for",
            table: "projects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "status_reminded_for",
            table: "projects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "from_cadence",
            table: "project_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "to_cadence",
            table: "project_activities",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "status_cadence",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "status_cadence_set_at",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "status_late_carried_for",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "status_late_told_for",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "status_reminded_for",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "from_cadence",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "to_cadence",
            table: "project_activities");
    }
}

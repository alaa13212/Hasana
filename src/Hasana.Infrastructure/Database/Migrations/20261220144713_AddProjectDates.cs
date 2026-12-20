using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddProjectDates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "first_target_finish",
            table: "projects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "past_target_finish_told_for",
            table: "projects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "start_date",
            table: "projects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "target_finish",
            table: "projects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "from_date",
            table: "project_activities",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "to_date",
            table: "project_activities",
            type: "date",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "first_target_finish",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "past_target_finish_told_for",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "start_date",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "target_finish",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "from_date",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "to_date",
            table: "project_activities");
    }
}

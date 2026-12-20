using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddMilestones : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "is_milestone",
            table: "tasks",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateOnly>(
            name: "milestone_late_told_for",
            table: "tasks",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "milestone_id",
            table: "project_activities",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "milestone_activity_id",
            table: "date_changes",
            type: "bigint",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_milestone",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "milestone_late_told_for",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "milestone_id",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "milestone_activity_id",
            table: "date_changes");
    }
}

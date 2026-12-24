using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class HoldNoticesOfDateChange : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "held_blocking_task_id",
            table: "date_changes",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "held_milestone_late_for",
            table: "date_changes",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "milestone_late_told_for_before",
            table: "date_changes",
            type: "date",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "held_blocking_task_id",
            table: "date_changes");

        migrationBuilder.DropColumn(
            name: "held_milestone_late_for",
            table: "date_changes");

        migrationBuilder.DropColumn(
            name: "milestone_late_told_for_before",
            table: "date_changes");
    }
}

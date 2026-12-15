using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddRequestedAndDueDates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "due_date",
            table: "tasks",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "manual_push_count",
            table: "tasks",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateOnly>(
            name: "original_due_date",
            table: "tasks",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "requested_date",
            table: "tasks",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "reason",
            table: "task_activities",
            type: "character varying(500)",
            maxLength: 500,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "due_date",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "manual_push_count",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "original_due_date",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "requested_date",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "reason",
            table: "task_activities");
    }
}

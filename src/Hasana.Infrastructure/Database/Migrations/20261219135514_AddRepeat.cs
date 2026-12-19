using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddRepeat : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "repeat_anchor",
            table: "tasks",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "repeat_interval",
            table: "tasks",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "repeat_kind",
            table: "tasks",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "repeat_scheduled_date",
            table: "tasks",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "repeat_unit",
            table: "tasks",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int[]>(
            name: "repeat_weekdays",
            table: "tasks",
            type: "integer[]",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "repeat_anchor",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "repeat_interval",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "repeat_kind",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "repeat_scheduled_date",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "repeat_unit",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "repeat_weekdays",
            table: "tasks");
    }
}

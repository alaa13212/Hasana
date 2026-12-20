using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class CountShiftPushesApart : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "shift_push_count",
            table: "tasks",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<long[]>(
            name: "conflict_task_ids",
            table: "date_changes",
            type: "bigint[]",
            nullable: false,
            defaultValue: new long[0]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "shift_push_count",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "conflict_task_ids",
            table: "date_changes");
    }
}

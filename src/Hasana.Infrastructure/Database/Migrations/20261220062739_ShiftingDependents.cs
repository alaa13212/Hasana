using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class ShiftingDependents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_date_changes_token",
            table: "date_changes");

        migrationBuilder.RenameColumn(
            name: "manual_push_count",
            table: "tasks",
            newName: "push_count");

        migrationBuilder.AddColumn<int>(
            name: "shift_mode",
            table: "projects",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "from_shift_mode",
            table: "project_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "to_shift_mode",
            table: "project_activities",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_shift",
            table: "date_changes",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ix_date_changes_token_task_id",
            table: "date_changes",
            columns: new[] { "token", "task_id" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_date_changes_token_task_id",
            table: "date_changes");

        migrationBuilder.DropColumn(
            name: "shift_mode",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "from_shift_mode",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "to_shift_mode",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "is_shift",
            table: "date_changes");

        migrationBuilder.RenameColumn(
            name: "push_count",
            table: "tasks",
            newName: "manual_push_count");

        migrationBuilder.CreateIndex(
            name: "ix_date_changes_token",
            table: "date_changes",
            column: "token",
            unique: true);
    }
}

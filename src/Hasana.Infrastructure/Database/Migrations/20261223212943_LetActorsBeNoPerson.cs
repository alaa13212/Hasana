using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class LetActorsBeNoPerson : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "is_by_git_hub",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "is_by_agent",
            table: "comments");

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "task_activities",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<int>(
            name: "actor_kind",
            table: "task_activities",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "status_changes",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "project_activities",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<int>(
            name: "actor_kind",
            table: "project_activities",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "inbox_items",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<int>(
            name: "actor_kind",
            table: "inbox_items",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "date_changes",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AlterColumn<long>(
            name: "author_id",
            table: "comments",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<int>(
            name: "author_kind",
            table: "comments",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "assignment_changes",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "actor_kind",
            table: "task_activities");

        migrationBuilder.DropColumn(
            name: "actor_kind",
            table: "project_activities");

        migrationBuilder.DropColumn(
            name: "actor_kind",
            table: "inbox_items");

        migrationBuilder.DropColumn(
            name: "author_kind",
            table: "comments");

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "task_activities",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "task_activities",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_git_hub",
            table: "task_activities",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "status_changes",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "project_activities",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "project_activities",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "inbox_items",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "inbox_items",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "date_changes",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "author_id",
            table: "comments",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_by_agent",
            table: "comments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<long>(
            name: "actor_id",
            table: "assignment_changes",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class AddDeletion : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "tasks",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_by_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_with_project_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_with_task_id",
            table: "tasks",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "did_own_task_when_project_deleted",
            table: "task_homes",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "projects",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_by_id",
            table: "projects",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "attachments",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_by_id",
            table: "attachments",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_tasks_deleted_by_id",
            table: "tasks",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_projects_deleted_by_id",
            table: "projects",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_attachments_deleted_by_id",
            table: "attachments",
            column: "deleted_by_id");

        migrationBuilder.AddForeignKey(
            name: "fk_attachments_people_deleted_by_id",
            table: "attachments",
            column: "deleted_by_id",
            principalTable: "people",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_projects_people_deleted_by_id",
            table: "projects",
            column: "deleted_by_id",
            principalTable: "people",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_tasks_people_deleted_by_id",
            table: "tasks",
            column: "deleted_by_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_attachments_people_deleted_by_id",
            table: "attachments");

        migrationBuilder.DropForeignKey(
            name: "fk_projects_people_deleted_by_id",
            table: "projects");

        migrationBuilder.DropForeignKey(
            name: "fk_tasks_people_deleted_by_id",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_tasks_deleted_by_id",
            table: "tasks");

        migrationBuilder.DropIndex(
            name: "ix_projects_deleted_by_id",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "ix_attachments_deleted_by_id",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "deleted_by_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "deleted_with_project_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "deleted_with_task_id",
            table: "tasks");

        migrationBuilder.DropColumn(
            name: "did_own_task_when_project_deleted",
            table: "task_homes");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "deleted_by_id",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "attachments");

        migrationBuilder.DropColumn(
            name: "deleted_by_id",
            table: "attachments");
    }
}

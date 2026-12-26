using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class DeleteFormsAndTemplates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "task_templates",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_by_id",
            table: "task_templates",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "project_templates",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_by_id",
            table: "project_templates",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "deleted_at",
            table: "forms",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "deleted_by_id",
            table: "forms",
            type: "bigint",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_task_templates_deleted_by_id",
            table: "task_templates",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_project_templates_deleted_by_id",
            table: "project_templates",
            column: "deleted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_forms_deleted_by_id",
            table: "forms",
            column: "deleted_by_id");

        migrationBuilder.AddForeignKey(
            name: "fk_forms_people_deleted_by_id",
            table: "forms",
            column: "deleted_by_id",
            principalTable: "people",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_project_templates_people_deleted_by_id",
            table: "project_templates",
            column: "deleted_by_id",
            principalTable: "people",
            principalColumn: "id");

        migrationBuilder.AddForeignKey(
            name: "fk_task_templates_people_deleted_by_id",
            table: "task_templates",
            column: "deleted_by_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_forms_people_deleted_by_id",
            table: "forms");

        migrationBuilder.DropForeignKey(
            name: "fk_project_templates_people_deleted_by_id",
            table: "project_templates");

        migrationBuilder.DropForeignKey(
            name: "fk_task_templates_people_deleted_by_id",
            table: "task_templates");

        migrationBuilder.DropIndex(
            name: "ix_task_templates_deleted_by_id",
            table: "task_templates");

        migrationBuilder.DropIndex(
            name: "ix_project_templates_deleted_by_id",
            table: "project_templates");

        migrationBuilder.DropIndex(
            name: "ix_forms_deleted_by_id",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "task_templates");

        migrationBuilder.DropColumn(
            name: "deleted_by_id",
            table: "task_templates");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "deleted_by_id",
            table: "project_templates");

        migrationBuilder.DropColumn(
            name: "deleted_at",
            table: "forms");

        migrationBuilder.DropColumn(
            name: "deleted_by_id",
            table: "forms");
    }
}

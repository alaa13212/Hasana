using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Hasana.Infrastructure.Database.Migrations;

/// <inheritdoc />
internal partial class CompleteAndArchiveProjects : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "completed_at",
            table: "projects",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "completed_by_id",
            table: "projects",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "is_archived",
            table: "projects",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateIndex(
            name: "ix_projects_completed_by_id",
            table: "projects",
            column: "completed_by_id");

        migrationBuilder.AddForeignKey(
            name: "fk_projects_people_completed_by_id",
            table: "projects",
            column: "completed_by_id",
            principalTable: "people",
            principalColumn: "id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_projects_people_completed_by_id",
            table: "projects");

        migrationBuilder.DropIndex(
            name: "ix_projects_completed_by_id",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "completed_at",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "completed_by_id",
            table: "projects");

        migrationBuilder.DropColumn(
            name: "is_archived",
            table: "projects");
    }
}
